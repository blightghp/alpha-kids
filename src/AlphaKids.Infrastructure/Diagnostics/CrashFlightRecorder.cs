using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using AlphaKids.Domain.Common;
using AlphaKids.Infrastructure.Persistence;

namespace AlphaKids.Infrastructure.Diagnostics;

/// <summary>One bounded, non-PII diagnostic breadcrumb captured in the in-memory flight recorder ring buffer.</summary>
public readonly record struct FlightEvent(DateTimeOffset TimestampUtc, string Category, string Detail);

/// <summary>Summary of locally stored crash logs displayed in the Educator Panel (System &amp; AI tab).</summary>
public sealed record CrashLogSummary(
    string LogsDirectory,
    int CrashCount,
    string? LatestFileName,
    DateTimeOffset? LatestCrashUtc);

/// <summary>
/// Thread-safe, zero-PII local Crash Flight Recorder (ADR-0013 / Stage P-01, inspired by NSDI '16 fault minimization).
/// Keeps a fixed 64-event ring buffer of navigation/state breadcrumbs (zero child names or personal data — LGPD Art. 14),
/// writes atomic crash logs with sanitized user paths under <c>%USERPROFILE%\.alphakids\logs</c>, enforces anti-symlink
/// checks (CWE-59), and rotates automatically to at most 10 files (CWE-400).
/// </summary>
public sealed class CrashFlightRecorder
{
    public const int RingCapacity = 64;
    public const int MaxRetainedCrashLogs = 10;
    public const int MaxReportChars = 32_768;

    private readonly object _sync = new();
    private readonly FlightEvent[] _ring = new FlightEvent[RingCapacity];
    private int _ringHead;
    private int _ringCount;

    private string _appVersion = AppVersionInfo.Current;
    private string _gpuLabel = "(não detectada)";
    private string _graphicsTier = "Auto";
    private string _speechBackend = "(não inicializado)";
    private string _logsDirectory;
    private int? _seed;

    public static CrashFlightRecorder Instance { get; } = new();

    public CrashFlightRecorder(string? logsDirectory = null)
    {
        _logsDirectory = string.IsNullOrWhiteSpace(logsDirectory)
            ? UserDataPaths.GetLogsDirectory()
            : Path.GetFullPath(logsDirectory);
    }

    public string LogsDirectory
    {
        get
        {
            lock (_sync)
            {
                return _logsDirectory;
            }
        }
    }

    public void ConfigureContext(
        string? appVersion = null,
        string? logsDirectory = null,
        string? gpuLabel = null,
        string? graphicsTier = null,
        string? speechBackend = null,
        int? seed = null)
    {
        lock (_sync)
        {
            if (!string.IsNullOrWhiteSpace(appVersion)) _appVersion = SanitizeSingleLine(appVersion, 32);
            if (!string.IsNullOrWhiteSpace(logsDirectory)) _logsDirectory = Path.GetFullPath(logsDirectory);
            if (!string.IsNullOrWhiteSpace(gpuLabel)) _gpuLabel = SanitizeSingleLine(gpuLabel, 120);
            if (!string.IsNullOrWhiteSpace(graphicsTier)) _graphicsTier = SanitizeSingleLine(graphicsTier, 32);
            if (!string.IsNullOrWhiteSpace(speechBackend)) _speechBackend = SanitizeSingleLine(speechBackend, 80);
            if (seed.HasValue) _seed = seed;
        }
    }

    /// <summary>Records a non-PII diagnostic event into the bounded 64-entry ring buffer.</summary>
    public void RecordEvent(string category, string detail, DateTimeOffset? utcNow = null)
    {
        var safeCat = SanitizeSingleLine(category, 24);
        var safeDetail = SanitizeSingleLine(detail, 96);
        var stamp = utcNow ?? DateTimeOffset.UtcNow;

        lock (_sync)
        {
            _ring[_ringHead] = new FlightEvent(stamp, safeCat, safeDetail);
            _ringHead = (_ringHead + 1) % RingCapacity;
            if (_ringCount < RingCapacity) _ringCount++;
        }
    }

