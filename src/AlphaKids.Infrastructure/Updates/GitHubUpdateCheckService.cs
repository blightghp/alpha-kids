using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AlphaKids.Application.Abstractions;

namespace AlphaKids.Infrastructure.Updates;

/// <summary>
/// Privacy-preserving, read-only online release checker (Etapa 6 / SEC-32).
/// When the computer has internet access, performs a single non-blocking HTTPS GET to a pinned
/// public GitHub Releases API address sending ZERO PII, ZERO child identifiers, and ZERO telemetry:
/// <c>releases/latest</c> for a stable install, the newest releases of the list for an alpha/beta/rc one.
/// Never auto-downloads or auto-executes binaries: only notifies the family/educator with a
/// validated link to the official GitHub Releases page so they can download the new installer.
/// </summary>
public sealed class GitHubUpdateCheckService : IUpdateCheckService
{
    public const string PinnedApiEndpoint = "https://api.github.com/repos/blightghp/alpha-kids/releases/latest";

    /// <summary>Used by pre-release installs: GitHub never returns a pre-release from <c>releases/latest</c>.</summary>
    public const string PinnedReleaseListEndpoint = "https://api.github.com/repos/blightghp/alpha-kids/releases?per_page=5";
    public const int MaxListResponseBytes = 262_144; // five releases with their assets and notes (CWE-400)
    public const string CanonicalReleasesPageUrl = "https://github.com/blightghp/alpha-kids/releases/latest";
    public const int MaxResponseBytes = 65_536; // 64 KB cap against memory DoS (CWE-400)
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(4);

    /// <summary>
    /// When the product numbering restarted at <c>0.4.0-alpha.1</c>. Releases <c>1.0.0</c> or higher published before this
    /// instant are the retired line and are never offered as updates.
    /// </summary>
    public static readonly DateTimeOffset NumberingRestartUtc = new(2026, 12, 23, 0, 0, 0, TimeSpan.Zero);

    private readonly HttpClient _http;
    private readonly bool _ownsHttpClient;
    private readonly IUserRegistryStore? _registry;
    private readonly IClock _clock;
    private volatile UpdateCheckResult _latestResult;
    private bool _disposed;

    public GitHubUpdateCheckService(
        string currentVersion,
        IUserRegistryStore? registry = null,
        HttpMessageHandler? handlerOverride = null,
        IClock? clock = null)
    {
        _registry = registry;
        _clock = clock ?? new SystemClock();
        _latestResult = new UpdateCheckResult(UpdateCheckStatus.NotChecked, NormalizeVersionString(currentVersion));

        if (handlerOverride is not null)
        {
            _http = new HttpClient(handlerOverride, disposeHandler: false);
            _ownsHttpClient = true;
        }
        else
        {
            var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false, // Prevents unexpected redirects away from pinned GitHub API (CWE-601)
                UseCookies = false,
                ConnectTimeout = TimeSpan.FromSeconds(3),
            };
            _http = new HttpClient(handler, disposeHandler: true);
            _ownsHttpClient = true;
        }

