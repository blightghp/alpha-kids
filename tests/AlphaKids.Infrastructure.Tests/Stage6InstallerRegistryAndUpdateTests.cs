using System.Net;
using System.Text;
using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Infrastructure.Persistence;
using AlphaKids.Infrastructure.Updates;
using Microsoft.Win32;

namespace AlphaKids.Infrastructure.Tests;

public sealed class Stage6InstallerRegistryAndUpdateTests : IDisposable
{
    private readonly string _tempRoot;

    public Stage6InstallerRegistryAndUpdateTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "AlphaKids_Stage6_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, recursive: true);
        }
        catch
        {
            // Ignore Windows handle races during temp cleanup.
        }
    }

    [Fact]
    public void UserDataPaths_CreatesHiddenDotFolder_MigratesLegacyProfilesSafely_AndCleansTemp()
    {
        var legacyRoot = Path.Combine(_tempRoot, "LegacyAlphaKids");
        var legacyProfiles = Path.Combine(legacyRoot, "profiles");
        Directory.CreateDirectory(legacyProfiles);
        File.WriteAllText(Path.Combine(legacyProfiles, "sample.json"), """{"name":"Ana"}""");
        File.WriteAllText(Path.Combine(legacyRoot, "legal_consent.json"), """{"accepted":true}""");

        var hiddenRoot = Path.Combine(_tempRoot, ".alphakids");
        var resolved = UserDataPaths.EnsureHiddenUserDataRoot(hiddenRoot, legacyRoot);

        Assert.Equal(Path.GetFullPath(hiddenRoot), resolved);
        Assert.True(Directory.Exists(hiddenRoot));
        if (OperatingSystem.IsWindows())
            Assert.True((File.GetAttributes(hiddenRoot) & FileAttributes.Hidden) != 0);

        Assert.True(File.Exists(Path.Combine(hiddenRoot, "profiles", "sample.json")));
        Assert.True(File.Exists(Path.Combine(hiddenRoot, "legal_consent.json")));

        // Temp cleanup removes only transient .tmp files
        var tempDir = Path.Combine(_tempRoot, "temp_alpha");
        Directory.CreateDirectory(tempDir);
        var tmpFile = Path.Combine(tempDir, "audio_123.tmp");
        var keepFile = Path.Combine(tempDir, "keep.txt");
        File.WriteAllText(tmpFile, "scratch");
        File.WriteAllText(keepFile, "keep");

        UserDataPaths.CleanupTransientTempFiles(tempDir);
        Assert.False(File.Exists(tmpFile));
        Assert.True(File.Exists(keepFile));
    }

    [Fact]
    public void WindowsUserRegistryStore_RoundTripsNonPiiPreferencesInIsolatedHkcuKey()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var testSubKey = $@"Software\Lexikognos\AlphaKids_Test_{Guid.NewGuid():N}";
        try
        {
            var store = new WindowsUserRegistryStore(testSubKey);
            var profileId = Guid.NewGuid();
            var settings = new ProfileSettings
            {
                GraphicsQuality = GraphicsQualityTier.High,
                VoicePersona = VoicePersona.BiaSuave,
                NarrationEnabled = false,
                LocalGenerativeAiEnabled = true,
                PreferredTheme = WorldTheme.Floresta,
            };

            store.SyncPreferences(profileId, settings, "2.0.0", @"C:\Users\Test\.alphakids");
            var checkedAt = new DateTimeOffset(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);
            store.RecordUpdateCheck(checkedAt, "2.1.0");

            var snap = store.ReadSnapshot();
            Assert.Equal(@"C:\Users\Test\.alphakids", snap.DataDirectory);
            Assert.Equal(profileId, snap.LastProfileId);
            Assert.Equal(checkedAt, snap.LastUpdateCheckUtc);
            Assert.Equal("2.1.0", snap.LastSeenRemoteVersion);
        }
        finally
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(testSubKey, throwOnMissingSubKey: false); } catch { }
        }
    }

    [Fact]
    public async Task GitHubUpdateCheckService_EnforcesSemVer_Pinning_SizeCap_AndGracefulOffline()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 6, 16, 0, 0, TimeSpan.Zero));

        // 1. Newer stable version triggers UpdateAvailable with pinned GitHub URL
        var handlerNewer = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                """{"tag_name":"v2.1.0","name":"Alpha Kids v2.1.0","draft":false,"prerelease":false,"html_url":"https://github.com/blightghp/alpha-kids/releases/tag/v2.1.0"}""",
                Encoding.UTF8,
                "application/json"),
        });
        using (var svc = new GitHubUpdateCheckService("2.0.0", handlerOverride: handlerNewer, clock: clock))
        {
            var res = await svc.CheckForUpdatesAsync("2.0.0");
            Assert.Equal(UpdateCheckStatus.UpdateAvailable, res.Status);
            Assert.Equal("2.1.0", res.LatestVersion);
            Assert.Equal("https://github.com/blightghp/alpha-kids/releases/tag/v2.1.0", res.DownloadPageUrl);
        }

        // 2. Equal version returns UpToDate
        var equal = GitHubUpdateCheckService.ParseReleaseJson(
            """{"tag_name":"v2.0.0","draft":false,"prerelease":false,"html_url":"https://github.com/blightghp/alpha-kids/releases/tag/v2.0.0"}""",
            "2.0.0",
            clock.Now);
        Assert.Equal(UpdateCheckStatus.UpToDate, equal.Status);

        // 3. Draft / prerelease is ignored cleanly
        var pre = GitHubUpdateCheckService.ParseReleaseJson(
            """{"tag_name":"v3.0.0-beta.1","draft":false,"prerelease":true,"html_url":"https://github.com/blightghp/alpha-kids/releases/tag/v3.0.0-beta.1"}""",
            "2.0.0",
            clock.Now);
        Assert.Equal(UpdateCheckStatus.UpToDate, pre.Status);

        // 4. AppSec CWE-601: rogue redirect / phishing URLs strictly fall back to canonical GitHub Releases page
        Assert.Equal(
            GitHubUpdateCheckService.CanonicalReleasesPageUrl,
            GitHubUpdateCheckService.ValidateSafeDownloadUrl("https://evil.example/AlphaKids-Setup.exe"));
        Assert.Equal(
            GitHubUpdateCheckService.CanonicalReleasesPageUrl,
            GitHubUpdateCheckService.ValidateSafeDownloadUrl("http://github.com/blightghp/alpha-kids/releases/latest"));
        Assert.Equal(
            GitHubUpdateCheckService.CanonicalReleasesPageUrl,
            GitHubUpdateCheckService.ValidateSafeDownloadUrl("https://github.com/other/repo/releases/latest"));

        // 5. Offline network failure never throws and reports OfflineOrUnavailable
        var handlerOffline = new StubHttpHandler(_ => throw new HttpRequestException("Offline"));
        using (var svcOffline = new GitHubUpdateCheckService("2.0.0", handlerOverride: handlerOffline, clock: clock))
        {
            var res = await svcOffline.CheckForUpdatesAsync("2.0.0");
            Assert.Equal(UpdateCheckStatus.OfflineOrUnavailable, res.Status);
        }

        // 6. Oversized > 64 KB response rejected safely (CWE-400)
        var hugeBody = new string(' ', GitHubUpdateCheckService.MaxResponseBytes + 1024);
        var handlerHuge = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(hugeBody, Encoding.UTF8, "application/json"),
        });
        using (var svcHuge = new GitHubUpdateCheckService("2.0.0", handlerOverride: handlerHuge, clock: clock))
        {
            var res = await svcHuge.CheckForUpdatesAsync("2.0.0");
            Assert.Equal(UpdateCheckStatus.OfflineOrUnavailable, res.Status);
        }
    }

    [Fact]
    public void InnoSetupScript_SatisfiesInstallerUpgradeRepairDesktopAndUninstallContracts()
    {
        var repoRoot = FindRepoRoot();
        var issPath = Path.Combine(repoRoot, "installer", "AlphaKids.iss");
        Assert.True(File.Exists(issPath), $"Missing installer script at {issPath}");

        var iss = File.ReadAllText(issPath);
        Assert.Contains("DefaultDirName={autopf}\\{#MyAppName}", iss);
        Assert.Contains("BrazilianPortuguese.isl", iss);
        Assert.Contains("UninstallFilesDir={app}", iss);
        Assert.Contains("Criar ícone do Alpha Kids na Área de Trabalho", iss);
        Assert.Contains("WizardForm.FinishedPage", iss);
        Assert.Contains("Reparar a instalação atual", iss);
        Assert.Contains("Instalar novamente", iss);
        Assert.Contains("Atualizar e substituir a versão atual", iss);
        Assert.Contains("Desinstalar apenas o software", iss);
        Assert.Contains("Desinstalar tudo", iss);
        Assert.Contains(".alphakids", iss);
        Assert.Contains(@"Software\Lexikognos\AlphaKids", iss);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AlphaKids.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate AlphaKids.sln from test base directory.");
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset Now { get; } = now;
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
