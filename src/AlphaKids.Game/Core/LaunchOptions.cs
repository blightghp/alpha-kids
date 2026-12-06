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
/// --perf                                         show live Stage 2/6 performance &amp; memory telemetry HUD (F3 toggles)
/// --quality eco|high|auto                        override graphics tier for deterministic QA benchmarking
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
    public bool ShowPerfHud { get; private set; }
    public Domain.Progress.GraphicsQualityTier? QualityOverride { get; private set; }

    public bool IsScreenshotMode => ScreenshotPath is not null && ScreenshotFrames.Count > 0;

    public static LaunchOptions Parse(string[] args)
    {
        var o = new LaunchOptions();
        if (args is null) return o;

        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            string Next() => i + 1 < args.Length ? args[++i] : "";
            switch (a)
            {
                case "--minigame":
                    if (Enum.TryParse<ExerciseType>(Next(), ignoreCase: true, out var parsedType))
                        o.MiniGame = parsedType;
                    break;
                case "--difficulty":
                    if (int.TryParse(Next(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var diff))
                        o.Difficulty = Math.Clamp(diff, 1, 5);
                    break;
                case "--scene":
                    var scene = Next().Trim();
                    if (scene.Length > 0 && scene.Length <= 48)
                        o.SceneName = scene;
                    break;
                case "--screenshot":
                    var shot = Next().Trim();
                    if (shot.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                        o.ScreenshotPath = shot;
                    break;
                case "--frames":
                    foreach (var token in Next().Split(',', StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var frame)
                            && frame is >= 0 and <= 36_000)
                        {
                            o.ScreenshotFrames.Add(frame);
                        }
                    }

                    break;
                case "--click":
                {
                    // x,y@frame
                    var spec = Next();
                    var at = spec.Split('@');
                    if (at.Length == 2)
                    {
                        var xy = at[0].Split(',');
                        if (xy.Length == 2
                            && float.TryParse(xy[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var cx)
                            && float.TryParse(xy[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var cy)
                            && int.TryParse(at[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var frame)
                            && frame is >= 0 and <= 36_000)
                        {
                            o.Clicks.Add((new Vector2(cx, cy), frame));
                        }
                    }

                    break;
                }

                case "--hidden":
                    o.Hidden = true;
                    break;
                case "--dev":
                case "--dev-services":
                    o.DevServices = true;
                    break;
                case "--seed":
                    if (int.TryParse(Next(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seed))
                        o.Seed = seed;
                    break;
                case "--perf":
                    o.ShowPerfHud = true;
                    break;
                case "--quality":
                    if (Enum.TryParse<Domain.Progress.GraphicsQualityTier>(Next(), ignoreCase: true, out var q))
                        o.QualityOverride = q;
                    break;
            }
        }

        o.ScreenshotFrames.Sort();
        return o;
    }
}
