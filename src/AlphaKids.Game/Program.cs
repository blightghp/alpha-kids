using AlphaKids.Domain.Simulation;
using AlphaKids.Game.Core;

namespace AlphaKids.Game;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var options = LaunchOptions.Parse(args);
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
}
