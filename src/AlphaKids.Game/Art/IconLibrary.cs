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
        if (string.IsNullOrWhiteSpace(key) || size <= 1f) return;

        var k = key.Trim().ToLowerInvariant();

        if (k.StartsWith("avatar_", StringComparison.Ordinal) &&
            StickerAndAvatarIcons.TryDrawAvatar(k, center, size, time))
        {
            return;
        }

        if (k.StartsWith("fig_", StringComparison.Ordinal) &&
            StickerAndAvatarIcons.TryDrawSticker(k, center, size, time))
        {
            return;
        }

        if (WordIconsPart1.TryDraw(k, center, size, time)) return;
        if (WordIconsPart2.TryDraw(k, center, size, time)) return;

        DrawFallbackBadge(k, center, size, time);
    }

    private static void DrawFallbackBadge(string key, Vector2 center, float size, float time)
    {
        var r = size * 0.44f;
        var idx = (int)((uint)StringComparer.Ordinal.GetHashCode(key) % (uint)Theme.Playful.Length);
        var accent = Theme.Playful[idx];

        VectorArt.SoftShadow(center + new Vector2(0f, r * 0.12f), r * 0.94f, r * 0.88f, 0.16f);
        Raylib.DrawCircleV(center, r, accent);
        Raylib.DrawCircleV(center, r * 0.88f, Color.White);
        Raylib.DrawCircleV(center, r * 0.80f, accent.Lighten(0.55f));
        Shapes.DrawStar(center, r * 0.48f, accent, MathF.Sin(time * 2f) * 8f);
        VectorArt.Gloss(center + new Vector2(-r * 0.25f, -r * 0.30f), r * 0.26f, r * 0.12f, -32f, 0.45f);
    }
}
