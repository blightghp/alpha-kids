using System.Globalization;
using System.Numerics;
using AlphaKids.Domain.Exercises;

namespace AlphaKids.Game.Core;

/// <summary>
/// Command-line options (developer &amp; QA tooling).
/// <code>
/// AlphaKids.exe                                   normal game
/// --minigame WordBuild [--difficulty 3]          minigame harness with sample exercises (any ExerciseType)
/// --scene gallery                                art gallery (icons, mascot, backgrounds)
/// --screenshot out.png --frames 90[,180,...]     capture the frame(s) and exit (one file per frame: out_90.png)
/// --click 640,400@60                             simulated click at virtual (x,y) on frame 60 (repeatable)
/// --hidden                                       hidden window (for automated screenshots)
/// --dev-services                                 force in-memory demo services (no persistence)
/// --seed 42                                      deterministic randomness
/// </code>
/// In screenshot mode the game runs with a fixed timestep of 1/60 s.
/// </summary>
public sealed class LaunchOptions
{
    public ExerciseType? MiniGame { get; private set; }
    public int Difficulty { get; private set; } = 1;
    public string? SceneName { get; private set; }
    public string? ScreenshotPath { get; private set; }
    public List<int> ScreenshotFrames { get; } = [];
    public List<(Vector2 Position, int Frame)> Clicks { get; } = [];
    public bool Hidden { get; private set; }
    public bool DevServices { get; private set; }
    public int? Seed { get; private set; }

    public bool IsScreenshotMode => ScreenshotPath is not null && ScreenshotFrames.Count > 0;

    public static LaunchOptions Parse(string[] args)
    {
        var o = new LaunchOptions();
        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            string Next() => i + 1 < args.Length ? args[++i] : "";
            switch (a)
            {
                case "--minigame":
                    o.MiniGame = Enum.Parse<ExerciseType>(Next(), ignoreCase: true);
                    break;
                case "--difficulty":
                    o.Difficulty = Math.Clamp(int.Parse(Next(), CultureInfo.InvariantCulture), 1, 5);
                    break;
                case "--scene":
                    o.SceneName = Next();
                    break;
                case "--screenshot":
                    o.ScreenshotPath = Next();
                    break;
                case "--frames":
                    o.ScreenshotFrames.AddRange(Next().Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(s => int.Parse(s, CultureInfo.InvariantCulture)));
                    break;
                case "--click":
                {
                    // x,y@frame
                    var spec = Next();
                    var at = spec.Split('@');
                    var xy = at[0].Split(',');
                    o.Clicks.Add((new Vector2(
                            float.Parse(xy[0], CultureInfo.InvariantCulture),
                            float.Parse(xy[1], CultureInfo.InvariantCulture)),
                        int.Parse(at[1], CultureInfo.InvariantCulture)));
                    break;
                }

                case "--hidden":
                    o.Hidden = true;
                    break;
                case "--dev-services":
                    o.DevServices = true;
                    break;
                case "--seed":
                    o.Seed = int.Parse(Next(), CultureInfo.InvariantCulture);
                    break;
            }
        }

        o.ScreenshotFrames.Sort();
        return o;
    }
}
