using AlphaKids.Game.Core;

namespace AlphaKids.Game;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        var options = LaunchOptions.Parse(args);
        new GameApp(options).Run();
    }
}
