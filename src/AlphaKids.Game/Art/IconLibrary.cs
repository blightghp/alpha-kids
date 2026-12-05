using System.Numerics;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Art;

/// <summary>
/// Procedural vector icon library for all <see cref="Domain.Art.ArtKeys"/> words, avatars and stickers.
/// Owner: Squad Art (M3) — keep public signature unchanged.
/// </summary>
public static class IconLibrary
{
    public static void Draw(string? key, Vector2 center, float size, float time = 0f)
    {
        if (string.IsNullOrWhiteSpace(key)) return;
        var r = size * 0.42f;
        Raylib.DrawCircleV(center, r, Theme.Yellow.Lighten(0.25f));
        Raylib.DrawCircleLinesV(center, r, Theme.Orange);
        var label = key.Length > 6 ? key[..6] : key;
        Text.DrawCentered(label.ToUpperInvariant(), center, size * 0.22f, Theme.Text, bold: true);
    }
}
