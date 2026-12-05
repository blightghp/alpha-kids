using AlphaKids.Game.Core;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Developer launcher for jumping directly to a named scene via <c>--scene &lt;name&gt;</c>.
/// Owner: Squad Experience (M4) — register all scenes here as they are implemented.
/// </summary>
public static class DevSceneLauncher
{
    public static IScene? TryCreate(string name, GameServices services) =>
        name.ToLowerInvariant() switch
        {
            "splash" => new SplashScene(services),
            _ => null,
        };
}