        _http.Timeout = RequestTimeout;
        _http.DefaultRequestHeaders.Accept.Clear();
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        _http.DefaultRequestHeaders.UserAgent.Clear();
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("AlphaKids-UpdateCheck", NormalizeVersionString(currentVersion)));
    }

    public UpdateCheckResult LatestResult => _latestResult;

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(string currentVersion, CancellationToken ct = default)
    {
        var currentNorm = NormalizeVersionString(currentVersion);
        if (_disposed)
            return new UpdateCheckResult(UpdateCheckStatus.OfflineOrUnavailable, currentNorm);

        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
            linked.CancelAfter(RequestTimeout);

            var readList = SemanticVersion.TryParse(currentNorm, out var installed) && installed.IsPrerelease;
            var maxBytes = readList ? MaxListResponseBytes : MaxResponseBytes;
            using var req = new HttpRequestMessage(HttpMethod.Get, readList ? PinnedReleaseListEndpoint : PinnedApiEndpoint);
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                var offline = new UpdateCheckResult(UpdateCheckStatus.OfflineOrUnavailable, currentNorm, CheckedAtUtc: _clock.Now);
                _latestResult = offline;
                return offline;
            }

            if (resp.Content.Headers.ContentLength is { } contentLen && contentLen > maxBytes)
            {
                var oversized = new UpdateCheckResult(UpdateCheckStatus.OfflineOrUnavailable, currentNorm, CheckedAtUtc: _clock.Now);
                _latestResult = oversized;
                return oversized;
            }

            var json = await ReadBoundedUtf8Async(resp.Content, maxBytes, linked.Token).ConfigureAwait(false);
            var parsed = readList
                ? ParseReleaseListJson(json, currentNorm, _clock.Now)
                : ParseReleaseJson(json, currentNorm, _clock.Now);
            _latestResult = parsed;

            if (parsed.Status is UpdateCheckStatus.UpToDate or UpdateCheckStatus.UpdateAvailable)
                _registry?.RecordUpdateCheck(_clock.Now, parsed.LatestVersion);

            return parsed;
        }
        catch
        {
            // Offline, DNS unavailable, firewall, or timeout -> silent graceful offline result!
            var offline = new UpdateCheckResult(UpdateCheckStatus.OfflineOrUnavailable, currentNorm, CheckedAtUtc: _clock.Now);
            _latestResult = offline;
            return offline;
        }
    }

    /// <summary>Parses one GitHub release safely with strict SemVer &amp; URL pinning validation.</summary>
    public static UpdateCheckResult ParseReleaseJson(string? json, string currentVersion, DateTimeOffset checkedAtUtc)
    {
        var currentNorm = NormalizeVersionString(currentVersion);
        var unavailable = new UpdateCheckResult(UpdateCheckStatus.OfflineOrUnavailable, currentNorm, CheckedAtUtc: checkedAtUtc);
        if (string.IsNullOrWhiteSpace(json) || !SemanticVersion.TryParse(currentNorm, out var localVer))
            return unavailable;

        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
            if (!TryReadCandidate(doc.RootElement, localVer, out var remoteVer))
                return unavailable;

            return remoteVer is null
                ? UpToDate(currentNorm, checkedAtUtc)
                : ResultFor(doc.RootElement, remoteVer, localVer, currentNorm, checkedAtUtc);
        }
        catch
        {
            return unavailable;
        }
    }

    /// <summary>Parses a GitHub release list and offers its highest version of the current line.</summary>
    public static UpdateCheckResult ParseReleaseListJson(string? json, string currentVersion, DateTimeOffset checkedAtUtc)
    {
        var currentNorm = NormalizeVersionString(currentVersion);
        var unavailable = new UpdateCheckResult(UpdateCheckStatus.OfflineOrUnavailable, currentNorm, CheckedAtUtc: checkedAtUtc);
        if (string.IsNullOrWhiteSpace(json) || !SemanticVersion.TryParse(currentNorm, out var localVer))
            return unavailable;

        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                return unavailable;

            SemanticVersion? best = null;
            var bestRelease = default(JsonElement);
            foreach (var release in doc.RootElement.EnumerateArray())
            {
                // An unreadable entry must not hide the others
                if (TryReadCandidate(release, localVer, out var candidate)
                    && candidate is not null
                    && (best is null || candidate > best))
                {
                    best = candidate;
                    bestRelease = release;
                }
            }

            return best is null
                ? UpToDate(currentNorm, checkedAtUtc)
                : ResultFor(bestRelease, best, localVer, currentNorm, checkedAtUtc);
        }
        catch
        {
            return unavailable;
        }
    }

    // False when the entry cannot be read; a null candidate means it is readable but not for this install
    private static bool TryReadCandidate(JsonElement release, SemanticVersion local, out SemanticVersion? candidate)
    {
        candidate = null;
        if (release.ValueKind != JsonValueKind.Object)
            return false;

        // Ignore draft entries so schools only see published installers
        if (release.TryGetProperty("draft", out var draftProp) && draftProp.ValueKind == JsonValueKind.True)
            return true;

        if (!release.TryGetProperty("tag_name", out var tagProp)
            || tagProp.ValueKind != JsonValueKind.String
            || !SemanticVersion.TryParse(tagProp.GetString(), out var remote))
        {
            return false;
        }

        // Stable installs only see audited stable releases; an alpha/beta/rc install also sees newer pre-releases
        var isPrerelease = remote.IsPrerelease
            || (release.TryGetProperty("prerelease", out var preProp) && preProp.ValueKind == JsonValueKind.True);
        if (isPrerelease && !local.IsPrerelease)
            return true;

        // Releases 1.0.0–3.0.0 belong to the old numbering: offering one to 0.4.0-alpha.1 would be a downgrade
        if (!IsLegacyNumberingRelease(release, remote))
            candidate = remote;
        return true;
    }

    private static UpdateCheckResult ResultFor(
        JsonElement release,
        SemanticVersion remote,
        SemanticVersion local,
        string currentNorm,
        DateTimeOffset checkedAtUtc)
    {
        if (remote <= local)
            return UpToDate(currentNorm, checkedAtUtc);

        string? htmlUrl = null;
        if (release.TryGetProperty("html_url", out var urlProp) && urlProp.ValueKind == JsonValueKind.String)
            htmlUrl = urlProp.GetString();

        string? summary = null;
        if (release.TryGetProperty("name", out var nameProp) && nameProp.ValueKind == JsonValueKind.String)
        {
            var rawName = nameProp.GetString()?.Trim();
            if (!string.IsNullOrWhiteSpace(rawName))
                summary = rawName.Length > 96 ? rawName[..96].TrimEnd() + "..." : rawName;
        }

        return new UpdateCheckResult(
            UpdateCheckStatus.UpdateAvailable,
            currentNorm,
            remote.ToString(),
            ValidateSafeDownloadUrl(htmlUrl),
            summary,
            checkedAtUtc);
    }

    /// <summary>
    /// Numeric core (<c>Major.Minor.Patch</c>) of a tag like <c>v2.0.0</c> or <c>v0.4.0-alpha.1</c>. To order versions,
    /// use <see cref="SemanticVersion"/>, which also compares the pre-release part.
    /// </summary>
    public static bool TryParseSemVer(string? raw, out Version version)
    {
        if (SemanticVersion.TryParse(raw, out var semantic))
        {
            version = semantic.Core;
            return true;
        }

        version = new Version(0, 0, 0);
        return false;
    }

    private static UpdateCheckResult UpToDate(string currentNorm, DateTimeOffset checkedAtUtc) =>
        new(UpdateCheckStatus.UpToDate, currentNorm, currentNorm, CanonicalReleasesPageUrl, CheckedAtUtc: checkedAtUtc);

    // The old line (v1.0.0 … v3.0.0) was published before the numbering restart; 1.0.0 of the new line comes later
    private static bool IsLegacyNumberingRelease(JsonElement release, SemanticVersion remote) =>
        remote.Major >= 1
        && release.TryGetProperty("published_at", out var published)
        && published.ValueKind == JsonValueKind.String
        && published.TryGetDateTimeOffset(out var publishedAt)
        && publishedAt < NumberingRestartUtc;

    /// <summary>Validates that a download URL strictly targets our official GitHub Releases page over HTTPS (CWE-601).</summary>
    public static string ValidateSafeDownloadUrl(string? candidateUrl)
    {
        if (string.IsNullOrWhiteSpace(candidateUrl))
            return CanonicalReleasesPageUrl;

        if (Uri.TryCreate(candidateUrl.Trim(), UriKind.Absolute, out var uri)
            && uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            && uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
            && uri.AbsolutePath.StartsWith("/blightghp/alpha-kids/releases", StringComparison.OrdinalIgnoreCase)
            && !uri.AbsolutePath.Contains("..", StringComparison.Ordinal))
        {
            return uri.AbsoluteUri;
        }

        return CanonicalReleasesPageUrl;
    }

    /// <summary>Canonical text (pre-release kept, build metadata dropped); <c>0.0.0</c> when unreadable.</summary>
    public static string NormalizeVersionString(string? raw) =>
        SemanticVersion.TryParse(raw, out var v) ? v.ToString() : "0.0.0";

    private static async Task<string> ReadBoundedUtf8Async(HttpContent content, int maxBytes, CancellationToken ct)
    {
        await using var stream = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        var buffer = new byte[Math.Min(8192, maxBytes)];
        using var ms = new MemoryStream(capacity: 4096);
        int read;
        while ((read = await stream.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, maxBytes - (int)ms.Length)), ct).ConfigureAwait(false)) > 0)
        {
            ms.Write(buffer, 0, read);
            if (ms.Length >= maxBytes)
                break;
        }

        return Encoding.UTF8.GetString(ms.ToArray());
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_ownsHttpClient)
            _http.Dispose();
    }
}
