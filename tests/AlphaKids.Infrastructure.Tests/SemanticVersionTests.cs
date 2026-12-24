using System.Net;
using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Common;
using AlphaKids.Infrastructure.Updates;

namespace AlphaKids.Infrastructure.Tests;

/// <summary>Precedência SemVer 2.0 com <c>-alpha.N</c> e o que o verificador de atualizações oferece a cada linha.</summary>
public sealed class SemanticVersionTests
{
    private static readonly DateTimeOffset CheckedAt = new(2027, 1, 10, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("0.4.0-alpha.1", "0.4.0-alpha.2")]
    [InlineData("0.4.0-alpha.2", "0.4.0-alpha.10")]
    [InlineData("0.4.0-alpha", "0.4.0-alpha.1")]
    [InlineData("0.4.0-alpha.1", "0.4.0-alpha.beta")]
    [InlineData("0.4.0-alpha.10", "0.4.0-beta.1")]
    [InlineData("0.4.0-beta.1", "0.4.0-rc.1")]
    [InlineData("0.4.0-rc.1", "0.4.0")]
    [InlineData("0.4.0", "0.4.1-alpha.1")]
    [InlineData("0.4.0-alpha.1", "1.0.0")]
    public void Precedence_FollowsSemVer(string lower, string higher)
    {
        Assert.True(SemanticVersion.TryParse(lower, out var a));
        Assert.True(SemanticVersion.TryParse(higher, out var b));

        Assert.True(a < b, $"{lower} deveria vir antes de {higher}");
        Assert.True(b > a);
        Assert.True(a.CompareTo(b) < 0);
        Assert.True(b.CompareTo(a) > 0);
    }

    [Theory]
    [InlineData("v0.4.0-alpha.1", "0.4.0-alpha.1")]
    [InlineData("0.4.0-alpha.1+3f2a9c0d", "0.4.0-alpha.1")]
    [InlineData("0.4.0.0", "0.4.0")]
    [InlineData("2.1", "2.1.0")]
    [InlineData("  V1.0.0  ", "1.0.0")]
    public void Parse_NormalizesPrefixBuildMetadataAndRevision(string raw, string expected)
    {
        Assert.True(SemanticVersion.TryParse(raw, out var version));
        Assert.Equal(expected, version.ToString());
        Assert.Equal(expected, GitHubUpdateCheckService.NormalizeVersionString(raw));
    }

    [Theory]
    [InlineData("")]
    [InlineData("alpha")]
    [InlineData("1")]
    [InlineData("1.2.3.4.5")]
    [InlineData("1.x.0")]
    [InlineData("-1.0.0")]
    [InlineData("0.4.0-")]
    [InlineData("0.4.0-alpha..1")]
    [InlineData("0.4.0-al_pha")]
    [InlineData("99999999999.0.0")]
    public void Parse_RejectsMalformedText(string raw)
    {
        Assert.False(SemanticVersion.TryParse(raw, out _));
        Assert.Equal("0.0.0", GitHubUpdateCheckService.NormalizeVersionString(raw));
    }

    [Theory]
    [InlineData("v0.4.0-alpha.2", true, UpdateCheckStatus.UpdateAvailable)]
    [InlineData("v0.4.0-beta.1", true, UpdateCheckStatus.UpdateAvailable)]
    [InlineData("v0.4.0", false, UpdateCheckStatus.UpdateAvailable)]
    [InlineData("v0.4.0-alpha.1", true, UpdateCheckStatus.UpToDate)]
    public void AlphaInstall_IsOfferedNewerPrereleasesAndStable(string tag, bool prerelease, UpdateCheckStatus expected)
    {
        var result = GitHubUpdateCheckService.ParseReleaseJson(
            Release(tag, prerelease, "2027-01-05T10:00:00Z"), "0.4.0-alpha.1", CheckedAt);

        Assert.Equal(expected, result.Status);
        Assert.Equal("0.4.0-alpha.1", result.CurrentVersion);
    }

    [Theory]
    [InlineData("v3.0.0")]
    [InlineData("v2.5.0")]
    [InlineData("v1.0.0")]
    public void LegacyNumberingRelease_IsNeverOfferedAsAnUpdate(string legacyTag)
    {
        var result = GitHubUpdateCheckService.ParseReleaseJson(
            Release(legacyTag, prerelease: false, "2026-12-06T23:13:01Z"), "0.4.0-alpha.1", CheckedAt);

        Assert.Equal(UpdateCheckStatus.UpToDate, result.Status);
        Assert.Equal("0.4.0-alpha.1", result.LatestVersion);
    }

