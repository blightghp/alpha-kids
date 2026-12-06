using AlphaKids.Domain.Common;
using AlphaKids.Domain.Simulation;
using AlphaKids.Game.Core;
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

            new GameApp(options).Run();
            return 0;
        }
        catch (Exception ex)
        {
            CrashFlightRecorder.Instance.WriteCrashReport(ex, "MainLoop");
            return 1;
        }
    }
}
