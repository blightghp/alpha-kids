using System.Numerics;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Art;

/// <summary>
/// Official brand visual identity renderer for <b>ALPHA KIDS</b> and <b>Léxikognos</b>.
/// Renders the playful 3D sticker-letter hero logo, animated open storybook emblem,
/// compact header logo, and discreet Léxikognos brand monogram.
/// </summary>
public static class BrandLogoRenderer
{
    private static readonly (string Glyph, Color Fill, Color Extrude, float BaseAngle, float OffsetX)[] AlphaLetters =
    [
        ("A", Theme.Hex(0xFFBE0B), Theme.Hex(0xC27D00), -5.5f, -190f),
        ("L", Theme.Hex(0x2EC96B), Theme.Hex(0x167E40),  4.0f,  -98f),
        ("P", Theme.Hex(0xFF7A29), Theme.Hex(0xB84607), -3.0f,  -10f),
        ("H", Theme.Hex(0xFF5A98), Theme.Hex(0xB8215D),  4.5f,   88f),
        ("A", Theme.Hex(0x1E7CF0), Theme.Hex(0x0E4699), -4.5f,  188f),
    ];

    /// <summary>
    /// Draws the signature animated hero logo centered around <paramref name="center"/>.
    /// Ideal size at scale = 1.0 occupies roughly 540 × 215 virtual px.
    /// </summary>
    public static void DrawHeroLogo(Vector2 center, float scale, float time, float appear = 1f)
    {
        var s = scale * Math.Clamp(appear, 0.05f, 1.08f);

        // 1. Warm radiant storybook aura behind logo
        var auraPulse = 1f + (0.04f * MathF.Sin(time * 2.4f));
        Raylib.DrawCircleGradient(
            center + new Vector2(0f, -8f * s),
            245f * s * auraPulse,
            Theme.Panel.WithAlpha(0.70f),
            Theme.Panel.WithAlpha(0f));

        // 2. Crown emblem: glowing open magical storybook + tropical leaves behind ALPHA
        DrawBookCrown(center + new Vector2(0f, -84f * s), s, time);

        // 3. Soft cloud-pill backing unifying the title silhouette
        var pillW = 524f * s;
        var pillH = 120f * s;
        var pillRect = new Rectangle(center.X - (pillW * 0.5f), center.Y - (64f * s), pillW, pillH);
        Raylib.DrawRectangleRounded(
            new Rectangle(pillRect.X, pillRect.Y + (8f * s), pillRect.Width, pillRect.Height),
            0.48f, 16, new Color(25, 65, 115, 42));
        Raylib.DrawRectangleRounded(pillRect, 0.48f, 16, Theme.Panel.WithAlpha(0.95f));
        Raylib.DrawRectangleRoundedLinesEx(pillRect, 0.48f, 16, 4.5f * s, Theme.Yellow);

        // 4. Playful 3D colorful sticker letters: A L P H A
        for (var i = 0; i < AlphaLetters.Length; i++)
        {
            var (glyph, fill, extrude, baseAngle, offX) = AlphaLetters[i];
            var wave = MathF.Sin((time * 3.0f) - (i * 0.62f));
            var bobY = wave * 4.5f * s;
            var tilt = baseAngle + (wave * 2.2f);
            var pos = center + new Vector2(offX * s, (-10f * s) + bobY);

            Text.DrawStickerGlyph(
                glyph,
                pos,
                104f * s,
                tilt,
                fill,
                Theme.Panel,
                extrude,
                outlinePx: 6.5f * s,
                extrudePx: 8.0f * s);
        }

        // 5. Bold cobalt-and-gold 3D "K I D S" badge nestled beneath ALPHA
        var kidsW = 248f * s;
        var kidsH = 58f * s;
        var kidsCenter = center + new Vector2(0f, 64f * s);
        var kidsRect = new Rectangle(kidsCenter.X - (kidsW * 0.5f), kidsCenter.Y - (kidsH * 0.5f), kidsW, kidsH);

        // 3D lip + main badge
        Raylib.DrawRectangleRounded(
            new Rectangle(kidsRect.X, kidsRect.Y + (6f * s), kidsRect.Width, kidsRect.Height),
            0.5f, 14, Theme.Hex(0x0C3470));
        Raylib.DrawRectangleRounded(kidsRect, 0.5f, 14, Theme.Primary);
        Raylib.DrawRectangleRoundedLinesEx(kidsRect, 0.5f, 14, 3.5f * s, Theme.Yellow);
        Raylib.DrawRectangleRounded(
            new Rectangle(kidsRect.X + (14f * s), kidsRect.Y + (4f * s), kidsRect.Width - (28f * s), 10f * s),
            0.5f, 8, Color.White.WithAlpha(0.24f));

        // Flanking golden stars
        var starSpin = time * 26f;
        Shapes.DrawStar(new Vector2(kidsRect.X + (26f * s), kidsCenter.Y), 12f * s, Theme.Yellow, starSpin);
        Shapes.DrawStar(new Vector2(kidsRect.X + kidsRect.Width - (26f * s), kidsCenter.Y), 12f * s, Theme.Yellow, -starSpin);

        Text.DrawStickerGlyph(
            "K I D S",
            kidsCenter + new Vector2(0f, -1f * s),
            40f * s,
            0f,
            Color.White,
            Theme.PrimaryDark,
            Theme.Hex(0x0A2A5C),
            outlinePx: 2.8f * s,
            extrudePx: 3.5f * s);

        // 6. Orbiting sparkles around the logo
        for (var k = 0; k < 5; k++)
        {
            var a = (time * 0.7f) + (k * 1.256f);
            var sp = center + new Vector2(MathF.Cos(a) * 282f * s, (-14f * s) + (MathF.Sin(a * 1.3f) * 62f * s));
            var sz = (6f + (4.5f * MathF.Abs(MathF.Sin((time * 2.8f) + k)))) * s;
            var col = k % 2 == 0 ? Theme.Yellow : Theme.Pink;
            Shapes.DrawSparkle(sp, sz, col.WithAlpha(0.9f), time * 55f);
        }
    }