    [Fact]
    public void NewLineLaunch_AfterTheRestart_IsOffered()
    {
        var result = GitHubUpdateCheckService.ParseReleaseJson(
            Release("v1.0.0", prerelease: false, "2027-03-01T12:00:00Z"), "0.4.0-alpha.1", CheckedAt);

        Assert.Equal(UpdateCheckStatus.UpdateAvailable, result.Status);
        Assert.Equal("1.0.0", result.LatestVersion);
    }

    [Fact]
    public void StableInstall_IgnoresPrereleasesEvenWithoutTheGitHubFlag()
    {
        var result = GitHubUpdateCheckService.ParseReleaseJson(
            Release("v0.5.0-alpha.1", prerelease: false, "2027-01-05T10:00:00Z"), "0.4.0", CheckedAt);

        Assert.Equal(UpdateCheckStatus.UpToDate, result.Status);
    }

    [Theory]
    [InlineData("0.4.0-alpha.1", "v0.4.0-alpha.1 (Alpha)")]
    [InlineData("0.5.0-beta.2", "v0.5.0-beta.2 (Beta)")]
    [InlineData("1.0.0-rc.1", "v1.0.0-rc.1 (Release Candidate)")]
    [InlineData("1.0.0", "v1.0.0")]
    public void DisplayLabel_NamesTheMaturityStage(string version, string expected) =>
        Assert.Equal(expected, AppVersionInfo.FormatDisplayLabel(version));

    [Fact]
    public async Task AlphaInstall_ReadsTheReleaseListAndOffersTheNewestOfTheNewLine()
    {
        var list = "[" + string.Join(
            ",",
            Release("v3.0.0", prerelease: false, "2026-12-06T23:13:01Z"),
            Release("v0.4.0-alpha.2", prerelease: true, "2027-01-05T10:00:00Z"),
            Release("v0.4.0-alpha.3", prerelease: true, "2027-01-08T10:00:00Z"),
            """{"tag_name":"v0.9.0","draft":true}""",
            """{"tag_name":"nightly"}""") + "]";
        using var handler = new RecordingHandler(list);
        using var service = new GitHubUpdateCheckService("0.4.0-alpha.1", handlerOverride: handler);

        var result = await service.CheckForUpdatesAsync("0.4.0-alpha.1");

        Assert.Equal(GitHubUpdateCheckService.PinnedReleaseListEndpoint, handler.Requested?.AbsoluteUri);
        Assert.Equal(UpdateCheckStatus.UpdateAvailable, result.Status);
        Assert.Equal("0.4.0-alpha.3", result.LatestVersion);
        Assert.EndsWith("/releases/tag/v0.4.0-alpha.3", result.DownloadPageUrl, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StableInstall_KeepsReadingOnlyTheLatestRelease()
    {
        using var handler = new RecordingHandler(Release("v0.4.0", prerelease: false, "2027-02-01T10:00:00Z"));
        using var service = new GitHubUpdateCheckService("0.4.0", handlerOverride: handler);

        var result = await service.CheckForUpdatesAsync("0.4.0");

        Assert.Equal(GitHubUpdateCheckService.PinnedApiEndpoint, handler.Requested?.AbsoluteUri);
        Assert.Equal(UpdateCheckStatus.UpToDate, result.Status);
    }

    [Theory]
    [InlineData("[]", UpdateCheckStatus.UpToDate)]
    [InlineData("{}", UpdateCheckStatus.OfflineOrUnavailable)]
    [InlineData("[1, null", UpdateCheckStatus.OfflineOrUnavailable)]
    public void ReleaseList_OutsideTheExpectedShapeNeverOffersAnUpdate(string json, UpdateCheckStatus expected) =>
        Assert.Equal(expected, GitHubUpdateCheckService.ParseReleaseListJson(json, "0.4.0-alpha.1", CheckedAt).Status);

    private sealed class RecordingHandler(string body) : HttpMessageHandler
    {
        public Uri? Requested { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requested = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }

    private static string Release(string tag, bool prerelease, string publishedAt) =>
        $$"""
        {"tag_name":"{{tag}}","draft":false,"prerelease":{{(prerelease ? "true" : "false")}},"published_at":"{{publishedAt}}",
         "html_url":"https://github.com/blightghp/alpha-kids/releases/tag/{{tag}}"}
        """;
}
