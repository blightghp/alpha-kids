using System.Numerics;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Art;

/// <summary>
/// Animated 2D scenic storybook backgrounds for each of the 5 Brazilian worlds.
/// Keeps the central play zone calm and dyslexia-friendly while framing the edges with rich Brazilian scenery.
/// Owner: Squad Art (M3) — keep public signature unchanged.
/// </summary>
public static class WorldBackgrounds
{
    private const float W = VirtualScreen.Width;
    private const float H = VirtualScreen.Height;

    private static readonly Color[] BandeirinhaColors =
    [
        Theme.Red,
        Theme.Yellow,
        Theme.Primary,
        Theme.Green,
        Theme.Pink,
        Theme.Orange,
    ];

    public static void Draw(WorldTheme theme, float time)
    {
        switch (theme)
        {
            case WorldTheme.Praia:
                DrawPraia(time);
                break;
            case WorldTheme.Floresta:
                DrawFloresta(time);
                break;
            case WorldTheme.Arraial:
                DrawArraial(time);
                break;
            case WorldTheme.Rio:
                DrawRio(time);
                break;
            case WorldTheme.Folclore:
                DrawFolclore(time);
                break;
            default:
                DrawPraia(time);
                break;
        }

        ApplyStorybookBiomeWash(theme);
    }

    private static void ApplyStorybookBiomeWash(WorldTheme theme)
    {
        var atlas = SingleBiomeAtlasManager.Active;
        var shaders = ShaderLibrary.Active;
        if (atlas is null || shaders is null || !shaders.IsStorybookSurfaceReady)
            return;

        // Strict Single-Biome Residency: ensures only the active biome atlas is resident in VRAM
        var tex = atlas.EnsureBiomeLoaded(theme, ecoMode: VirtualScreen.RenderScale <= 1.05f);
        if (tex.Id == 0) return;

        var (tint, strength, vignette) = theme switch
        {
            WorldTheme.Praia => (Theme.Hex(0xFFF6DF), 0.11f, 0.28f),
            WorldTheme.Floresta => (Theme.Hex(0xEFF9EC), 0.12f, 0.34f),
            WorldTheme.Arraial => (Theme.Hex(0xFFF1DC), 0.12f, 0.32f),
            WorldTheme.Rio => (Theme.Hex(0xFAF0F8), 0.11f, 0.30f),
            WorldTheme.Folclore => (Theme.Hex(0x1E2647), 0.14f, 0.42f),
            _ => (Theme.Hex(0xFFF6DF), 0.11f, 0.28f),
        };

        shaders.TryDrawStorybookWash(VirtualScreen.Bounds, tex, tint, strength, vignette);
    }

    // -------------------------------------------------------------------------
    // 1. PRAIA DAS VOGAIS — Bahia beach, turquoise waves, golden sand & palms
    // -------------------------------------------------------------------------
    private static void DrawPraia(float time)
    {
        // Soft sunlit tropical sky gradient (calm cream-blue in play center)
        Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, 465, Theme.Hex(0x88D4FF), Theme.Hex(0xFDF5E0));
        Raylib.DrawRectangle(0, 460, VirtualScreen.Width, VirtualScreen.Height - 460, Theme.Hex(0xFDF5E0));

        // Warm glowing sun at upper-right with gently rotating rays
        var sunPos = new Vector2(1122f, 108f);
        Raylib.DrawCircleV(sunPos, 118f, Theme.Yellow.WithAlpha(0.12f));
        Raylib.DrawCircleV(sunPos, 82f, Theme.Yellow.WithAlpha(0.22f));
        for (var i = 0; i < 10; i++)
        {
            var a = (time * 6f) + (i * 36f);
            VectorArt.Petal(sunPos, 74f, 14f, a, Theme.Yellow.WithAlpha(0.35f), 6);
        }

        Raylib.DrawCircleV(sunPos, 46f, Theme.Hex(0xFFE074));
        Raylib.DrawCircleV(sunPos, 38f, Theme.Hex(0xFFF3B0));

        // Fluffy drifting clouds across the top sky
        DrawDriftingCloud(time, 180f, 88f, 14f, 0.92f, Color.White.WithAlpha(0.86f));
        DrawDriftingCloud(time, 690f, 70f, 10f, 0.72f, Color.White.WithAlpha(0.72f));
        DrawDriftingCloud(time, 990f, 132f, 12f, 0.80f, Color.White.WithAlpha(0.78f));

