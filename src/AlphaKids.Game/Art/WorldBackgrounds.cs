using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Art;

/// <summary>
/// Animated 2D scenic backgrounds for each of the 5 Brazilian worlds.
/// Owner: Squad Art (M3) — keep public signature unchanged.
/// </summary>
public static class WorldBackgrounds
{
    public static void Draw(WorldTheme theme, float time)
    {
        var (top, bottom) = theme switch
        {
            WorldTheme.Praia => (Theme.Sky, Theme.Background),
            WorldTheme.Floresta => (Theme.Hex(0xA8E6CF), Theme.Background),
            WorldTheme.Arraial => (Theme.Hex(0xFFD3B6), Theme.Background),
            WorldTheme.Rio => (Theme.Hex(0xFFAAA5), Theme.Background),
            WorldTheme.Folclore => (Theme.Hex(0x3D405B), Theme.Hex(0x2B2D42)),
            _ => (Theme.Sky, Theme.Background),
        };
        Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, VirtualScreen.Height, top, bottom);
    }
}