    /// <summary>Draws a compact playful ALPHA KIDS brand pill suitable for secondary headers.</summary>
    public static void DrawCompactLogo(Vector2 center, float scale, float time)
    {
        var s = scale;
        var w = 224f * s;
        var h = 44f * s;
        var rect = new Rectangle(center.X - (w * 0.5f), center.Y - (h * 0.5f), w, h);

        Raylib.DrawRectangleRounded(new Rectangle(rect.X, rect.Y + (4f * s), rect.Width, rect.Height), 0.5f, 12, Theme.PrimaryDark);
        Raylib.DrawRectangleRounded(rect, 0.5f, 12, Theme.Panel);
        Raylib.DrawRectangleRoundedLinesEx(rect, 0.5f, 12, 2.5f * s, Theme.Yellow);

        Shapes.DrawStar(new Vector2(rect.X + (20f * s), center.Y), 9f * s, Theme.Yellow, time * 24f);
        Text.DrawDisplayCentered("ALPHA KIDS", center + new Vector2(8f * s, 0f), 25f * s, Theme.Primary);
    }

    /// <summary>Draws the discreet Léxikognos monogram (minimalist open book + cognitive spark).</summary>
    public static void DrawLexikognosMark(Vector2 center, float size, Color tint)
    {
        var r = size * 0.5f;
        // Left & right open pages
        VectorArt.Quad(
            center + new Vector2(-r, -r * 0.30f),
            center + new Vector2(-r * 0.08f, -r * 0.12f),
            center + new Vector2(-r * 0.08f, r * 0.62f),
            center + new Vector2(-r, r * 0.42f),
            tint);
        VectorArt.Quad(
            center + new Vector2(r * 0.08f, -r * 0.12f),
            center + new Vector2(r, -r * 0.30f),
            center + new Vector2(r, r * 0.42f),
            center + new Vector2(r * 0.08f, r * 0.62f),
            tint);
        // Tiny cognitive star rising from center spine
        Shapes.DrawSparkle(center + new Vector2(0f, -r * 0.58f), r * 0.42f, Theme.Yellow.Darken(0.08f), 0f);
    }

    private static void DrawBookCrown(Vector2 pos, float s, float time)
    {
        var floatY = MathF.Sin(time * 2.5f) * 3f * s;
        var c = pos + new Vector2(0f, floatY);

        // Tropical green leaf accents behind the book
        VectorArt.Petal(c + new Vector2(-46f * s, 10f * s), 48f * s, 22f * s, -148f, Theme.Green);
        VectorArt.Petal(c + new Vector2(46f * s, 10f * s), 48f * s, 22f * s, -32f, Theme.Green);
        VectorArt.Petal(c + new Vector2(-34f * s, -2f * s), 34f * s, 15f * s, -125f, Theme.GreenDark);
        VectorArt.Petal(c + new Vector2(34f * s, -2f * s), 34f * s, 15f * s, -55f, Theme.GreenDark);

        // Warm golden halo radiating from the book pages
        Raylib.DrawCircleGradient(c + new Vector2(0f, -6f * s), 52f * s, Theme.Yellow.WithAlpha(0.55f), Theme.Yellow.WithAlpha(0f));

        // Open magical storybook cover + parchment pages
        VectorArt.Quad(
            c + new Vector2(-50f * s, -10f * s),
            c + new Vector2(0f, 2f * s),
            c + new Vector2(0f, 28f * s),
            c + new Vector2(-54f * s, 18f * s),
            Theme.Primary);
        VectorArt.Quad(
            c + new Vector2(0f, 2f * s),
            c + new Vector2(50f * s, -10f * s),
            c + new Vector2(54f * s, 18f * s),
            c + new Vector2(0f, 28f * s),
            Theme.PrimaryDark);

        // Cream open pages
        VectorArt.Quad(
            c + new Vector2(-44f * s, -16f * s),
            c + new Vector2(-2f * s, -4f * s),
            c + new Vector2(-2f * s, 22f * s),
            c + new Vector2(-46f * s, 12f * s),
            Theme.Panel);
        VectorArt.Quad(
            c + new Vector2(2f * s, -4f * s),
            c + new Vector2(44f * s, -16f * s),
            c + new Vector2(46f * s, 12f * s),
            c + new Vector2(2f * s, 22f * s),
            Theme.Background);

        // Magic stars lifting off the open book
        for (var i = -1; i <= 1; i++)
        {
            var sy = (-24f - (10f * MathF.Abs(MathF.Sin((time * 2.8f) + i)))) * s;
            var starPos = c + new Vector2(i * 19f * s, sy);
            Shapes.DrawStar(starPos, (i == 0 ? 11f : 8f) * s, i == 0 ? Theme.Yellow : Theme.Orange, time * 35f);
        }
    }
}