        // Soft distant coastal headlands on far edges
        VectorArt.WaveBand(0f, 340f, 456f, 480f, 22f, 0.011f, -0.4f, Theme.Hex(0x9FD6C2).WithAlpha(0.7f), 18);
        VectorArt.WaveBand(940f, W, 456f, 480f, 20f, 0.012f, 1.2f, Theme.Hex(0x9FD6C2).WithAlpha(0.7f), 18);

        // Animated layered turquoise Bahia ocean waves
        VectorArt.WaveBand(0f, W, 468f, 600f, 6f, 0.010f, time * 0.9f, Theme.Hex(0x47C9C4), 44);
        VectorArt.WaveBand(0f, W, 502f, 610f, 8f, 0.014f, (-time * 1.1f) + 1.2f, Theme.Hex(0x2EB8B0), 44);
        VectorArt.WaveBand(0f, W, 536f, 620f, 6f, 0.018f, (time * 1.3f) + 2.4f, Theme.Hex(0x7DE2DA).WithAlpha(0.85f), 44);

        // Gentle sunlit water sparkles
        for (var i = 0; i < 9; i++)
        {
            var sx = 120f + (i * 128f) + (MathF.Sin((time * 0.8f) + i) * 14f);
            var sy = 486f + ((i % 3) * 18f);
            var alpha = 0.25f + (0.25f * MathF.Sin((time * 2.5f) + (i * 1.3f)));
            VectorArt.Capsule(new Vector2(sx - 12f, sy), new Vector2(sx + 12f, sy), 2.2f, Color.White.WithAlpha(alpha));
        }

        // Golden Bahia beach sand dunes
        VectorArt.WaveBand(0f, W, 566f, H, 10f, 0.0055f, 0.4f, Theme.Hex(0xF6DFA9), 40);
        VectorArt.WaveBand(0f, W, 624f, H, 14f, 0.0045f, 2.3f, Theme.Hex(0xEED08E), 40);

        // Cute seashells & starfish tucked near bottom corners
        DrawShell(new Vector2(184f, 672f), 14f, Theme.Hex(0xF7B2B7));
        DrawShell(new Vector2(1070f, 668f), 13f, Theme.Hex(0xFFF0D4));
        Shapes.DrawStar(new Vector2(1148f, 686f), 15f, Theme.Orange.Lighten(0.15f), 18f);
        Shapes.DrawStar(new Vector2(1148f, 686f), 8f, Theme.Orange.Lighten(0.4f), 18f);

