using System.Numerics;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Art;

public enum MascotMood
{
    Idle,
    Talking,
    Happy,
    Thinking,
    Encouraging,
    Celebrating,
}

/// <summary>
/// Procedural animated renderer for Lalá, a arara-azul (hyacinth macaw mascot).
/// Owner: Squad Art (M3) — keep public signature unchanged.
/// </summary>
public static class MascotRenderer
{
    public static void Draw(Vector2 center, float scale, MascotMood mood, float time, bool flipX = false)
    {
        var bob = MathF.Sin(time * 3f) * 4f * scale;
        var pos = center + new Vector2(0, bob);
        Raylib.DrawCircleV(pos, 42 * scale, Theme.Primary);
        Raylib.DrawCircleV(pos + new Vector2((flipX ? -1 : 1) * 14 * scale, -10 * scale), 10 * scale, Theme.Yellow);
        Raylib.DrawCircleV(pos + new Vector2((flipX ? -1 : 1) * 16 * scale, -10 * scale), 5 * scale, Theme.Text);
    }
}
