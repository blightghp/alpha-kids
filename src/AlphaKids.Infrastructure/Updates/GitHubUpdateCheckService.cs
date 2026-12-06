using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AlphaKids.Application.Abstractions;

namespace AlphaKids.Infrastructure.Updates;

/// <summary>
/// Privacy-preserving, read-only online release checker (Etapa 6 / SEC-32).
/// When the computer has internet access, performs a single non-blocking HTTPS GET to the pinned
/// public GitHub Releases API (<c>api.github.com/repos/blightghp/alpha-kids/releases/latest</c>)
/// sending ZERO PII, ZERO child identifiers, and ZERO telemetry.
/// Never auto-downloads or auto-executes binaries: only notifies the family/educator with a
/// validated link to the official GitHub Releases page so they can download the new installer.
/// </summary>
public sealed class GitHubUpdateCheckService : IUpdateCheckService
{
    public const string PinnedApiEndpoint = "https://api.github.com/repos/blightghp/alpha-kids/releases/latest";
    public const string CanonicalReleasesPageUrl = "https://github.com/blightghp/alpha-kids/releases/latest";
    public const int MaxResponseBytes = 65_536; // 64 KB cap against memory DoS (CWE-400)
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(4);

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

            using var req = new HttpRequestMessage(HttpMethod.Get, PinnedApiEndpoint);
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                var offline = new UpdateCheckResult(UpdateCheckStatus.OfflineOrUnavailable, currentNorm, CheckedAtUtc: _clock.Now);
                _latestResult = offline;
                return offline;
            }

            if (resp.Content.Headers.ContentLength is { } contentLen && contentLen > MaxResponseBytes)
            {
                var oversized = new UpdateCheckResult(UpdateCheckStatus.OfflineOrUnavailable, currentNorm, CheckedAtUtc: _clock.Now);
                _latestResult = oversized;
                return oversized;
            }

            var json = await ReadBoundedUtf8Async(resp.Content, MaxResponseBytes, linked.Token).ConfigureAwait(false);
            var parsed = ParseReleaseJson(json, currentNorm, _clock.Now);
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

    /// <summary>Parses a GitHub Releases JSON payload safely with strict SemVer &amp; URL pinning validation.</summary>
    public static UpdateCheckResult ParseReleaseJson(string? json, string currentVersion, DateTimeOffset checkedAtUtc)
    {
        var currentNorm = NormalizeVersionString(currentVersion);
        if (string.IsNullOrWhiteSpace(json))
            return new UpdateCheckResult(UpdateCheckStatus.OfflineOrUnavailable, currentNorm, CheckedAtUtc: checkedAtUtc);

        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return new UpdateCheckResult(UpdateCheckStatus.OfflineOrUnavailable, currentNorm, CheckedAtUtc: checkedAtUtc);

            // Ignore draft / prerelease entries so schools only see audited stable installers
            if (root.TryGetProperty("draft", out var draftProp) && draftProp.ValueKind == JsonValueKind.True)
                return new UpdateCheckResult(UpdateCheckStatus.UpToDate, currentNorm, currentNorm, CanonicalReleasesPageUrl, CheckedAtUtc: checkedAtUtc);
            if (root.TryGetProperty("prerelease", out var preProp) && preProp.ValueKind == JsonValueKind.True)
                return new UpdateCheckResult(UpdateCheckStatus.UpToDate, currentNorm, currentNorm, CanonicalReleasesPageUrl, CheckedAtUtc: checkedAtUtc);

            if (!root.TryGetProperty("tag_name", out var tagProp) || tagProp.ValueKind != JsonValueKind.String)
                return new UpdateCheckResult(UpdateCheckStatus.OfflineOrUnavailable, currentNorm, CheckedAtUtc: checkedAtUtc);

            var rawTag = tagProp.GetString();
            if (!TryParseSemVer(rawTag, out var remoteVer))
                return new UpdateCheckResult(UpdateCheckStatus.OfflineOrUnavailable, currentNorm, CheckedAtUtc: checkedAtUtc);

            if (!TryParseSemVer(currentNorm, out var localVer))
                localVer = new Version(2, 0, 0);

            var remoteNorm = $"{remoteVer.Major}.{remoteVer.Minor}.{remoteVer.Build}";
            string? htmlUrl = null;
            if (root.TryGetProperty("html_url", out var urlProp) && urlProp.ValueKind == JsonValueKind.String)
                htmlUrl = urlProp.GetString();

            var safeUrl = ValidateSafeDownloadUrl(htmlUrl);
            string? summary = null;
            if (root.TryGetProperty("name", out var nameProp) && nameProp.ValueKind == JsonValueKind.String)
            {
                var rawName = nameProp.GetString()?.Trim();
                if (!string.IsNullOrWhiteSpace(rawName))
                    summary = rawName.Length > 96 ? rawName[..96].TrimEnd() + "..." : rawName;
            }

            var status = remoteVer > localVer
                ? UpdateCheckStatus.UpdateAvailable
                : UpdateCheckStatus.UpToDate;

            return new UpdateCheckResult(status, currentNorm, remoteNorm, safeUrl, summary, checkedAtUtc);
        }
        catch
        {
            return new UpdateCheckResult(UpdateCheckStatus.OfflineOrUnavailable, currentNorm, CheckedAtUtc: checkedAtUtc);
        }
    }

    /// <summary>Strictly parses semantic version tags like <c>v2.0.0</c>, <c>2.1.3</c>, or <c>v2.1.0-etapa6</c>.</summary>
    public static bool TryParseSemVer(string? raw, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        var trimmed = raw.Trim();
        if (trimmed.StartsWith('v') || trimmed.StartsWith('V'))
            trimmed = trimmed[1..];

        // Strip any pre-release or build metadata suffix
        var dash = trimmed.IndexOfAny(['-', '+', ' ']);
        if (dash >= 0)
            trimmed = trimmed[..dash];

        var parts = trimmed.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is < 2 or > 4)
            return false;

        if (!int.TryParse(parts[0], out var major) || major is < 0 or > 999)
            return false;
        if (!int.TryParse(parts[1], out var minor) || minor is < 0 or > 999)
            return false;

        var patch = 0;
        if (parts.Length >= 3 && (!int.TryParse(parts[2], out patch) || patch is < 0 or > 9999))
            return false;

        version = new Version(major, minor, patch);
        return true;
    }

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

    public static string NormalizeVersionString(string? raw) =>
        TryParseSemVer(raw, out var v) ? $"{v.Major}.{v.Minor}.{v.Build}" : "2.0.0";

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
