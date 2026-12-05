using System.Numerics;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Art;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Splash screen shown at startup.
/// Owner: Squad Experience (M4) — replace placeholder with full animated intro transitioning to ProfileSelectScene.
/// </summary>
public sealed class SplashScene(GameServices services) : Scene(services)
{
    protected override void OnUpdate(float dt)
    {
    }

    protected override void OnDraw()
    {
        WorldBackgrounds.Draw(WorldTheme.Praia, Time);
        MascotRenderer.Draw(new Vector2(640, 290), 1.6f, MascotMood.Happy, Time);
        Text.DrawShadowed("ALPHA KIDS", new Vector2(640, 440), 74, Theme.Primary, bold: true);
        Text.DrawCentered("Aprender a ler brincando", 640, 510, 32, Theme.Text);
    }
}