        // Framing swaying coconut palm trees on far left & far right edges
        DrawPalmTree(new Vector2(36f, 710f), new Vector2(88f, 360f), new Vector2(132f, 178f), 1f, time);
        DrawPalmTree(new Vector2(1248f, 710f), new Vector2(1194f, 370f), new Vector2(1146f, 196f), -1f, time + 1.4f);
    }

    private static void DrawPalmTree(Vector2 basePt, Vector2 midPt, Vector2 crownPt, float dir, float time)
    {
        var sway = MathF.Sin(time * 1.15f) * 8f;
        var tip = crownPt + new Vector2(sway * 0.7f, MathF.Abs(sway) * 0.2f);

        // Segmented warm curved palm trunk
        VectorArt.BezierCurve(basePt, midPt, tip, 26f, Theme.Hex(0x8C5E36), 14);
        VectorArt.BezierCurve(basePt + new Vector2(4f * dir, 0f), midPt + new Vector2(3f * dir, 0f), tip, 16f, Theme.Hex(0xA67346), 14);

        // Coconuts tucked right under crown
        Raylib.DrawCircleV(tip + new Vector2(-10f, 14f), 11f, Theme.Hex(0x633E20));
        Raylib.DrawCircleV(tip + new Vector2(10f, 16f), 11f, Theme.Hex(0x754A28));
        Raylib.DrawCircleV(tip + new Vector2(0f, 20f), 10f, Theme.Hex(0x57351A));

        // Lush arching palm fronds swaying in the breeze
        ReadOnlySpan<float> frondAngles = [-168f, -138f, -104f, -64f, -26f, 12f];
        ReadOnlySpan<float> frondLens = [148f, 162f, 138f, 144f, 158f, 132f];
        for (var i = 0; i < frondAngles.Length; i++)
        {
            var ang = frondAngles[i] + (sway * 0.65f);
            var col = i % 2 == 0 ? Theme.Hex(0x2F9654) : Theme.Hex(0x45B869);
            VectorArt.Petal(tip, frondLens[i], 38f, ang, col, 10);
        }
    }

    private static void DrawShell(Vector2 pos, float r, Color col)
    {
        VectorArt.Pie(pos, r, 195f, 345f, col, 10);
        VectorArt.Pie(pos, r * 0.55f, 195f, 345f, col.Lighten(0.25f), 8);
    }

    // -------------------------------------------------------------------------
    // 2. FLORESTA AMAZÔNICA — Misty canopy, sunbeams, river & blue morphos
    // -------------------------------------------------------------------------
    private static void DrawFloresta(float time)
    {
        // Calm airy sunlit misty-jade sky keeping center super legible
        Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, 520, Theme.Hex(0xB4E8D2), Theme.Hex(0xF5F7E8));
        Raylib.DrawRectangle(0, 515, VirtualScreen.Width, VirtualScreen.Height - 515, Theme.Hex(0xF5F7E8));

        // Soft drifting diagonal golden sunbeams from canopy
        for (var i = 0; i < 4; i++)
        {
            var pulse = 0.06f + (0.04f * MathF.Sin((time * 0.9f) + (i * 1.4f)));
            var xTop = 140f + (i * 270f);
            VectorArt.Quad(
                new Vector2(xTop, 0f),
                new Vector2(xTop + 95f, 0f),
                new Vector2(xTop + 260f, 520f),
                new Vector2(xTop + 135f, 520f),
                Theme.Hex(0xFFF6C2).WithAlpha(pulse));
        }

        // Layered distant misty Amazon forest hills
        VectorArt.WaveBand(0f, W, 466f, 620f, 24f, 0.0055f, 0.3f, Theme.Hex(0x9FD9BA), 40, 10f, 0.013f, 1.1f);
        VectorArt.WaveBand(0f, W, 516f, 640f, 18f, 0.0068f, 2.2f, Theme.Hex(0x6FC295), 40, 8f, 0.015f, -0.6f);

        // Tranquil Amazon river band in lower midground
        VectorArt.WaveBand(0f, W, 558f, 650f, 8f, 0.009f, time * 0.7f, Theme.Hex(0x52B8B8), 40);
        for (var i = 0; i < 7; i++)
        {
            var rx = 180f + (i * 155f) + (MathF.Sin((time * 0.6f) + i) * 16f);
            var ry = 576f + ((i % 2) * 16f);
            VectorArt.Capsule(new Vector2(rx - 22f, ry), new Vector2(rx + 22f, ry), 2f, Color.White.WithAlpha(0.32f));
        }

        // Lush foreground foliage hills at very bottom
        VectorArt.WaveBand(0f, W, 626f, H, 18f, 0.008f, 0.8f, Theme.Hex(0x3CA165), 36);
        VectorArt.WaveBand(0f, W, 666f, H, 14f, 0.011f, 3.1f, Theme.Hex(0x2B7E4D), 36);

        // Framing swaying tropical leaves & hanging vines along far left & right edges
        var leafSway = MathF.Sin(time * 1.3f) * 5f;
        DrawCornerFoliage(new Vector2(-12f, 260f), 1f, leafSway);
        DrawCornerFoliage(new Vector2(-12f, 540f), 1f, -leafSway * 0.8f);
        DrawCornerFoliage(new Vector2(W + 12f, 240f), -1f, -leafSway);
        DrawCornerFoliage(new Vector2(W + 12f, 540f), -1f, leafSway * 0.8f);

        // Hanging top-corner vines
        VectorArt.BezierCurve(new Vector2(96f, 0f), new Vector2(88f + leafSway, 75f), new Vector2(106f + leafSway, 145f), 4.5f, Theme.Forest, 10);
        VectorArt.Petal(new Vector2(94f + (leafSway * 0.5f), 78f), 28f, 14f, 25f, Theme.Green);
        VectorArt.Petal(new Vector2(104f + leafSway, 134f), 26f, 13f, 150f, Theme.Green.Lighten(0.1f));

        VectorArt.BezierCurve(new Vector2(1180f, 0f), new Vector2(1192f - leafSway, 72f), new Vector2(1172f - leafSway, 138f), 4.5f, Theme.Forest, 10);
        VectorArt.Petal(new Vector2(1184f - (leafSway * 0.5f), 74f), 28f, 14f, 155f, Theme.Green);
        VectorArt.Petal(new Vector2(1174f - leafSway, 128f), 26f, 13f, 28f, Theme.Green.Lighten(0.1f));

        // Tiny fluttering Brazilian blue morpho butterflies near outer edges
        DrawMorphoButterfly(
            new Vector2(126f + (MathF.Sin(time * 0.9f) * 28f), 392f + (MathF.Cos(time * 1.4f) * 22f)),
            13f,
            time);
        DrawMorphoButterfly(
            new Vector2(1152f + (MathF.Cos(time * 0.8f) * 26f), 356f + (MathF.Sin(time * 1.3f) * 24f)),
            12f,
            time + 1.8f);
    }

    private static void DrawCornerFoliage(Vector2 anchor, float dir, float sway)
    {
        var baseAng = dir > 0f ? -24f : 204f;
        VectorArt.Petal(anchor, 155f, 52f, baseAng + sway, Theme.Hex(0x287A4B), 10);
        VectorArt.Petal(anchor + new Vector2(0f, 24f), 140f, 46f, baseAng + (26f * dir) + (sway * 0.8f), Theme.Hex(0x3AA162), 10);
        VectorArt.Petal(anchor + new Vector2(0f, -20f), 125f, 40f, baseAng - (22f * dir) + (sway * 1.1f), Theme.Hex(0x4FC278), 10);
    }

    private static void DrawMorphoButterfly(Vector2 pos, float size, float time)
    {
        var flap = 0.35f + (0.65f * MathF.Abs(MathF.Cos(time * 8.5f)));
        var blue = Theme.Hex(0x2E90FA);
        var light = Theme.Hex(0x88CCFF);
        VectorArt.RotatedEllipse(pos + new Vector2(-size * 0.65f * flap, -size * 0.25f), size * 0.82f * flap, size * 0.56f, -22f, blue, 12);
        VectorArt.RotatedEllipse(pos + new Vector2(size * 0.65f * flap, -size * 0.25f), size * 0.82f * flap, size * 0.56f, 22f, blue, 12);
        VectorArt.RotatedEllipse(pos + new Vector2(-size * 0.52f * flap, size * 0.32f), size * 0.58f * flap, size * 0.42f, 22f, light, 12);
        VectorArt.RotatedEllipse(pos + new Vector2(size * 0.52f * flap, size * 0.32f), size * 0.58f * flap, size * 0.42f, -22f, light, 12);
        VectorArt.Capsule(pos + new Vector2(0f, -size * 0.45f), pos + new Vector2(0f, size * 0.45f), 2.1f, Theme.Hex(0x232B3A));
    }

    // -------------------------------------------------------------------------
    // 3. ARRAIAL JUNINO — Twilight sunset, bandeirinhas & cozy corner fogueiras
    // -------------------------------------------------------------------------
    private static void DrawArraial(float time)
    {
        // Warm inviting festa junina sunset gradient (airy warm cream in center)
        Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, 510, Theme.Hex(0xF5B5A2), Theme.Hex(0xFBF2DC));
        Raylib.DrawRectangle(0, 505, VirtualScreen.Width, VirtualScreen.Height - 505, Theme.Hex(0xFBF2DC));

        // Soft glowing dusk stars high in upper sky
        for (var i = 0; i < 10; i++)
        {
            var sx = 90f + (i * 124f);
            var sy = 36f + ((i * 29) % 72);
            var alpha = 0.28f + (0.24f * MathF.Sin((time * 2.2f) + (i * 1.7f)));
            Shapes.DrawSparkle(new Vector2(sx, sy), 5.5f, Theme.Hex(0xFFF7D1).WithAlpha(alpha), 0f);
        }

        // Distant rolling countryside hills in warm twilight lavender-terracotta
        VectorArt.WaveBand(0f, W, 504f, 640f, 24f, 0.0052f, 0.6f, Theme.Hex(0xD9A19E), 38);
        VectorArt.WaveBand(0f, W, 554f, 670f, 18f, 0.0065f, 2.5f, Theme.Hex(0xBD857E), 38);

        // Tiny countryside igrejinha silhouette tucked on far-left hill
        DrawTinyChapel(new Vector2(142f, 498f), Theme.Hex(0xA66E6A));

        // Warm earthen arraial festival ground
        VectorArt.WaveBand(0f, W, 608f, H, 12f, 0.0045f, 1.1f, Theme.Hex(0xE0B482), 36);
        VectorArt.WaveBand(0f, W, 658f, H, 10f, 0.006f, 3.0f, Theme.Hex(0xC99563), 36);

        // Iconic Festa Junina bandeirinhas garlands gently swaying across top corners!
        DrawBandeirinhaGarland(new Vector2(-10f, 12f), new Vector2(260f, 118f), new Vector2(560f, 16f), 11, time, 0);
        DrawBandeirinhaGarland(new Vector2(720f, 16f), new Vector2(1020f, 118f), new Vector2(1290f, 12f), 11, time + 0.9f, 2);

        // Cozy glowing corner campfires & softly rising golden embers
        DrawCornerCampfire(new Vector2(96f, 666f), 1.0f, time);
        DrawCornerCampfire(new Vector2(1184f, 666f), 0.95f, time + 1.6f);
    }

    private static void DrawTinyChapel(Vector2 basePos, Color col)
    {
        VectorArt.RoundedBox(basePos + new Vector2(0f, -14f), 34f, 28f, 0.08f, col);
        VectorArt.Tri(basePos + new Vector2(-22f, -26f), basePos + new Vector2(0f, -46f), basePos + new Vector2(22f, -26f), col);
        VectorArt.Capsule(basePos + new Vector2(0f, -46f), basePos + new Vector2(0f, -60f), 2f, col);
        VectorArt.Capsule(basePos + new Vector2(-6f, -54f), basePos + new Vector2(6f, -54f), 2f, col);
        VectorArt.RoundedBox(basePos + new Vector2(0f, -10f), 8f, 12f, 0.4f, Theme.Yellow.WithAlpha(0.75f));
    }

    private static void DrawBandeirinhaGarland(Vector2 p0, Vector2 p1, Vector2 p2, int count, float time, int colorOffset)
    {
        var droop = MathF.Sin(time * 1.8f) * 6f;
        var ctrl = p1 + new Vector2(0f, droop);
        VectorArt.BezierCurve(p0, ctrl, p2, 2.5f, Theme.Hex(0x6E4C3C).WithAlpha(0.75f), 20);

        for (var i = 1; i < count; i++)
        {
            var u = i / (float)count;
            var inv = 1f - u;
            var pos = (inv * inv * p0) + (2f * inv * u * ctrl) + (u * u * p2);
            var flutter = MathF.Sin((time * 3.4f) + (i * 0.7f)) * 4.5f;
            var col = BandeirinhaColors[(i + colorOffset) % BandeirinhaColors.Length];

            // Classic swallowtail festa junina pennant flag
            var topL = pos + new Vector2(-15f, 0f);
            var topR = pos + new Vector2(15f, 0f);
            var botL = pos + new Vector2(-13f + flutter, 34f);
            var botR = pos + new Vector2(13f + flutter, 34f);
            var notch = pos + new Vector2(flutter * 0.8f, 22f);

            VectorArt.Tri(topL, topR, notch, col);
            VectorArt.Tri(topL, notch, botL, col);
            VectorArt.Tri(topR, botR, notch, col);
        }
    }

    private static void DrawCornerCampfire(Vector2 pos, float s, float time)
    {
        var flick = MathF.Sin(time * 7.5f) * 5f;
        // Soft warm corner firelight glow
        Raylib.DrawCircleV(pos + new Vector2(0f, -18f * s), 92f * s, Theme.Orange.WithAlpha(0.12f));
        Raylib.DrawCircleV(pos + new Vector2(0f, -14f * s), 52f * s, Theme.Yellow.WithAlpha(0.16f));

        // Logs
        VectorArt.Capsule(pos + new Vector2(-34f * s, 8f * s), pos + new Vector2(34f * s, -4f * s), 7f * s, Theme.Hex(0x6E4323));
        VectorArt.Capsule(pos + new Vector2(-34f * s, -4f * s), pos + new Vector2(34f * s, 8f * s), 7f * s, Theme.Hex(0x87542D));

        // Gentle dancing flames
        var fireBase = pos + new Vector2(0f, 2f * s);
        VectorArt.Petal(fireBase + new Vector2(-10f * s, 0f), 46f * s, 24f * s, -102f + flick, Theme.Red.WithAlpha(0.9f), 8);
        VectorArt.Petal(fireBase + new Vector2(10f * s, 0f), 46f * s, 24f * s, -78f - flick, Theme.Red.WithAlpha(0.9f), 8);
        VectorArt.Petal(fireBase, 64f * s, 36f * s, -90f + (flick * 0.5f), Theme.Orange, 8);
        VectorArt.Petal(fireBase, 42f * s, 22f * s, -90f - (flick * 0.5f), Theme.Yellow, 8);

        // Lazily drifting golden embers floating upward
        for (var i = 0; i < 4; i++)
        {
            var cycle = ((time * 0.35f) + (i * 0.25f)) % 1f;
            var ex = pos.X + (MathF.Sin((time * 2.2f) + (i * 2.1f)) * 28f * s);
            var ey = pos.Y - (42f * s) - (cycle * 145f * s);
            var alpha = (1f - cycle) * 0.85f;
            Raylib.DrawCircleV(new Vector2(ex, ey), (3.5f - (cycle * 1.8f)) * s, Theme.Yellow.WithAlpha(alpha));
        }
    }

    // -------------------------------------------------------------------------
    // 4. RIO DOS BOTOS — Dreamy coral-peach Amazon sunset & leaping pink boto
    // -------------------------------------------------------------------------
    private static void DrawRio(float time)
    {
        // Dreamy coral-peach Amazon sunset sky (light warm horizon behind center UI)
        Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, 435, Theme.Hex(0xF29F9B), Theme.Hex(0xFEF1D6));

        // Low glowing sunset sun over the Amazon horizon
        var sunPos = new Vector2(286f, 424f);
        Raylib.DrawCircleV(sunPos, 150f, Theme.Hex(0xFFD699).WithAlpha(0.22f));
        Raylib.DrawCircleV(sunPos, 95f, Theme.Hex(0xFFE6A8).WithAlpha(0.35f));
        Raylib.DrawCircleV(sunPos, 54f, Theme.Hex(0xFFF2C2));

        // Drifting warm coral sunset clouds
        DrawDriftingCloud(time, 240f, 108f, 9f, 0.90f, Theme.Hex(0xFFE0CE).WithAlpha(0.72f));
        DrawDriftingCloud(time, 880f, 84f, 12f, 0.82f, Theme.Hex(0xFFE5D4).WithAlpha(0.68f));

        // Silhouetted Amazon riverside tree banks on far left & far right horizon
        DrawRiverbankTrees(0f, 260f, 428f, Theme.Hex(0x8A6373));
        DrawRiverbankTrees(1010f, W, 428f, Theme.Hex(0x8A6373));

        // Wide shimmering Amazon river transitioning from peach sunset reflection to soft river teal
        Raylib.DrawRectangleGradientV(0, 426, VirtualScreen.Width, VirtualScreen.Height - 426, Theme.Hex(0xF6C4AA), Theme.Hex(0x76B2C4));

        // Shimmering sun reflection path on the water
        for (var i = 0; i < 8; i++)
        {
            var ry = 442f + (i * 22f);
            var rw = (58f - (i * 4.5f)) + (MathF.Sin((time * 2.2f) + i) * 10f);
            var rx = sunPos.X + (MathF.Sin((time * 1.3f) + (i * 0.9f)) * 12f);
            VectorArt.Capsule(new Vector2(rx - rw, ry), new Vector2(rx + rw, ry), 2.8f, Theme.Hex(0xFFF3C4).WithAlpha(0.42f - (i * 0.035f)));
        }

        // Calm horizontal river ripples across water
        for (var i = 0; i < 10; i++)
        {
            var rx = ((i * 142f) + (time * 14f)) % (W + 100f) - 50f;
            var ry = 468f + ((i * 41) % 190);
            VectorArt.Capsule(new Vector2(rx - 26f, ry), new Vector2(rx + 26f, ry), 1.8f, Color.White.WithAlpha(0.24f));
        }

        // Occasional cute pink river dolphin (boto) leaping gracefully in distant outer midground!
        DrawLeapingBoto(time);

        // Peaceful Amazon Vitória-régia lily pads framing bottom-left & bottom-right corners
        DrawVitoriaRegia(new Vector2(92f, 668f), 64f, hasFlower: true);
        DrawVitoriaRegia(new Vector2(182f, 696f), 42f, hasFlower: false);
        DrawVitoriaRegia(new Vector2(1186f, 668f), 66f, hasFlower: true);
        DrawVitoriaRegia(new Vector2(1096f, 694f), 40f, hasFlower: false);
    }

    private static void DrawRiverbankTrees(float x0, float x1, float waterY, Color col)
    {
        VectorArt.WaveBand(x0, x1, waterY - 12f, waterY + 6f, 10f, 0.025f, x0 * 0.01f, col, 16);
        for (var x = x0 + 28f; x < x1 - 20f; x += 48f)
        {
            var r = 24f + (((int)x * 13) % 16);
            Raylib.DrawCircleV(new Vector2(x, waterY - 18f - (r * 0.35f)), r, col);
        }
    }

    private static void DrawLeapingBoto(float time)
    {
        const float period = 7.5f;
        var cycle = time % period;
        if (cycle > 2.4f) return;

        var u = cycle / 2.4f; // 0..1 smooth leap arc
        var rightSide = ((int)(time / period) % 2) == 0;
        var baseX = rightSide ? 1020f : 230f;
        var dir = rightSide ? -1f : 1f;
        var waterY = 532f;

        // Expanding water ripple rings at entry/exit
        var rippleR = 16f + (u * 52f);
        var rippleAlpha = (1f - u) * 0.5f;
        VectorArt.RotatedEllipseOutline(new Vector2(baseX - (48f * dir), waterY), rippleR, rippleR * 0.28f, 0f, 2f, Color.White.WithAlpha(rippleAlpha), 18);

        var arcX = baseX + ((u - 0.5f) * 116f * dir);
        var arcY = waterY - (MathF.Sin(u * MathF.PI) * 58f);
        var tilt = (0.5f - u) * 58f * dir;
        var fade = u < 0.12f ? u / 0.12f : u > 0.88f ? (1f - u) / 0.12f : 1f;
        var botoCol = Theme.Hex(0xF57CA8).WithAlpha(0.88f * fade);

        // Graceful pink dolphin silhouette arcing above ripples
        var pos = new Vector2(arcX, arcY);
        VectorArt.RotatedEllipse(pos, 32f, 13f, tilt, botoCol, 16);
        var snoutDir = VectorArt.Rot(new Vector2(dir, 0f), tilt);
        VectorArt.Capsule(pos + (snoutDir * 24f), pos + (snoutDir * 42f), 4.5f, botoCol);
        var tailBase = pos - (snoutDir * 26f);
        VectorArt.Petal(tailBase, 18f, 9f, (dir > 0f ? 150f : 30f) + tilt, botoCol, 6);
        VectorArt.Petal(tailBase, 18f, 9f, (dir > 0f ? -150f : -30f) + tilt, botoCol, 6);
    }

    private static void DrawVitoriaRegia(Vector2 center, float r, bool hasFlower)
    {
        var padDark = Theme.Hex(0x287A54);
        var pad = Theme.Hex(0x41A672);
        Raylib.DrawEllipseV(center + new Vector2(0f, 5f), r, r * 0.42f, padDark);
        Raylib.DrawEllipseV(center, r * 0.94f, r * 0.37f, pad);
        if (hasFlower)
        {
            var fl = center + new Vector2(0f, -6f);
            VectorArt.Petal(fl, 22f, 11f, -140f, Theme.Pink.Lighten(0.35f), 6);
            VectorArt.Petal(fl, 22f, 11f, -40f, Theme.Pink.Lighten(0.35f), 6);
            VectorArt.Petal(fl, 24f, 12f, -90f, Color.White, 6);
            Raylib.DrawCircleV(fl, 5f, Theme.Yellow);
        }
    }

    // -------------------------------------------------------------------------
    // 5. SÍTIO DO FOLCLORE — Calm indigo dusk, crescent moon, araucárias & vagalumes
    // -------------------------------------------------------------------------
    private static void DrawFolclore(float time)
    {
        // Soothing storybook indigo-violet twilight sky (never harsh pure black!)
        Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, VirtualScreen.Height, Theme.Hex(0x2B3159), Theme.Hex(0x4B5482));

        // Big friendly glowing cream-gold crescent moon in upper-right sky
        var moonPos = new Vector2(1118f, 118f);
        Raylib.DrawCircleV(moonPos, 98f, Theme.Hex(0xFFF3B8).WithAlpha(0.10f));
        Raylib.DrawCircleV(moonPos, 66f, Theme.Hex(0xFFF3B8).WithAlpha(0.16f));
        VectorArt.Crescent(moonPos, 46f, 0.46f, 148f, 116f, Theme.Hex(0xFFF3B8), 22);

        // Softly twinkling stars across the upper twilight sky
        for (var i = 0; i < 26; i++)
        {
            var sx = 44f + (((i * 197) + 31) % 1192);
            var sy = 26f + (((i * 83) + 19) % 340);
            // Keep stars subtler in central reading zone
            var inCenter = sx is > 240f and < 1040f && sy > 110f;
            var baseAlpha = inCenter ? 0.22f : 0.60f;
            var twinkle = 0.55f + (0.45f * MathF.Sin((time * (1.8f + ((i % 4) * 0.4f))) + (i * 1.9f)));
            var starR = (i % 5 == 0) ? 5.2f : 2.4f;
            if (i % 5 == 0)
                Shapes.DrawSparkle(new Vector2(sx, sy), starR, Theme.Hex(0xFFF7D4).WithAlpha(baseAlpha * twinkle), 0f);
            else
                Raylib.DrawCircleV(new Vector2(sx, sy), starR, Color.White.WithAlpha(baseAlpha * twinkle));
        }

        // Layered calm midnight-indigo & pine-slate forest hills
        VectorArt.WaveBand(0f, W, 530f, H, 26f, 0.0052f, 0.5f, Theme.Hex(0x363D6B), 40);
        VectorArt.WaveBand(0f, W, 594f, H, 18f, 0.0068f, 2.2f, Theme.Hex(0x282E52), 40);

        // Iconic Brazilian Araucária (Paraná pine) silhouettes framing left & right margins!
        var treeCol = Theme.Hex(0x1E2340);
        DrawAraucaria(new Vector2(72f, 650f), 255f, treeCol);
        DrawAraucaria(new Vector2(154f, 668f), 175f, Theme.Hex(0x252B4D));
        DrawAraucaria(new Vector2(1206f, 654f), 245f, treeCol);
        DrawAraucaria(new Vector2(1122f, 672f), 168f, Theme.Hex(0x252B4D));

        // Dark tranquil foreground silhouette at bottom edge
        VectorArt.WaveBand(0f, W, 658f, H, 12f, 0.009f, 1.4f, Theme.Hex(0x1D223D), 36);

        // Magical glowing fireflies (vagalumes) drifting softly near sides & lower foliage!
        for (var i = 0; i < 14; i++)
        {
            // Concentrate fireflies gracefully along left/right edges & bottom rim
            float fx;
            float fy;
            if (i < 5)
            {
                fx = 60f + (i * 34f) + (MathF.Sin((time * 0.7f) + (i * 1.5f)) * 28f);
                fy = 260f + (i * 82f) + (MathF.Cos((time * 0.9f) + (i * 1.2f)) * 24f);
            }
            else if (i < 10)
            {
                var k = i - 5;
                fx = 1070f + (k * 34f) + (MathF.Cos((time * 0.75f) + (k * 1.4f)) * 28f);
                fy = 250f + (k * 82f) + (MathF.Sin((time * 0.85f) + (k * 1.6f)) * 24f);
            }
            else
            {
                var k = i - 10;
                fx = 260f + (k * 245f) + (MathF.Sin((time * 0.65f) + (k * 2.1f)) * 38f);
                fy = 615f + ((k % 2) * 38f) + (MathF.Cos((time * 1.1f) + k) * 16f);
            }

            var pulse = 0.25f + (0.75f * (0.5f + (0.5f * MathF.Sin((time * (2.2f + ((i % 3) * 0.6f))) + (i * 1.7f)))));
            var fPos = new Vector2(fx, fy);
            Raylib.DrawCircleV(fPos, 15f * (0.7f + (0.3f * pulse)), Theme.Hex(0xE8FF7A).WithAlpha(0.18f * pulse));
            Raylib.DrawCircleV(fPos, 6.5f, Theme.Hex(0xFFF176).WithAlpha(0.45f * pulse));
            Raylib.DrawCircleV(fPos, 3.0f, Color.White.WithAlpha(0.92f * pulse));
        }
    }

    private static void DrawAraucaria(Vector2 basePos, float height, Color col)
    {
        var top = basePos + new Vector2(0f, -height);
        // Tall slender araucária trunk
        VectorArt.Capsule(basePos, top, 7.5f, col);

        // Signature candelabra upturned branches & flat umbrella pine canopy!
        var midY = top.Y + (height * 0.24f);
        VectorArt.BezierCurve(new Vector2(basePos.X, midY + 22f), new Vector2(basePos.X - 42f, midY + 18f), new Vector2(basePos.X - 66f, midY - 12f), 5.5f, col, 8);
        VectorArt.BezierCurve(new Vector2(basePos.X, midY + 22f), new Vector2(basePos.X + 42f, midY + 18f), new Vector2(basePos.X + 66f, midY - 12f), 5.5f, col, 8);
        VectorArt.BezierCurve(new Vector2(basePos.X, top.Y + 34f), new Vector2(basePos.X - 30f, top.Y + 24f), new Vector2(basePos.X - 48f, top.Y + 4f), 5f, col, 8);
        VectorArt.BezierCurve(new Vector2(basePos.X, top.Y + 34f), new Vector2(basePos.X + 30f, top.Y + 24f), new Vector2(basePos.X + 48f, top.Y + 4f), 5f, col, 8);

        // Flat pine-needle tufts at branch ends & top crown
        Raylib.DrawEllipseV(new Vector2(basePos.X, top.Y), 54f, 16f, col);
        Raylib.DrawEllipseV(new Vector2(basePos.X - 66f, midY - 16f), 32f, 11f, col);
        Raylib.DrawEllipseV(new Vector2(basePos.X + 66f, midY - 16f), 32f, 11f, col);
        Raylib.DrawEllipseV(new Vector2(basePos.X - 48f, top.Y + 2f), 28f, 10f, col);
        Raylib.DrawEllipseV(new Vector2(basePos.X + 48f, top.Y + 2f), 28f, 10f, col);
    }

    private static void DrawDriftingCloud(float time, float startX, float y, float speed, float scale, Color color)
    {
        var x = ((startX + (time * speed)) % (W + 220f)) - 110f;
        Shapes.DrawCloud(new Vector2(x, y), scale, color);
    }
}
