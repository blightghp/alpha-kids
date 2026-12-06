using AlphaKids.Infrastructure.Diagnostics;

namespace AlphaKids.Infrastructure.Tests;

public sealed class CrashFlightRecorderTests : IDisposable
{
    private readonly string _tempRoot;

    public CrashFlightRecorderTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "AlphaKids_CrashTests_" + Guid.NewGuid().ToString("N"));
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
            // Ignore transient cleanup locks.
        }
    }

    [Fact]
    public void RingBuffer_CapsAt64Events_AndPreservesChronologicalOrder()
    {
        var recorder = new CrashFlightRecorder(_tempRoot);
        var t0 = new DateTimeOffset(2026, 12, 6, 14, 0, 0, TimeSpan.Zero);

        for (var i = 0; i < 80; i++)
            recorder.RecordEvent("Scene.Go", $"Scene_{i:D2}", t0.AddSeconds(i));

        var snap = recorder.GetEventsSnapshot();
        Assert.Equal(CrashFlightRecorder.RingCapacity, snap.Count);
        Assert.Equal("Scene_16", snap[0].Detail);
        Assert.Equal("Scene_79", snap[^1].Detail);
    }

    [Fact]
    public void WriteCrashReport_CreatesAtomicZeroPiiLog_SanitizesUserProfile_AndRotatesToMax10()
    {
        var logsDir = Path.Combine(_tempRoot, "logs");
        var recorder = new CrashFlightRecorder(logsDir);
        recorder.ConfigureContext(
            appVersion: "2.1.1",
            logsDirectory: logsDir,
            gpuLabel: "Intel UHD 600",
            graphicsTier: "Medium",
            speechBackend: "Windows OneCore + DSP",
            seed: 42);
        recorder.RecordEvent("Scene.Push", "ParentalGateOverlay");

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var syntheticEx = new InvalidOperationException($"Failure touching {Path.Combine(home, "secret_file.json")}");

        var baseTime = new DateTimeOffset(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);
        string? lastWritten = null;
        for (var i = 0; i < 13; i++)
        {
            lastWritten = recorder.WriteCrashReport(syntheticEx, "UnitTest", utcNow: baseTime.AddMilliseconds(i * 50));
            Assert.NotNull(lastWritten);
            Assert.True(File.Exists(lastWritten));
        }

        // Rotation keeps at most 10 files and zero leftover .tmp files
        var logFiles = Directory.GetFiles(logsDir, "crash-*.log");
        var tmpFiles = Directory.GetFiles(logsDir, "*.tmp");
        Assert.Equal(CrashFlightRecorder.MaxRetainedCrashLogs, logFiles.Length);
        Assert.Empty(tmpFiles);

        var content = File.ReadAllText(lastWritten!);
        Assert.Contains("ALPHA KIDS — CRASH FLIGHT RECORDER (ZERO-PII / LGPD)", content);
        Assert.Contains("AppVersion   : 2.1.1", content);
        Assert.Contains("Scene.Push: ParentalGateOverlay", content);
        Assert.Contains("<USER_HOME>", content);
        if (!string.IsNullOrWhiteSpace(home))
            Assert.DoesNotContain(home, content, StringComparison.OrdinalIgnoreCase);

        var summary = recorder.GetSummary();
        Assert.Equal(CrashFlightRecorder.MaxRetainedCrashLogs, summary.CrashCount);
        Assert.Equal(Path.GetFileName(lastWritten), summary.LatestFileName);
    }

    [Fact]
    public void GetSummary_WhenDirectoryDoesNotExist_ReturnsZeroWithoutThrowing()
    {
        var missing = Path.Combine(_tempRoot, "non_existent_logs");
        var recorder = new CrashFlightRecorder(missing);

        var summary = recorder.GetSummary();
        Assert.Equal(0, summary.CrashCount);
        Assert.Null(summary.LatestFileName);
    }
}