    /// <summary>Returns an ordered snapshot (oldest to newest) of the buffered diagnostic breadcrumbs.</summary>
    public IReadOnlyList<FlightEvent> GetEventsSnapshot()
    {
        lock (_sync)
        {
            if (_ringCount == 0) return [];
            var result = new FlightEvent[_ringCount];
            var start = (_ringHead - _ringCount + RingCapacity) % RingCapacity;
            for (var i = 0; i < _ringCount; i++)
                result[i] = _ring[(start + i) % RingCapacity];
            return result;
        }
    }

    /// <summary>
    /// Formats and atomically persists a zero-PII crash report to disk.
    /// Never throws even if the filesystem is unwritable, full, or blocked by symlink policy.
    /// </summary>
    public string? WriteCrashReport(
        Exception? exception,
        string source,
        string? logsDirectoryOverride = null,
        DateTimeOffset? utcNow = null)
    {
        try
        {
            var stamp = utcNow ?? DateTimeOffset.UtcNow;
            string targetDir;
            string appVersion;
            string gpuLabel;
            string graphicsTier;
            string speechBackend;
            int? seed;
            FlightEvent[] events;

            lock (_sync)
            {
                targetDir = string.IsNullOrWhiteSpace(logsDirectoryOverride)
                    ? _logsDirectory
                    : Path.GetFullPath(logsDirectoryOverride);
                appVersion = _appVersion;
                gpuLabel = _gpuLabel;
                graphicsTier = _graphicsTier;
                speechBackend = _speechBackend;
                seed = _seed;

                events = new FlightEvent[_ringCount];
                var start = (_ringHead - _ringCount + RingCapacity) % RingCapacity;
                for (var i = 0; i < _ringCount; i++)
                    events[i] = _ring[(start + i) % RingCapacity];
            }

            if (ContainsReparsePoint(targetDir))
                return null;

            Directory.CreateDirectory(targetDir);
            if (ContainsReparsePoint(targetDir))
                return null;

            var report = BuildSanitizedReportText(
                exception,
                source,
                stamp,
                appVersion,
                gpuLabel,
                graphicsTier,
                speechBackend,
                seed,
                events);

            var fileName = $"crash-{stamp:yyyyMMdd-HHmmss-fff}.log";
            var finalPath = Path.Combine(targetDir, fileName);
            var tmpPath = Path.Combine(targetDir, $".{fileName}.{Guid.NewGuid():N}.tmp");

            File.WriteAllText(tmpPath, report, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tmpPath, finalPath, overwrite: true);

            RotateOldCrashLogs(targetDir);
            return finalPath;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Reads a non-PII summary of crash logs currently stored in the logs directory.</summary>
    public CrashLogSummary GetSummary(string? logsDirectoryOverride = null)
    {
        var dir = string.IsNullOrWhiteSpace(logsDirectoryOverride)
            ? LogsDirectory
            : Path.GetFullPath(logsDirectoryOverride);

        try
        {
            if (!Directory.Exists(dir) || ContainsReparsePoint(dir))
                return new CrashLogSummary(dir, 0, null, null);

            var files = Directory.EnumerateFiles(dir, "crash-*.log", SearchOption.TopDirectoryOnly)
                .Select(p => new FileInfo(p))
                .Where(fi => (fi.Attributes & FileAttributes.ReparsePoint) == 0)
                .OrderByDescending(fi => fi.LastWriteTimeUtc)
                .ThenByDescending(fi => fi.Name, StringComparer.Ordinal)
                .ToList();

            if (files.Count == 0)
                return new CrashLogSummary(dir, 0, null, null);

            var latest = files[0];
            return new CrashLogSummary(
                dir,
                files.Count,
                latest.Name,
                new DateTimeOffset(DateTime.SpecifyKind(latest.LastWriteTimeUtc, DateTimeKind.Utc)));
        }
        catch
        {
            return new CrashLogSummary(dir, 0, null, null);
        }
    }

    /// <summary>Scrubs local OS user profile paths and usernames so crash logs remain strictly zero-PII.</summary>
    public static string SanitizeTextForPrivacy(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
            return string.Empty;

        var text = raw;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(home))
        {
            text = text.Replace(home, "<USER_HOME>", StringComparison.OrdinalIgnoreCase);
            var slashHome = home.Replace('\\', '/');
            text = text.Replace(slashHome, "<USER_HOME>", StringComparison.OrdinalIgnoreCase);
        }

        var user = Environment.UserName;
        if (!string.IsNullOrWhiteSpace(user) && user.Length >= 2)
        {
            text = text.Replace($@"\Users\{user}\", @"\Users\<USER>\", StringComparison.OrdinalIgnoreCase);
            text = text.Replace($"/Users/{user}/", "/Users/<USER>/", StringComparison.OrdinalIgnoreCase);
            text = text.Replace($"/home/{user}/", "/home/<USER>/", StringComparison.OrdinalIgnoreCase);
        }

        return text;
    }

    public static bool ContainsReparsePoint(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            var dir = new DirectoryInfo(full);
            while (dir is not null)
            {
                if (dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint) != 0)
                    return true;
                dir = dir.Parent;
            }

            return false;
        }
        catch
        {
            return true;
        }
    }

