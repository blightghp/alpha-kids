using System.Numerics;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Art;

/// <summary>
/// Illustrated + procedural icon library for all <see cref="Domain.Art.ArtKeys"/> words, avatars and stickers.
/// Prefers the painted <see cref="LexiconIconAtlas"/> (<c>lexicon_icons</c>) whenever available and falls back
/// seamlessly piece-by-piece to <see cref="RetainedIllustrationCache"/> / procedural <c>WordIconsPart1/2</c>.
/// </summary>
public static class IconLibrary
{
    /// <summary>Active painted lexicon atlas bound by <see cref="GameApp"/> / lessons (null in clean public clones).</summary>
    internal static LexiconIconAtlas? ActiveLexicon { get; set; }

    /// <summary>
    /// Verdadeiro quando esta palavra tem aquarela pintada residente. Sem ela, o cartão mantém a própria moldura
    /// e o desenho de reserva volta a ganhar o aro de fundo.
    /// </summary>
    internal static bool HasPaintedWord(string? key) => ActiveLexicon is { IsAvailable: true } lexicon && lexicon.HasWord(key);

    public static void Draw(string? key, Vector2 center, float size, float time = 0f) =>
        Draw(key, center, size, time, alpha: 1f, tiltDeg: 0f);

    public static void Draw(string? key, Vector2 center, float size, float time, float alpha, float tiltDeg)
    {
        if (string.IsNullOrWhiteSpace(key) || size <= 1f || alpha <= 0.01f) return;

        // Prefere o pictograma pintado de lexicon_icons (0 B/quadro); sem arte local recua para o vetorial
        if (ActiveLexicon is { IsAvailable: true } lexicon
            && lexicon.TryDrawWord(key, center, size, alpha, tiltDeg))
        {
            return;
        }

        var k = key.Trim().ToLowerInvariant();
        if (RetainedIllustrationCache.Active is { } cache
            && cache.TryDrawCached(
                k,
                center,
                size,
                time,
                // static: capturar a chave criaria um objeto a cada ícone desenhado
                static (iconKey, c, s) => DrawImmediateNormalized(iconKey, c, s, 0f),
                alpha: alpha,
                tiltDeg: tiltDeg,
                animateMicroMotion: time > 0f))
        {
            return;
        }

        DrawImmediateNormalized(k, center, size, time);
    }

    /// <summary>Direct uncached immediate-mode draw (used by <see cref="RetainedIllustrationCache"/> baking and <see cref="GalleryScene"/>).</summary>
    public static void DrawImmediate(string? key, Vector2 center, float size, float time = 0f)
    {
        if (string.IsNullOrWhiteSpace(key) || size <= 1f) return;
        DrawImmediateNormalized(key.Trim().ToLowerInvariant(), center, size, time);
    }

    private static void DrawImmediateNormalized(string k, Vector2 center, float size, float time)
    {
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
        var idx = (int)(RetainedIllustrationCache.StableHash(key) % (uint)Theme.Playful.Length);
        var accent = Theme.Playful[idx];

        VectorArt.SoftShadow(center + new Vector2(0f, r * 0.12f), r * 0.94f, r * 0.88f, 0.16f);
        Raylib.DrawCircleV(center, r, accent);
        Raylib.DrawCircleV(center, r * 0.88f, Color.White);
        Raylib.DrawCircleV(center, r * 0.80f, accent.Lighten(0.55f));
        Shapes.DrawStar(center, r * 0.48f, accent, MathF.Sin(time * 2f) * 8f);
        VectorArt.Gloss(center + new Vector2(-r * 0.25f, -r * 0.30f), r * 0.26f, r * 0.12f, -32f, 0.45f);
    }
}
