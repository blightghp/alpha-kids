using AlphaKids.Domain.Common;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Simulation;
using AlphaKids.Game.Core;
using AlphaKids.Game.Debug;
using AlphaKids.Infrastructure.Diagnostics;
using AlphaKids.Infrastructure.Persistence;

namespace AlphaKids.Game;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var options = LaunchOptions.Parse(args);
        var logsDir = UserDataPaths.GetLogsDirectory();
        CrashFlightRecorder.Instance.ConfigureContext(
            appVersion: AppVersionInfo.Current,
            logsDirectory: logsDir,
            seed: options.Seed);
        CrashFlightRecorder.Instance.RecordEvent("Startup", options.GoldenReplay ? "GoldenReplay" : "Interactive");

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            CrashFlightRecorder.Instance.WriteCrashReport(
                e.ExceptionObject as Exception,
                "AppDomain.UnhandledException");
        };

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            CrashFlightRecorder.Instance.WriteCrashReport(
                e.Exception,
                "TaskScheduler.UnobservedTaskException");
            e.SetObserved();
        };

        try
        {
            if (options.GoldenReplay)
            {
                var seed = options.Seed ?? 42;
                var runA = DeterministicReplayRunner.RunCanonical(seed);
                var runB = DeterministicReplayRunner.RunCanonical(seed);
                var exact = string.Equals(runA.FinalChecksumHex, runB.FinalChecksumHex, StringComparison.Ordinal);
                Console.WriteLine(
                    $"GOLDEN_REPLAY seed={seed} frames={runA.TotalFrames} exercises={runA.ExercisesExecuted} " +
                    $"sha256={runA.FinalChecksumHex} deterministic={exact}");
                return exact ? 0 : 1;
            }

            if (options.BenchJson)
            {
                var report = RunBenchmark(options);
                var json = report.ToJson();
                if (!string.IsNullOrEmpty(options.BenchJsonOutputPath)
                    && LaunchOptions.TryValidateSafeOutputPath(options.BenchJsonOutputPath, ".json", out var safeBenchPath))
                {
                    var benchDir = Path.GetDirectoryName(safeBenchPath);
                    if (!string.IsNullOrEmpty(benchDir))
                        Directory.CreateDirectory(benchDir);
                    var tmpPath = safeBenchPath + $".{Environment.ProcessId}.tmp";
                    try
                    {
                        File.WriteAllText(tmpPath, json);
                        File.Move(tmpPath, safeBenchPath, overwrite: true);
                    }
                    finally
                    {
                        if (File.Exists(tmpPath))
                            File.Delete(tmpPath);
                    }
                }
                Console.WriteLine(json);
                return report.Passed ? 0 : 1;
            }

            new GameApp(options).Run();
            return 0;
        }
        catch (Exception ex)
        {
            CrashFlightRecorder.Instance.WriteCrashReport(ex, "MainLoop");
            if (!options.BenchJson)
                return 1;

            // Sem medição não há veredito: código próprio, para não se confundir com orçamento estourado (1)
            Console.Error.WriteLine($"bench: {ex.Message}");
            return 2;
        }
    }

    private static BenchmarkAuditReport RunBenchmark(LaunchOptions options)
    {
        var singleLevel = options.QualityOverride is { } tier
            ? GraphicsQualityProfiles.TryFromTier(tier)
            : null;

        _ = BenchmarkSession.ResolveScenes(options); // recusa nome errado antes de abrir janela ou processos

        if (options.BenchHeadless)
            return BenchmarkAuditRunner.RunBudgetAudit(onlyLevel: singleLevel);
        if (singleLevel is null)
            return BenchmarkAuditRunner.RunMeasuredPerProfile(options);

        var app = new GameApp(options);
        app.Run();
        return app.BenchmarkReport
            ?? throw new InvalidOperationException("Medição interrompida antes do fim (janela fechada?).");
    }
}