    private static string BuildSanitizedReportText(
        Exception? exception,
        string source,
        DateTimeOffset stamp,
        string appVersion,
        string gpuLabel,
        string graphicsTier,
        string speechBackend,
        int? seed,
        FlightEvent[] events)
    {
        var sb = new StringBuilder(2048);
        sb.AppendLine("=== ALPHA KIDS — CRASH FLIGHT RECORDER (ZERO-PII / LGPD) ===");
        sb.AppendLine($"TimestampUtc : {stamp.ToString("O", CultureInfo.InvariantCulture)}");
        sb.AppendLine($"AppVersion   : {appVersion}");
        sb.AppendLine($"Source       : {SanitizeSingleLine(source, 64)}");
        sb.AppendLine($"OS           : {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
        sb.AppendLine($"Runtime      : {RuntimeInformation.FrameworkDescription}");
        sb.AppendLine($"GPU          : {gpuLabel}");
        sb.AppendLine($"GraphicsTier : {graphicsTier}");
        sb.AppendLine($"SpeechEngine : {speechBackend}");
        sb.AppendLine($"Seed         : {(seed.HasValue ? seed.Value.ToString(CultureInfo.InvariantCulture) : "none")}");
        sb.AppendLine();

        sb.AppendLine("--- EXCEPTION ---");
        if (exception is null)
        {
            sb.AppendLine("(non-Exception unhandled termination object)");
        }
        else
        {
            var cur = exception;
            var depth = 0;
            while (cur is not null && depth < 6)
            {
                if (depth > 0) sb.AppendLine($"--- INNER EXCEPTION #{depth} ---");
                sb.AppendLine($"Type    : {cur.GetType().FullName}");
                sb.AppendLine($"Message : {SanitizeTextForPrivacy(cur.Message)}");
                if (!string.IsNullOrWhiteSpace(cur.StackTrace))
                {
                    sb.AppendLine("StackTrace:");
                    sb.AppendLine(SanitizeTextForPrivacy(cur.StackTrace));
                }

                cur = cur.InnerException;
                depth++;
            }
        }

        sb.AppendLine();
        sb.AppendLine($"--- FLIGHT BREADCRUMBS (LAST {events.Length} EVENTS, ZERO PII) ---");
        foreach (var ev in events)
        {
            sb.AppendLine($"[{ev.TimestampUtc.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)}] {ev.Category}: {ev.Detail}");
        }

        if (sb.Length > MaxReportChars)
        {
            sb.Length = MaxReportChars - 32;
            sb.AppendLine().AppendLine("... [truncated at 32 KB safety cap]");
        }

        return sb.ToString();
    }

    private static void RotateOldCrashLogs(string dir)
    {
        try
        {
            var files = Directory.EnumerateFiles(dir, "crash-*.log", SearchOption.TopDirectoryOnly)
                .Select(p => new FileInfo(p))
                .Where(fi => (fi.Attributes & FileAttributes.ReparsePoint) == 0)
                .OrderByDescending(fi => fi.LastWriteTimeUtc)
                .ThenByDescending(fi => fi.Name, StringComparer.Ordinal)
                .Skip(MaxRetainedCrashLogs)
                .ToList();

            foreach (var old in files)
            {
                try
                {
                    old.Delete();
                }
                catch
                {
                    // Best-effort rotation.
                }
            }
        }
        catch
        {
            // Best-effort rotation.
        }
    }

    private static string SanitizeSingleLine(string? value, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(value)) return "-";
        var clean = SanitizeTextForPrivacy(value).Replace('\r', ' ').Replace('\n', ' ').Trim();
        return clean.Length <= maxLen ? clean : clean[..maxLen];
    }
}
