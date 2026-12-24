using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Art;

/// <summary>
/// Rich 6-layer animated Brazilian Storybook Diorama backdrops for all 5 worlds (ADR-0011 / Stage 3.5).
/// <para>
/// Architecture for 60 FPS on 8 GB RAM / basic integrated GPUs (official <see cref="GraphicsQualityTier.Medium"/> baseline):
/// <list type="bullet">
///   <item><b>Layers 1–2 (Static Artistic Diorama Base):</b> multi-stop atmospheric skies, layered receding mountains/canopies,
///         detailed cultural landmarks (striped Bahia lighthouse, Samaúma buttress trunks, colonial northeastern houses &amp; chapel,
///         Amazon riverside stilt houses, folkloric farmhouse &amp; cratered moon) and shaded ground/shores are baked <b>once per biome</b>
///         into <see cref="RetainedBackdropCache"/> (strict Single-Biome Residency — 1 draw call / ~0.1 ms per frame!).</item>
///   <item><b>Layers 3–6 (Live Animated Overlays):</b> volumetric shaded clouds, crepuscular god rays &amp; mist, animated water
///         with shimmering reflections &amp; shoreline lace foam, articulated swaying foliage with <b>cast ground shadows</b>, and
///         micro-atmospheric motes — all scaled cleanly by <see cref="GraphicsQualityRuntime.Features"/> (<c>Low / Medium / High / Ultra</c>).</item>
///   <item><b>Dyslexia-Safe Center Guarantee:</b> the central reading corridor always stays luminous, calm, and low-clutter so
///         Lexend typography and tactile cards retain effortless contrast.</item>
/// </list>
/// </para>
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
        var feat = GraphicsQualityRuntime.Features;
        var cache = RetainedBackdropCache.Active;
        var layerKey = (feat.BackdropLayers * 10) + (feat.CastShadows ? 1 : 0);

        // 1. Draw static detailed diorama base (1 draw call via RetainedBackdropCache, or immediate fallback)
        if (cache is null || !cache.TryDrawCachedOrBake(theme, feat.BackdropCacheWidth, feat.BackdropCacheHeight, layerKey, BakeStaticDiorama))
        {
            BakeStaticDiorama(theme);
        }

        // 2. Draw live animated layers scaled cleanly by active tier & Dynamic Quality Governor
        switch (theme)
        {
            case WorldTheme.Praia:
                DrawPraiaAnimated(time, feat);
                break;
            case WorldTheme.Floresta:
                DrawFlorestaAnimated(time, feat);
                break;
            case WorldTheme.Arraial:
                DrawArraialAnimated(time, feat);
                break;
            case WorldTheme.Rio:
                DrawRioAnimated(time, feat);
                break;
            case WorldTheme.Folclore:
                DrawFolcloreAnimated(time, feat);
                break;
            default:
                DrawPraiaAnimated(time, feat);
                break;
        }

        // 3. Tactile BCF1 watercolor paper surface wash (Single-Biome Residency)
        ApplyStorybookBiomeWash(theme, feat);
    }

    private static void ApplyStorybookBiomeWash(WorldTheme theme, GraphicsFeatureSet feat)
    {
        var atlas = SingleBiomeAtlasManager.Active;
        var shaders = ShaderLibrary.Active;
        if (atlas is null || shaders is null || !shaders.IsStorybookSurfaceReady)
            return;

        var tex = atlas.EnsureBiomeLoaded(theme, ecoMode: feat.MaterialAtlasSize <= 512);
        if (tex.Id == 0) return;

        var (tint, strength, vignette) = theme switch
        {
            WorldTheme.Praia => (Theme.Hex(0xFFF6DF), 0.10f, 0.24f),
            WorldTheme.Floresta => (Theme.Hex(0xEFF9EC), 0.11f, 0.30f),
            WorldTheme.Arraial => (Theme.Hex(0xFFF0D9), 0.11f, 0.28f),
            WorldTheme.Rio => (Theme.Hex(0xFAF0F8), 0.10f, 0.26f),
            WorldTheme.Folclore => (Theme.Hex(0x1B2344), 0.13f, 0.38f),
            _ => (Theme.Hex(0xFFF6DF), 0.10f, 0.24f),
        };

        shaders.TryDrawStorybookWash(VirtualScreen.Bounds, tex, tint, strength, vignette);
    }

    private static void BakeStaticDiorama(WorldTheme theme)
    {
        var feat = GraphicsQualityRuntime.Features;
        switch (theme)
        {
            case WorldTheme.Praia:
                BakePraiaStatic(feat);
                break;
            case WorldTheme.Floresta:
                BakeFlorestaStatic(feat);
                break;
            case WorldTheme.Arraial:
                BakeArraialStatic(feat);
                break;
            case WorldTheme.Rio:
                BakeRioStatic(feat);
                break;
            case WorldTheme.Folclore:
                BakeFolcloreStatic(feat);
                break;
            default:
                BakePraiaStatic(feat);
                break;
        }
    }

    // =========================================================================
    // 1. PRAIA DAS VOGAIS — Baía da Bahia, morros distantes, Farol, espuma e coqueiros com sombra
    // =========================================================================
    private static void BakePraiaStatic(GraphicsFeatureSet feat)
    {
        // Multi-stop sunlit tropical sky keeping center warm and luminous
        Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, 250, Theme.Hex(0x52B7F7), Theme.Hex(0xAEE4FF));
        Raylib.DrawRectangleGradientV(0, 248, VirtualScreen.Width, 224, Theme.Hex(0xAEE4FF), Theme.Hex(0xFDF4DC));
        Raylib.DrawRectangle(0, 470, VirtualScreen.Width, VirtualScreen.Height - 470, Theme.Hex(0xF6DFA9));

        // Soft sunlit horizon bloom
        Raylib.DrawEllipseV(new Vector2(1090f, 452f), 340f, 92f, Theme.Hex(0xFFF7D6).WithAlpha(0.55f));

        // Layer 2A: Far atmospheric coastal islands / morros (aerial perspective)
        if (feat.BackdropLayers >= 4)
        {
            VectorArt.WaveBand(0f, 430f, 424f, 476f, 26f, 0.0085f, -0.3f, Theme.Hex(0x8FD1C7).WithAlpha(0.75f), 24);
            VectorArt.WaveBand(820f, W, 428f, 476f, 24f, 0.0095f, 1.4f, Theme.Hex(0x8FD1C7).WithAlpha(0.75f), 24);
            // Mid-far lush tropical headlands with sunlit hilltops
            VectorArt.WaveBand(0f, 320f, 444f, 480f, 18f, 0.012f, 0.5f, Theme.Hex(0x5EB391).WithAlpha(0.88f), 20);
            VectorArt.WaveBand(940f, W, 438f, 480f, 22f, 0.011f, 2.2f, Theme.Hex(0x5EB391).WithAlpha(0.92f), 22);
            // Rocky promontory for the lighthouse on the right coast
            VectorArt.RotatedEllipse(new Vector2(1118f, 456f), 78f, 24f, -4f, Theme.Hex(0x7D756C));
            VectorArt.RotatedEllipse(new Vector2(1112f, 451f), 64f, 16f, -4f, Theme.Hex(0x9E958A));
        }

        // Layer 2B: Iconic striped Bahia Lighthouse (Farol) on the coastal headland
        if (feat.BackdropLayers >= 5)
        {
            DrawCoastalLighthouse(new Vector2(1112f, 444f), feat.CastShadows);
        }

        // Calm deep base ocean band (animated waves & reflections layer over this)
        Raylib.DrawRectangleGradientV(0, 466, VirtualScreen.Width, 126, Theme.Hex(0x28A7B8), Theme.Hex(0x54D5CE));

        // Sculpted golden Bahia beach sand dunes with sunlit crests & gentle shading
        VectorArt.WaveBand(0f, W, 566f, H, 11f, 0.0052f, 0.4f, Theme.Hex(0xF8E3B2), 44);
        VectorArt.WaveBand(0f, W, 594f, H, 10f, 0.0060f, 1.7f, Theme.Hex(0xF2D598), 42);
        VectorArt.WaveBand(0f, W, 646f, H, 12f, 0.0042f, 2.5f, Theme.Hex(0xE6C37B), 40);

        // Warm sunlit dune rim highlight
        for (var x = 0; x < VirtualScreen.Width; x += 48)
        {
            var y = 594f + (MathF.Sin((x * 0.006f) + 1.7f) * 10f);
            Raylib.DrawEllipseV(new Vector2(x + 20f, y + 6f), 28f, 3.5f, Theme.Hex(0xFFF6DC).WithAlpha(0.45f));
        }

        // Cast ground shadows from the framing palm trees onto the golden sand
        if (feat.CastShadows)
        {
            VectorArt.RotatedEllipse(new Vector2(138f, 678f), 118f, 18f, 6f, Theme.Hex(0x9E7A42).WithAlpha(0.24f));
            VectorArt.RotatedEllipse(new Vector2(1148f, 680f), 116f, 18f, -6f, Theme.Hex(0x9E7A42).WithAlpha(0.24f));
        }

        // Seaside restinga grass tufts & detailed shells/starfish tucked on far corners
        DrawSandGrassTuft(new Vector2(68f, 646f), 1.0f);
        DrawSandGrassTuft(new Vector2(1214f, 650f), 0.95f);
        DrawDetailedShell(new Vector2(176f, 676f), 15f, Theme.Hex(0xF7B0B7), feat.CastShadows);
        DrawDetailedShell(new Vector2(1062f, 672f), 14f, Theme.Hex(0xFFF0D4), feat.CastShadows);
        DrawDetailedStarfish(new Vector2(1146f, 686f), 16f, feat.CastShadows);
    }

    private static void DrawCoastalLighthouse(Vector2 basePt, bool castShadows)
    {
        if (castShadows)
            VectorArt.RotatedEllipse(basePt + new Vector2(16f, 3f), 32f, 7f, 0f, Theme.Hex(0x3B4A4A).WithAlpha(0.32f));

        // Tapered red-and-white striped tower
        VectorArt.Quad(
            basePt + new Vector2(-11f, -62f),
            basePt + new Vector2(11f, -62f),
            basePt + new Vector2(17f, 0f),
            basePt + new Vector2(-17f, 0f),
            Theme.Hex(0xFFF8EE));

        // Red horizontal bands
        VectorArt.Quad(basePt + new Vector2(-15.5f, -15f), basePt + new Vector2(15.5f, -15f), basePt + new Vector2(16.6f, -3f), basePt + new Vector2(-16.6f, -3f), Theme.Hex(0xD94E41));
        VectorArt.Quad(basePt + new Vector2(-13.4f, -39f), basePt + new Vector2(13.4f, -39f), basePt + new Vector2(14.5f, -27f), basePt + new Vector2(-14.5f, -27f), Theme.Hex(0xD94E41));

        // Subtle shadow side on left edge of tower for cylindrical 3D depth
        VectorArt.Quad(
            basePt + new Vector2(-11f, -62f),
            basePt + new Vector2(-4f, -62f),
            basePt + new Vector2(-6f, 0f),
            basePt + new Vector2(-17f, 0f),
            new Color(32, 46, 68, 42));

        // Gallery balcony, lantern glass room & crimson dome
        Raylib.DrawRectangleRounded(new Rectangle(basePt.X - 15f, basePt.Y - 67f, 30f, 6f), 0.4f, 4, Theme.Hex(0x364354));
        Raylib.DrawRectangleRounded(new Rectangle(basePt.X - 9f, basePt.Y - 82f, 18f, 15f), 0.2f, 4, Theme.Hex(0xFFF3B0));
        Raylib.DrawRectangleLinesEx(new Rectangle(basePt.X - 9f, basePt.Y - 82f, 18f, 15f), 1.5f, Theme.Hex(0x364354));
        VectorArt.Tri(basePt + new Vector2(-12f, -82f), basePt + new Vector2(12f, -82f), basePt + new Vector2(0f, -96f), Theme.Hex(0xC93E32));
        Raylib.DrawCircleV(basePt + new Vector2(0f, -97f), 2.5f, Theme.Yellow);
    }

    private static void DrawPraiaAnimated(float time, GraphicsFeatureSet feat)
    {
        // Glowing tropical sun with subtle corona & High/Ultra crepuscular sunbeams
        var sunPos = new Vector2(1118f, 102f);
        if (feat.AtmosphericEffects)
        {
            for (var r = 0; r < 5; r++)
            {
                var rayAngle = 112f + (r * 13f) + (MathF.Sin((time * 0.4f) + r) * 2.5f);
                var rad = rayAngle * VectorArt.Deg2Rad;
                var dir = new Vector2(MathF.Cos(rad), MathF.Sin(rad));
                var perp = new Vector2(-dir.Y, dir.X);
                var p1 = sunPos + (perp * 18f);
                var p2 = sunPos - (perp * 18f);
                var p3 = sunPos + (dir * 520f) - (perp * 62f);
                var p4 = sunPos + (dir * 520f) + (perp * 62f);
                var alpha = feat.MicroAtmosphere ? 0.085f : 0.055f;
                VectorArt.Quad(p1, p2, p3, p4, Theme.Hex(0xFFF5C0).WithAlpha(alpha));
            }
        }

        Raylib.DrawCircleV(sunPos, 118f, Theme.Yellow.WithAlpha(0.11f));
        Raylib.DrawCircleV(sunPos, 78f, Theme.Yellow.WithAlpha(0.22f));
        for (var i = 0; i < 10; i++)
        {
            var a = (time * 5.5f) + (i * 36f);
            VectorArt.Petal(sunPos, 72f, 13f, a, Theme.Yellow.WithAlpha(0.32f), 6);
        }

        Raylib.DrawCircleV(sunPos, 44f, Theme.Hex(0xFFE074));
        Raylib.DrawCircleV(sunPos, 35f, Theme.Hex(0xFFF6C4));

        // Sweeping lighthouse beam (Medium+ subtle warm cone)
        if (feat.BackdropLayers >= 5)
        {
            var lanternPos = new Vector2(1112f, 370f);
            var sweep = MathF.Sin(time * 0.75f);
            var beamDir = Vector2.Normalize(new Vector2(-0.92f, -0.18f + (sweep * 0.14f)));
            var perp = new Vector2(-beamDir.Y, beamDir.X);
            var beamAlpha = 0.08f + (0.06f * MathF.Abs(sweep));
            VectorArt.Tri(
                lanternPos,
                lanternPos + (beamDir * 240f) + (perp * 28f),
                lanternPos + (beamDir * 240f) - (perp * 28f),
                Theme.Hex(0xFFF5B8).WithAlpha(beamAlpha));
            Raylib.DrawCircleV(lanternPos, 10f + (MathF.Abs(sweep) * 4f), Theme.Hex(0xFFF6B0).WithAlpha(0.55f));
        }

        // Fluffy shaded volumetric clouds drifting in 2 parallax depths
        DrawShadedCloud(time, 180f, 84f, 13f, 0.96f, Theme.Hex(0xCFE8FA));
        DrawShadedCloud(time, 690f, 64f, 8f, 0.72f, Theme.Hex(0xD7ECFC));
        if (feat.BackdropLayers >= 5)
            DrawShadedCloud(time, 975f, 128f, 11f, 0.84f, Theme.Hex(0xCFE8FA));

        // Animated layered Bahia turquoise waves
        VectorArt.WaveBand(0f, W, 474f, 578f, 5f, 0.011f, time * 0.9f, Theme.Hex(0x3EC1C2).WithAlpha(0.85f), 42);
        VectorArt.WaveBand(0f, W, 506f, 586f, 7f, 0.015f, (-time * 1.15f) + 1.2f, Theme.Hex(0x28B2AE).WithAlpha(0.88f), 42);
        VectorArt.WaveBand(0f, W, 540f, 594f, 5f, 0.018f, (time * 1.35f) + 2.4f, Theme.Hex(0x7DE3DC).WithAlpha(0.82f), 42);

        // Shimmering sun reflection path on the water (High/Ultra) + sunlit sparkles (all tiers)
        if (feat.WaterReflections)
        {
            for (var row = 0; row < 8; row++)
            {
                var y = 476f + (row * 11f);
                var width = 76f - (row * 4.5f) + (MathF.Sin((time * 3.2f) + (row * 0.9f)) * 14f);
                var offsetX = MathF.Sin((time * 2.4f) + (row * 1.3f)) * 10f;
                var alpha = (0.36f - (row * 0.025f)) * (0.75f + (0.25f * MathF.Sin((time * 4.1f) + row)));
                VectorArt.Capsule(
                    new Vector2(1108f + offsetX - (width * 0.5f), y),
                    new Vector2(1108f + offsetX + (width * 0.5f), y),
                    2.6f,
                    Theme.Hex(0xFFF6C2).WithAlpha(alpha));
            }
        }

        // Rolling white lace shoreline foam kissing the golden sand
        var foamShift = MathF.Sin(time * 1.6f) * 5f;
        for (var i = 0; i < 16; i++)
        {
            var fx = (i * 84f) + 22f + (MathF.Sin((time * 0.9f) + i) * 6f);
            var fy = 567f + (MathF.Sin((fx * 0.0052f) + 0.4f) * 11f) + foamShift;
            var rx = 38f + (MathF.Sin((time * 2.1f) + i) * 6f);
            Raylib.DrawEllipseV(new Vector2(fx, fy), rx, 4.5f, Color.White.WithAlpha(0.68f));
        }

        // Water sparkles
        var sparkleCount = feat.BackdropLayers >= 5 ? 9 : 5;
        for (var i = 0; i < sparkleCount; i++)
        {
            var sx = 115f + (i * 128f) + (MathF.Sin((time * 0.85f) + i) * 14f);
            var sy = 490f + ((i % 3) * 18f);
            var alpha = 0.25f + (0.28f * MathF.Sin((time * 2.6f) + (i * 1.4f)));
            VectorArt.Capsule(new Vector2(sx - 11f, sy), new Vector2(sx + 11f, sy), 2.0f, Color.White.WithAlpha(alpha));
        }

        // Articulated swaying coconut palms with bark notches & feathered leaflets
        DrawDetailedPalmTree(new Vector2(30f, 714f), new Vector2(86f, 362f), new Vector2(134f, 174f), 1f, time, feat);
        DrawDetailedPalmTree(new Vector2(1254f, 714f), new Vector2(1196f, 372f), new Vector2(1144f, 190f), -1f, time + 1.5f, feat);

        // Ultra micro-atmosphere: gentle golden sea-spray mist glints along the shore
        if (feat.MicroAtmosphere)
        {
            for (var m = 0; m < 10; m++)
            {
                var mx = ((time * (14f + (m % 4) * 4f)) + (m * 133f)) % (W + 40f) - 20f;
                var my = 490f + ((m * 37f) % 150f) + (MathF.Sin((time * 1.8f) + m) * 10f);
                var a = 0.22f + (0.18f * MathF.Sin((time * 2.7f) + m));
                Raylib.DrawCircleV(new Vector2(mx, my), 2.5f + (m % 2), Theme.Hex(0xFFF6D0).WithAlpha(a));
            }
        }
    }

    private static void DrawDetailedPalmTree(Vector2 basePt, Vector2 midPt, Vector2 crownPt, float dir, float time, GraphicsFeatureSet feat)
    {
        var sway = MathF.Sin(time * 1.15f) * 8.5f;
        var tip = crownPt + new Vector2(sway * 0.72f, MathF.Abs(sway) * 0.18f);

        // Shaded outer trunk + sunlit inner trunk
        VectorArt.BezierCurve(basePt, midPt, tip, 28f, Theme.Hex(0x7C4F2B), 14);
        VectorArt.BezierCurve(basePt + new Vector2(4.5f * dir, 0f), midPt + new Vector2(3.5f * dir, 0f), tip, 16f, Theme.Hex(0xA67346), 14);

        // Segmented palm bark rings (Medium+)
        if (feat.BackdropLayers >= 5)
        {
            for (var seg = 1; seg <= 9; seg++)
            {
                var u = seg / 10f;
                var inv = 1f - u;
                var p = (inv * inv * basePt) + (2f * inv * u * midPt) + (u * u * tip);
                var halfW = 12f - (u * 4f);
                Raylib.DrawLineEx(
                    p + new Vector2(-halfW, 1.5f),
                    p + new Vector2(halfW, -1.5f),
                    2.2f,
                    Theme.Hex(0x5E3A1E).WithAlpha(0.55f));
            }
        }

        // Shaded coconut cluster with highlight dots
        ReadOnlySpan<Vector2> nuts = [tip + new Vector2(-11f, 14f), tip + new Vector2(11f, 16f), tip + new Vector2(0f, 21f)];
        for (var n = 0; n < nuts.Length; n++)
        {
            Raylib.DrawCircleV(nuts[n], 11.5f, Theme.Hex(0x5A361B));
            Raylib.DrawCircleV(nuts[n] + new Vector2(2.5f * dir, -2.5f), 6.5f, Theme.Hex(0x7A4E2B));
        }

        // Lush feathered palm fronds with central midrib and layered leaflet depth
        ReadOnlySpan<float> frondAngles = [-170f, -140f, -104f, -64f, -26f, 10f];
        ReadOnlySpan<float> frondLens = [154f, 168f, 142f, 148f, 164f, 136f];
        for (var i = 0; i < frondAngles.Length; i++)
        {
            var ang = frondAngles[i] + (sway * 0.65f);
            var darkCol = i % 2 == 0 ? Theme.Hex(0x237B43) : Theme.Hex(0x2F9654);
            var lightCol = i % 2 == 0 ? Theme.Hex(0x3DB064) : Theme.Hex(0x5AC976);
            var len = frondLens[i];

            // Back shaded silhouette frond + sunlit upper frond
            VectorArt.Petal(tip + new Vector2(0f, 3f), len, 40f, ang + 2f, darkCol, 8);
            VectorArt.Petal(tip, len * 0.94f, 30f, ang, lightCol, 8);

            // Central arched sunlit midrib spine
            var rad = ang * VectorArt.Deg2Rad;
            var ribEnd = tip + new Vector2(MathF.Cos(rad) * len * 0.88f, MathF.Sin(rad) * len * 0.88f);
            Raylib.DrawLineEx(tip, ribEnd, 2.5f, Theme.Hex(0xA6E69B).WithAlpha(0.75f));
        }
    }

    // =========================================================================
    // 2. FLORESTA AMAZÔNICA — Dossel estratificado, cachoeira, Samaúma com raízes e raios de sol
    // =========================================================================
    private static void BakeFlorestaStatic(GraphicsFeatureSet feat)
    {
        // Luminous sunlit emerald-to-cream rainforest clearing sky
        Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, 340, Theme.Hex(0x6FC99B), Theme.Hex(0xE8F6DE));
        Raylib.DrawRectangle(0, 338, VirtualScreen.Width, VirtualScreen.Height - 338, Theme.Hex(0xE8F6DE));

        // 3 atmospheric perspective rainforest canopy ridges receding into misty golden-teal
        if (feat.BackdropLayers >= 4)
        {
            VectorArt.WaveBand(0f, W, 386f, 560f, 26f, 0.007f, 0.4f, Theme.Hex(0x9ED4B6).WithAlpha(0.72f), 32);
            VectorArt.WaveBand(0f, W, 440f, 595f, 22f, 0.010f, 1.9f, Theme.Hex(0x6CB98D).WithAlpha(0.84f), 34);
            // Distant sunlit waterfall cliff tucked on the far-left ridge
            VectorArt.RotatedEllipse(new Vector2(158f, 456f), 64f, 42f, -6f, Theme.Hex(0x5E7A6E));
            Raylib.DrawRectangleRounded(new Rectangle(144f, 434f, 26f, 134f), 0.3f, 6, Theme.Hex(0xB8F3FA).WithAlpha(0.82f));
        }

        // Near lush rainforest undergrowth hill & turquoise forest creek
        VectorArt.WaveBand(0f, W, 502f, 626f, 18f, 0.012f, 2.7f, Theme.Hex(0x499E6D), 36);
        VectorArt.WaveBand(0f, W, 564f, 646f, 9f, 0.010f, 0.5f, Theme.Hex(0x48C2C7), 34);

        // Shaded moss forest floor with sunlit dappled clearing pools
        VectorArt.WaveBand(0f, W, 616f, H, 12f, 0.006f, 1.1f, Theme.Hex(0x3D8F5A), 38);
        VectorArt.WaveBand(0f, W, 658f, H, 10f, 0.005f, 2.9f, Theme.Hex(0x2F7848), 36);

        if (feat.CastShadows)
        {
            // Warm dappled sun patches + shaded trunk ground shadows
            Raylib.DrawEllipseV(new Vector2(420f, 668f), 110f, 18f, Theme.Hex(0x88D98E).WithAlpha(0.28f));
            Raylib.DrawEllipseV(new Vector2(840f, 672f), 120f, 18f, Theme.Hex(0x88D98E).WithAlpha(0.26f));
            Raylib.DrawEllipseV(new Vector2(88f, 692f), 108f, 22f, Theme.Hex(0x183E26).WithAlpha(0.36f));
            Raylib.DrawEllipseV(new Vector2(1192f, 692f), 108f, 22f, Theme.Hex(0x183E26).WithAlpha(0.36f));
        }

        // Framing monumental Samaúma trunks with sculpted buttress roots (raízes sapopemas)
        DrawSamaumaTrunk(leftSide: true, feat.BackdropLayers >= 5);
        DrawSamaumaTrunk(leftSide: false, feat.BackdropLayers >= 5);

        // Tropical bromeliads & river stones on foreground banks
        DrawBromeliad(new Vector2(124f, 654f), 1.0f, Theme.Hex(0xFF6B8B));
        DrawBromeliad(new Vector2(1154f, 658f), 0.95f, Theme.Hex(0xFFB338));
    }

    private static void DrawSamaumaTrunk(bool leftSide, bool detailed)
    {
        var xBase = leftSide ? 0f : W;
        var dir = leftSide ? 1f : -1f;

        // Main massive trunk silhouette + warm sunlit inner highlight
        Raylib.DrawRectangleRounded(
            new Rectangle(leftSide ? -26f : W - 64f, 40f, 90f, 690f),
            0.25f,
            6,
            Theme.Hex(0x5E3E26));
        Raylib.DrawRectangleRounded(
            new Rectangle(leftSide ? 18f : W - 46f, 52f, 28f, 660f),
            0.3f,
            6,
            Theme.Hex(0x7D5536).WithAlpha(0.85f));

        // Iconic Amazon buttress root flaring into the forest floor
        VectorArt.Tri(
            new Vector2(xBase, 510f),
            new Vector2(xBase + (dir * 142f), 710f),
            new Vector2(xBase, 720f),
            Theme.Hex(0x52341F));
        VectorArt.Tri(
            new Vector2(xBase + (dir * 18f), 548f),
            new Vector2(xBase + (dir * 114f), 708f),
            new Vector2(xBase + (dir * 20f), 716f),
            Theme.Hex(0x6E492D));

        if (detailed)
        {
            // Mossy green patches clinging to the humid bark
            Raylib.DrawEllipseV(new Vector2(xBase + (dir * 42f), 430f), 22f, 36f, Theme.Hex(0x47995B).WithAlpha(0.55f));
            Raylib.DrawEllipseV(new Vector2(xBase + (dir * 52f), 618f), 26f, 18f, Theme.Hex(0x53AD66).WithAlpha(0.62f));
        }
    }

    private static void DrawFlorestaAnimated(float time, GraphicsFeatureSet feat)
    {
        // Golden canopy sunbeams (god rays) filtering through the Amazon treetops (High/Ultra)
        if (feat.AtmosphericEffects)
        {
            for (var i = 0; i < 4; i++)
            {
                var x0 = 260f + (i * 225f) + (MathF.Sin((time * 0.45f) + i) * 18f);
                var alpha = (feat.MicroAtmosphere ? 0.11f : 0.075f) * (0.8f + (0.2f * MathF.Sin((time * 0.9f) + i)));
                VectorArt.Quad(
                    new Vector2(x0, 0f),
                    new Vector2(x0 + 68f, 0f),
                    new Vector2(x0 + 210f, 640f),
                    new Vector2(x0 + 108f, 640f),
                    Theme.Hex(0xFFF6C2).WithAlpha(alpha));
            }
        }

        // Animated waterfall shimmer & pool mist on the far-left cliff
        if (feat.BackdropLayers >= 4)
        {
            for (var s = 0; s < 3; s++)
            {
                var wy = 442f + (((time * 52f) + (s * 42f)) % 122f);
                Raylib.DrawLineEx(new Vector2(150f + (s * 6f), wy), new Vector2(150f + (s * 6f), wy + 18f), 2.5f, Color.White.WithAlpha(0.68f));
            }

            var mistR = 24f + (MathF.Sin(time * 2.4f) * 5f);
            Raylib.DrawEllipseV(new Vector2(158f, 568f), mistR * 1.4f, mistR * 0.45f, Color.White.WithAlpha(0.45f));
        }

        // Reflective ripples along the turquoise forest creek
        if (feat.WaterReflections)
        {
            for (var i = 0; i < 8; i++)
            {
                var rx = 180f + (i * 124f) + (MathF.Sin((time * 1.1f) + i) * 16f);
                var ry = 582f + ((i % 2) * 16f);
                VectorArt.Capsule(new Vector2(rx - 18f, ry), new Vector2(rx + 18f, ry), 2.2f, Theme.Hex(0xDDFBF7).WithAlpha(0.48f));
            }
        }

        // Swaying overhead tropical canopy clusters & hanging lianas framing upper corners
        var sway = MathF.Sin(time * 1.1f) * 7f;
        DrawCanopyCluster(new Vector2(118f + (sway * 0.5f), 42f), 1.08f, 1f);
        DrawCanopyCluster(new Vector2(1162f - (sway * 0.5f), 46f), 1.08f, -1f);

        // Hanging flexible Amazon vines gently undulating
        VectorArt.BezierCurve(new Vector2(168f, 0f), new Vector2(152f + sway, 130f), new Vector2(174f + (sway * 1.4f), 248f), 4.5f, Theme.Hex(0x2D8247), 10);
        VectorArt.BezierCurve(new Vector2(1112f, 0f), new Vector2(1130f - sway, 118f), new Vector2(1106f - (sway * 1.4f), 228f), 4.5f, Theme.Hex(0x2D8247), 10);

        // Broad swaying foreground ferns on far bottom edges
        for (var f = 0; f < 3; f++)
        {
            var a = -72f + (f * 26f) + (sway * 0.5f);
            VectorArt.Petal(new Vector2(26f, 704f), 118f, 28f, a, f % 2 == 0 ? Theme.Hex(0x287D44) : Theme.Hex(0x3DA65E), 7);
            VectorArt.Petal(new Vector2(1254f, 704f), 118f, 28f, -108f - (f * 26f) - (sway * 0.5f), f % 2 == 0 ? Theme.Hex(0x287D44) : Theme.Hex(0x3DA65E), 7);
        }

        // Ultra micro-atmosphere: drifting golden rainforest pollen motes
        if (feat.MicroAtmosphere)
        {
            for (var m = 0; m < 12; m++)
            {
                var mx = ((time * (10f + (m % 3) * 4f)) + (m * 113f)) % W;
                var my = 110f + ((m * 53f) % 480f) + (MathF.Sin((time * 1.6f) + m) * 14f);
                var a = 0.28f + (0.22f * MathF.Sin((time * 2.5f) + (m * 1.3f)));
                Raylib.DrawCircleV(new Vector2(mx, my), 2.4f, Theme.Hex(0xFFF39C).WithAlpha(a));
            }
        }
    }

    // =========================================================================
    // 3. ARRAIAL JUNINO — Entardecer quente, casinhas coloniais, igrejinha e balões de São João
    // =========================================================================
    private static void BakeArraialStatic(GraphicsFeatureSet feat)
    {
        // Warm festive twilight sky: deep plum-violet top fading smoothly into calm sunlit peach-cream center
        Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, 190, Theme.Hex(0x6B589E), Theme.Hex(0xE08488));
        Raylib.DrawRectangleGradientV(0, 188, VirtualScreen.Width, 300, Theme.Hex(0xE08488), Theme.Hex(0xFDECD2));
        Raylib.DrawRectangle(0, 486, VirtualScreen.Width, VirtualScreen.Height - 486, Theme.Hex(0xFDECD2));

        // Distant rolling northeastern serra hills
        VectorArt.WaveBand(0f, W, 492f, 620f, 26f, 0.0055f, 0.8f, Theme.Hex(0xB88996).WithAlpha(0.75f), 36);
        VectorArt.WaveBand(0f, W, 536f, 648f, 20f, 0.0070f, 2.2f, Theme.Hex(0x9C6E7C).WithAlpha(0.86f), 36);

        // Charming colonial Brazilian village houses & chapel framing the left and right edges!
        if (feat.BackdropLayers >= 4)
        {
            DrawColonialHouse(new Vector2(28f, 514f), 92f, 92f, Theme.Hex(0xFFF4DE), Theme.Hex(0x1E6FD9), Theme.Hex(0xD46238), feat.CastShadows);
            DrawColonialHouse(new Vector2(122f, 534f), 78f, 76f, Theme.Hex(0xFFE7B8), Theme.Hex(0x28A75B), Theme.Hex(0xC9562E), feat.CastShadows);

            DrawColonialHouse(new Vector2(1072f, 530f), 84f, 80f, Theme.Hex(0xFFE4D6), Theme.Hex(0xE67E22), Theme.Hex(0xC9562E), feat.CastShadows);
            if (feat.BackdropLayers >= 5)
                DrawColonialChapel(new Vector2(1158f, 474f), feat.CastShadows);
        }

        // Warm textured village plaza earth & subtle cobbled floor
        VectorArt.WaveBand(0f, W, 594f, H, 10f, 0.005f, 1.3f, Theme.Hex(0xE6BE94), 38);
        VectorArt.WaveBand(0f, W, 646f, H, 10f, 0.0045f, 2.7f, Theme.Hex(0xD4A276), 36);

        // Rustic festive wooden poles framing left and right foreground corners
        Raylib.DrawRectangleRounded(new Rectangle(12f, 72f, 14f, 648f), 0.3f, 4, Theme.Hex(0x6E4224));
        Raylib.DrawRectangleRounded(new Rectangle(W - 26f, 72f, 14f, 648f), 0.3f, 4, Theme.Hex(0x6E4224));
    }

    private static void DrawColonialHouse(Vector2 topLeft, float w, float h, Color wall, Color trim, Color roof, bool castShadows)
    {
        if (castShadows)
            Raylib.DrawRectangleRounded(new Rectangle(topLeft.X + 8f, topLeft.Y + h - 8f, w + 8f, 16f), 0.4f, 4, Theme.Hex(0x4F3026).WithAlpha(0.28f));

        // Facade + subtle side shading
        Raylib.DrawRectangle((int)topLeft.X, (int)topLeft.Y, (int)w, (int)h, wall);
        Raylib.DrawRectangle((int)topLeft.X, (int)topLeft.Y, 12, (int)h, new Color(48, 32, 42, 28));

        // Terracotta pitched clay roof with overhang shadow
        VectorArt.Tri(
            topLeft + new Vector2(-10f, 4f),
            topLeft + new Vector2(w + 10f, 4f),
            topLeft + new Vector2(w * 0.5f, -34f),
            roof);
        Raylib.DrawRectangle((int)topLeft.X, (int)topLeft.Y + 2, (int)w, 6, new Color(60, 26, 18, 45));

        // Colorful colonial door & warm glowing window
        Raylib.DrawRectangleRounded(new Rectangle(topLeft.X + 14f, topLeft.Y + h - 42f, 22f, 42f), 0.25f, 4, trim);
        Raylib.DrawRectangleRounded(new Rectangle(topLeft.X + w - 34f, topLeft.Y + 24f, 22f, 26f), 0.2f, 4, Theme.Hex(0xFFE78C));
        Raylib.DrawRectangleLinesEx(new Rectangle(topLeft.X + w - 34f, topLeft.Y + 24f, 22f, 26f), 2.2f, trim);
    }

    private static void DrawColonialChapel(Vector2 topLeft, bool castShadows)
    {
        if (castShadows)
            Raylib.DrawRectangleRounded(new Rectangle(topLeft.X + 8f, topLeft.Y + 128f, 92f, 16f), 0.4f, 4, Theme.Hex(0x4F3026).WithAlpha(0.28f));

        // Whitewashed nave & bell tower
        Raylib.DrawRectangle((int)topLeft.X, (int)topLeft.Y + 34, 88, 102, Theme.Hex(0xFFF9EE));
        Raylib.DrawRectangle((int)topLeft.X + 24, (int)topLeft.Y, 40, 44, Theme.Hex(0xFFF9EE));
        VectorArt.Tri(topLeft + new Vector2(18f, 2f), topLeft + new Vector2(70f, 2f), topLeft + new Vector2(44f, -24f), Theme.Hex(0x3B7BC4));
        // Tiny cross finial
        Raylib.DrawLineEx(topLeft + new Vector2(44f, -36f), topLeft + new Vector2(44f, -22f), 2.5f, Theme.Yellow);
        Raylib.DrawLineEx(topLeft + new Vector2(39f, -31f), topLeft + new Vector2(49f, -31f), 2.5f, Theme.Yellow);
        // Bell arch + arched glowing rose window & door
        Raylib.DrawCircleV(topLeft + new Vector2(44f, 20f), 9f, Theme.Hex(0x4F5B78));
        Raylib.DrawCircleV(topLeft + new Vector2(44f, 58f), 11f, Theme.Hex(0xFFE58A));
        Raylib.DrawRectangleRounded(new Rectangle(topLeft.X + 31f, topLeft.Y + 86f, 26f, 50f), 0.35f, 6, Theme.Hex(0x8C4B28));
    }

    private static void DrawArraialAnimated(float time, GraphicsFeatureSet feat)
    {
        // Twinkling evening stars across the upper violet dusk
        for (var i = 0; i < 14; i++)
        {
            var sx = 54f + (i * 88f);
            var sy = 22f + ((i * 29f) % 86f);
            var twinkle = 0.4f + (0.6f * MathF.Sin((time * 2.8f) + (i * 1.4f)));
            Shapes.DrawSparkle(new Vector2(sx, sy), 4.5f * twinkle, Theme.Hex(0xFFF5B8).WithAlpha(0.75f * twinkle), 0f);
        }

        // Distant drifting colorful São João paper lanterns floating gently upward
        if (feat.BackdropLayers >= 5)
        {
            DrawFloatingLantern(new Vector2(236f + (MathF.Sin(time * 0.6f) * 14f), 156f + (MathF.Cos(time * 0.8f) * 9f)), 0.78f, Theme.Orange, Theme.Yellow, time);
            DrawFloatingLantern(new Vector2(1038f + (MathF.Cos(time * 0.5f) * 16f), 144f + (MathF.Sin(time * 0.7f) * 10f)), 0.84f, Theme.Pink, Theme.Yellow, time + 1.5f);
        }

        // Dual festive overhead bandeirinha garlands gently swaying
        DrawBandeirinhaGarland(0f, 640f, 36f, 68f, 11, time, feat.CastShadows);
        DrawBandeirinhaGarland(640f, W, 68f, 36f, 11, time + 1.1f, feat.CastShadows);

        // Warm atmospheric dusk rays & floating bonfire embers (High/Ultra)
        if (feat.AtmosphericEffects)
        {
            Raylib.DrawEllipseV(new Vector2(640f, 602f), 340f, 68f, Theme.Hex(0xFFA94D).WithAlpha(0.11f));
        }

        if (feat.MicroAtmosphere)
        {
            for (var e = 0; e < 12; e++)
            {
                var ex = 90f + ((e * 104f) % 1100f) + (MathF.Sin((time * 2.1f) + e) * 18f);
                var ey = 660f - (((time * (26f + (e % 4) * 8f)) + (e * 67f)) % 520f);
                var a = 0.35f + (0.35f * MathF.Sin((time * 4.5f) + e));
                Raylib.DrawCircleV(new Vector2(ex, ey), 2.4f, Theme.Hex(0xFFD262).WithAlpha(a));
            }
        }
    }

    private static void DrawBandeirinhaGarland(float x0, float x1, float y0, float y1, int count, float time, bool castShadows)
    {
        var prev = new Vector2(x0, y0);
        for (var i = 1; i <= count; i++)
        {
            var t = (float)i / count;
            var sag = MathF.Sin(t * MathF.PI) * 34f;
            var sway = MathF.Sin((time * 2.0f) + (t * 4f)) * 3.5f;
            var curr = new Vector2(x0 + ((x1 - x0) * t), y0 + ((y1 - y0) * t) + sag + sway);

            Raylib.DrawLineEx(prev, curr, 2.2f, Theme.Hex(0x5E3E26).WithAlpha(0.75f));

            var mid = (prev + curr) * 0.5f;
            var col = BandeirinhaColors[i % BandeirinhaColors.Length];
            var flutter = MathF.Sin((time * 4.8f) + i) * 3.5f;
            if (castShadows)
            {
                VectorArt.Tri(
                    prev + new Vector2(3f, 4f),
                    curr + new Vector2(3f, 4f),
                    new Vector2(mid.X + flutter + 3f, mid.Y + 32f),
                    new Color(32, 20, 42, 34));
            }

            VectorArt.Tri(prev + new Vector2(2f, 1f), curr + new Vector2(-2f, 1f), new Vector2(mid.X + flutter, mid.Y + 29f), col);
            prev = curr;
        }
    }

    private static void DrawFloatingLantern(Vector2 c, float scale, Color topCol, Color botCol, float time)
    {
        var pulse = 0.78f + (0.22f * MathF.Sin(time * 4.2f));
        Raylib.DrawCircleV(c, 32f * scale, Theme.Yellow.WithAlpha(0.16f * pulse));
        VectorArt.Tri(c + new Vector2(0f, -22f * scale), c + new Vector2(-15f * scale, 0f), c + new Vector2(15f * scale, 0f), topCol);
        VectorArt.Tri(c + new Vector2(-15f * scale, 0f), c + new Vector2(15f * scale, 0f), c + new Vector2(0f, 18f * scale), botCol);
        Raylib.DrawCircleV(c + new Vector2(0f, 20f * scale), 3.5f * scale, Theme.Hex(0xFFF6B8));
    }

    // =========================================================================
    // 4. RIO DOS BOTOS — Pôr-do-sol amazônico reflexivo, palafitas, canoa e vitórias-régias
    // =========================================================================
    private static void BakeRioStatic(GraphicsFeatureSet feat)
    {
        // Luminous Amazon sunset sky (indigo-violet upper -> rose coral -> golden peach center)
        Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, 180, Theme.Hex(0x5E6EC2), Theme.Hex(0xE084A6));
        Raylib.DrawRectangleGradientV(0, 178, VirtualScreen.Width, 276, Theme.Hex(0xE084A6), Theme.Hex(0xFDEFD9));

        // Distant silhouetted riverside jungle treeline
        VectorArt.WaveBand(0f, W, 424f, 468f, 18f, 0.012f, 0.6f, Theme.Hex(0x6D7D8C).WithAlpha(0.75f), 42);
        VectorArt.WaveBand(0f, W, 444f, 474f, 12f, 0.018f, 2.0f, Theme.Hex(0x47736A).WithAlpha(0.90f), 44);

        // Deep shimmering Amazon river surface gradient
        Raylib.DrawRectangleGradientV(0, 462, VirtualScreen.Width, 260, Theme.Hex(0xD98DA8), Theme.Hex(0x319AB0));
        Raylib.DrawRectangleGradientV(0, 560, VirtualScreen.Width, 162, Theme.Hex(0x3AA8B8), Theme.Hex(0x1E768A));

        // Charming wooden Amazon stilt house (palafita) tucked on the far-left bank
        if (feat.BackdropLayers >= 4)
        {
            DrawRiversidePalafita(new Vector2(22f, 446f), feat.CastShadows);
            // Lush right riverside grassy bank & banana leaves
            VectorArt.WaveBand(1040f, W, 466f, 540f, 14f, 0.018f, 1.0f, Theme.Hex(0x2F7E58), 16);
        }

        // Foreground curved riverbanks framing bottom corners
        VectorArt.WaveBand(0f, 260f, 648f, H, 14f, 0.016f, 0.4f, Theme.Hex(0x2B734E), 16);
        VectorArt.WaveBand(1020f, W, 646f, H, 14f, 0.016f, 2.1f, Theme.Hex(0x2B734E), 16);
    }

    private static void DrawRiversidePalafita(Vector2 topLeft, bool castShadows)
    {
        // Wooden stilts plunging into the river + dark water reflections beneath posts
        for (var i = 0; i < 4; i++)
        {
            var px = topLeft.X + 16f + (i * 34f);
            Raylib.DrawRectangle((int)px, (int)topLeft.Y + 62, 6, 62, Theme.Hex(0x5E3B20));
            if (castShadows)
                Raylib.DrawRectangle((int)px, (int)topLeft.Y + 124, 6, 36, Theme.Hex(0x2A4E59).WithAlpha(0.35f));
        }

        // Wooden plank porch deck
        Raylib.DrawRectangleRounded(new Rectangle(topLeft.X + 4f, topLeft.Y + 58f, 138f, 10f), 0.3f, 4, Theme.Hex(0x8C5832));

        // Cozy timber cabin & sloped thatched roof
        Raylib.DrawRectangle((int)topLeft.X + 14, (int)topLeft.Y + 6, 104, 54, Theme.Hex(0xA66A3E));
        VectorArt.Tri(topLeft + new Vector2(2f, 10f), topLeft + new Vector2(130f, 10f), topLeft + new Vector2(66f, -24f), Theme.Hex(0x7A4F2B));
        // Warm glowing doorway & window
        Raylib.DrawRectangleRounded(new Rectangle(topLeft.X + 32f, topLeft.Y + 22f, 22f, 36f), 0.2f, 4, Theme.Hex(0xFFE082));
        Raylib.DrawRectangleRounded(new Rectangle(topLeft.X + 74f, topLeft.Y + 22f, 26f, 20f), 0.2f, 4, Theme.Hex(0xFFE58C));
        Raylib.DrawRectangleLinesEx(new Rectangle(topLeft.X + 74f, topLeft.Y + 22f, 26f, 20f), 2f, Theme.Hex(0x5E3B20));
    }

    private static void DrawRioAnimated(float time, GraphicsFeatureSet feat)
    {
        // Sunset golden-orange sun hovering above the river treeline
        var sunPos = new Vector2(1070f, 386f);
        if (feat.AtmosphericEffects)
        {
            Raylib.DrawEllipseV(sunPos, 240f, 96f, Theme.Hex(0xFFD599).WithAlpha(0.20f));
        }

        Raylib.DrawCircleV(sunPos, 78f, Theme.Hex(0xFFCB77).WithAlpha(0.24f));
        Raylib.DrawCircleV(sunPos, 46f, Theme.Hex(0xFFE18C));
        Raylib.DrawCircleV(sunPos, 35f, Theme.Hex(0xFFF4C2));

        // Drifting coral-tinted sunset clouds
        DrawShadedCloud(time, 220f, 88f, 10f, 0.88f, Theme.Hex(0xF5B5C2));
        DrawShadedCloud(time, 760f, 72f, 8f, 0.78f, Theme.Hex(0xF5B5C2));

        // Animated shimmering river sunset reflection column (High/Ultra)
        if (feat.WaterReflections)
        {
            for (var r = 0; r < 11; r++)
            {
                var y = 472f + (r * 16f);
                var w = 104f - (r * 4f) + (MathF.Sin((time * 2.8f) + (r * 0.8f)) * 18f);
                var dx = MathF.Sin((time * 2.1f) + (r * 1.2f)) * 12f;
                var alpha = (0.42f - (r * 0.025f)) * (0.78f + (0.22f * MathF.Sin((time * 3.8f) + r)));
                VectorArt.Capsule(
                    new Vector2(sunPos.X + dx - (w * 0.5f), y),
                    new Vector2(sunPos.X + dx + (w * 0.5f), y),
                    3.2f,
                    Theme.Hex(0xFFE69E).WithAlpha(alpha));
            }
        }

        // Gentle horizontal river current streaks
        for (var i = 0; i < 8; i++)
        {
            var rx = 160f + (i * 130f) + (MathF.Sin((time * 0.9f) + i) * 18f);
            var ry = 510f + ((i % 3) * 44f);
            VectorArt.Capsule(new Vector2(rx - 24f, ry), new Vector2(rx + 24f, ry), 2.2f, Color.White.WithAlpha(0.28f));
        }

        // Bobbing wooden Amazon river canoe on the left bank
        if (feat.BackdropLayers >= 5)
        {
            var cy = 594f + (MathF.Sin(time * 2.0f) * 3f);
            if (feat.CastShadows)
                Raylib.DrawEllipseV(new Vector2(184f, cy + 12f), 52f, 8f, Theme.Hex(0x164D5E).WithAlpha(0.35f));
            VectorArt.Quad(
                new Vector2(132f, cy - 4f),
                new Vector2(236f, cy - 4f),
                new Vector2(220f, cy + 11f),
                new Vector2(148f, cy + 11f),
                Theme.Hex(0x8C522B));
            Raylib.DrawLineEx(new Vector2(138f, cy), new Vector2(230f, cy), 2.5f, Theme.Hex(0xD4925A));
        }

        // Giant floating Amazon vitórias-régias (water lilies) with shadows & blooming pink lotus
        DrawVitoriaRegia(new Vector2(126f, 654f + (MathF.Sin(time * 1.8f) * 3f)), 48f, hasFlower: true, feat.CastShadows);
        DrawVitoriaRegia(new Vector2(1148f, 646f + (MathF.Sin((time * 1.8f) + 1.4f) * 3f)), 52f, hasFlower: true, feat.CastShadows);
        DrawVitoriaRegia(new Vector2(1042f, 680f + (MathF.Sin((time * 1.6f) + 2.7f) * 2.5f)), 34f, hasFlower: false, feat.CastShadows);

        if (feat.MicroAtmosphere)
        {
            for (var m = 0; m < 10; m++)
            {
                var mx = ((time * (12f + (m % 3) * 3f)) + (m * 137f)) % W;
                var my = 468f + ((m * 29f) % 180f) + (MathF.Sin((time * 1.9f) + m) * 6f);
                Raylib.DrawCircleV(new Vector2(mx, my), 2.2f, Theme.Hex(0xFFE8B5).WithAlpha(0.32f));
            }
        }
    }

    private static void DrawVitoriaRegia(Vector2 center, float radius, bool hasFlower, bool castShadows)
    {
        if (castShadows)
            Raylib.DrawEllipseV(center + new Vector2(4f, 6f), radius * 1.04f, radius * 0.44f, Theme.Hex(0x0E4254).WithAlpha(0.38f));

        // Upturned bronze-red rim + emerald lily pad + radial veins
        Raylib.DrawEllipseV(center, radius, radius * 0.42f, Theme.Hex(0x288C54));
        Raylib.DrawEllipseV(center + new Vector2(0f, -2f), radius * 0.92f, radius * 0.36f, Theme.Hex(0x3DB56A));
        Raylib.DrawEllipseLinesV(center, radius, radius * 0.42f, Theme.Hex(0x1E6B40));

        // Signature V-notch cutout
        VectorArt.Tri(center, center + new Vector2(radius * 0.95f, -radius * 0.14f), center + new Vector2(radius * 0.95f, radius * 0.14f), Theme.Hex(0x2B8B9E));

        if (hasFlower)
        {
            var fc = center + new Vector2(-radius * 0.22f, -6f);
            for (var p = 0; p < 6; p++)
                VectorArt.Petal(fc, 15f, 8f, -150f + (p * 30f), p % 2 == 0 ? Theme.Hex(0xFFF0F5) : Theme.Hex(0xFF9AC2), 5);
            Raylib.DrawCircleV(fc, 5f, Theme.Yellow);
        }
    }

    // =========================================================================
    // 5. SÍTIO DO FOLCLORE — Noite encantada, lua com crateras, casarão iluminado e araucárias
    // =========================================================================
    private static void BakeFolcloreStatic(GraphicsFeatureSet feat)
    {
        // Deep velvety midnight indigo sky
        Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, 490, Theme.Hex(0x141B3E), Theme.Hex(0x2E3B75));
        Raylib.DrawRectangle(0, 488, VirtualScreen.Width, VirtualScreen.Height - 488, Theme.Hex(0x2E3B75));

        // Luminous moon with subtle craters & multi-ring halo at upper right
        var moonPos = new Vector2(1108f, 114f);
        Raylib.DrawCircleV(moonPos, 116f, Theme.Hex(0xD8E2FF).WithAlpha(0.08f));
        Raylib.DrawCircleV(moonPos, 76f, Theme.Hex(0xEEF2FF).WithAlpha(0.14f));
        Raylib.DrawCircleV(moonPos, 46f, Theme.Hex(0xFFF7CE));
        // Subtle lunar crater textures
        Raylib.DrawCircleV(moonPos + new Vector2(-14f, -8f), 9f, Theme.Hex(0xE8D9A2).WithAlpha(0.55f));
        Raylib.DrawCircleV(moonPos + new Vector2(10f, 14f), 7f, Theme.Hex(0xE8D9A2).WithAlpha(0.45f));
        Raylib.DrawCircleV(moonPos + new Vector2(14f, -14f), 5f, Theme.Hex(0xE8D9A2).WithAlpha(0.40f));
        // Gentle crescent shadow edge
        Raylib.DrawCircleV(moonPos + new Vector2(18f, -12f), 36f, Theme.Hex(0x1D2754).WithAlpha(0.88f));

        // Layered moonlit hills in 2 atmospheric planes
        VectorArt.WaveBand(0f, W, 486f, 636f, 24f, 0.0055f, 0.6f, Theme.Hex(0x252E5E), 36);
        VectorArt.WaveBand(0f, W, 548f, H, 20f, 0.0065f, 2.2f, Theme.Hex(0x1C244D), 36);

        // Iconic silhouetted Brazilian Araucárias framing the horizon
        DrawAraucariaSilhouette(new Vector2(1176f, 566f), 1.05f, Theme.Hex(0x181F44));
        DrawAraucariaSilhouette(new Vector2(1082f, 578f), 0.78f, Theme.Hex(0x1E2652));
        DrawAraucariaSilhouette(new Vector2(218f, 572f), 0.72f, Theme.Hex(0x1E2652));

        // Cozy folkloric Brazilian farmhouse (casarão do sítio) tucked on the far-left hill
        if (feat.BackdropLayers >= 4)
        {
            DrawFolcloreFarmhouse(new Vector2(22f, 498f), feat.CastShadows);
        }

        // Moonlit foreground meadow & rustic wooden fence along bottom corners
        VectorArt.WaveBand(0f, W, 634f, H, 10f, 0.0045f, 1.4f, Theme.Hex(0x171D3E), 36);
        DrawRusticFence(16f, 260f, 652f);
        DrawRusticFence(1010f, 1264f, 652f);
    }

    private static void DrawFolcloreFarmhouse(Vector2 topLeft, bool castShadows)
    {
        if (castShadows)
            Raylib.DrawEllipseV(topLeft + new Vector2(76f, 102f), 84f, 14f, new Color(8, 10, 26, 95));

        // Cozy farmhouse body + veranda roof
        Raylib.DrawRectangle((int)topLeft.X + 10, (int)topLeft.Y + 20, 126, 80, Theme.Hex(0x363F6E));
        VectorArt.Tri(topLeft + new Vector2(-4f, 24f), topLeft + new Vector2(148f, 24f), topLeft + new Vector2(72f, -14f), Theme.Hex(0x282E54));
        // Warm golden lantern windows inviting the reader
        Raylib.DrawRectangleRounded(new Rectangle(topLeft.X + 28f, topLeft.Y + 42f, 24f, 26f), 0.2f, 4, Theme.Hex(0xFFE27A));
        Raylib.DrawRectangleRounded(new Rectangle(topLeft.X + 86f, topLeft.Y + 42f, 24f, 26f), 0.2f, 4, Theme.Hex(0xFFE27A));
        Raylib.DrawRectangleRounded(new Rectangle(topLeft.X + 60f, topLeft.Y + 52f, 18f, 48f), 0.2f, 4, Theme.Hex(0x4E3936));
        // Cozy hanging porch lantern
        Raylib.DrawCircleV(topLeft + new Vector2(69f, 38f), 14f, Theme.Hex(0xFFE27A).WithAlpha(0.24f));
        Raylib.DrawCircleV(topLeft + new Vector2(69f, 38f), 4f, Theme.Hex(0xFFF6B8));
    }

    private static void DrawAraucariaSilhouette(Vector2 basePt, float scale, Color col)
    {
        var s = scale;
        Raylib.DrawRectangle((int)(basePt.X - (7f * s)), (int)(basePt.Y - (145f * s)), (int)(14f * s), (int)(145f * s), col);
        // Classic candelabra crown branches
        VectorArt.BezierCurve(basePt + new Vector2(0f, -108f * s), basePt + new Vector2(-46f * s, -102f * s), basePt + new Vector2(-62f * s, -130f * s), 6f * s, col, 8);
        VectorArt.BezierCurve(basePt + new Vector2(0f, -108f * s), basePt + new Vector2(46f * s, -102f * s), basePt + new Vector2(62f * s, -130f * s), 6f * s, col, 8);
        Raylib.DrawEllipseV(basePt + new Vector2(-62f * s, -134f * s), 28f * s, 9f * s, col);
        Raylib.DrawEllipseV(basePt + new Vector2(62f * s, -134f * s), 28f * s, 9f * s, col);
        Raylib.DrawEllipseV(basePt + new Vector2(0f, -152f * s), 42f * s, 12f * s, col);
    }

    private static void DrawRusticFence(float x0, float x1, float y)
    {
        var fenceCol = Theme.Hex(0x2B335C);
        Raylib.DrawLineEx(new Vector2(x0, y + 10f), new Vector2(x1, y + 10f), 4f, fenceCol);
        Raylib.DrawLineEx(new Vector2(x0, y + 26f), new Vector2(x1, y + 26f), 4f, fenceCol);
        for (var x = x0; x <= x1; x += 38f)
            Raylib.DrawRectangleRounded(new Rectangle(x - 3.5f, y, 7f, 44f), 0.3f, 3, fenceCol);
    }

    private static void DrawFolcloreAnimated(float time, GraphicsFeatureSet feat)
    {
        // Twinkling starry night constellations
        for (var i = 0; i < 26; i++)
        {
            var sx = 32f + ((i * 97f) % (W - 64f));
            var sy = 20f + ((i * 53f) % 240f);
            var tw = 0.35f + (0.65f * MathF.Sin((time * 2.4f) + (i * 1.7f)));
            Raylib.DrawCircleV(new Vector2(sx, sy), 1.5f + ((i % 3) * 0.7f), Theme.Hex(0xE8F0FF).WithAlpha(0.75f * tw));
        }

        // Soft drifting silver-blue nocturnal mist across the meadow (High/Ultra)
        if (feat.AtmosphericEffects)
        {
            var drift = MathF.Sin(time * 0.35f) * 48f;
            Raylib.DrawEllipseV(new Vector2(360f + drift, 608f), 290f, 32f, Theme.Hex(0xA6B8FF).WithAlpha(0.09f));
            Raylib.DrawEllipseV(new Vector2(920f - drift, 618f), 310f, 34f, Theme.Hex(0xA6B8FF).WithAlpha(0.09f));
        }

        // Cozy farmhouse lantern warm breathing halo
        if (feat.BackdropLayers >= 4)
        {
            var pulse = 0.75f + (0.25f * MathF.Sin(time * 3.1f));
            Raylib.DrawCircleV(new Vector2(91f, 536f), 38f * pulse, Theme.Hex(0xFFE380).WithAlpha(0.14f * pulse));
        }

        // Ultra micro-atmosphere: magical shimmering stardust wisps
        if (feat.MicroAtmosphere)
        {
            for (var m = 0; m < 12; m++)
            {
                var mx = ((time * (9f + (m % 4) * 3f)) + (m * 117f)) % W;
                var my = 160f + ((m * 47f) % 420f) + (MathF.Sin((time * 2.2f) + m) * 14f);
                var tw = 0.35f + (0.65f * MathF.Sin((time * 3.8f) + (m * 1.1f)));
                Raylib.DrawCircleV(new Vector2(mx, my), 2.2f, Theme.Hex(0xE8FF8A).WithAlpha(0.45f * tw));
            }
        }
    }

    // =========================================================================
    // SHARED ARTISTIC HELPERS
    // =========================================================================
    private static void DrawShadedCloud(float time, float startX, float y, float speed, float scale, Color undersideTint)
    {
        var x = ((startX + (time * speed)) % (W + 260f)) - 130f;
        var s = scale;
        var basePt = new Vector2(x, y);

        // Cool soft cloud underside shadow
        Raylib.DrawEllipseV(basePt + new Vector2(0f, 10f * s), 58f * s, 18f * s, undersideTint.WithAlpha(0.65f));
        // Sunlit puffy storybook cloud domes
        Raylib.DrawCircleV(basePt + new Vector2(-34f * s, 2f * s), 24f * s, Color.White.WithAlpha(0.92f));
        Raylib.DrawCircleV(basePt + new Vector2(-8f * s, -10f * s), 32f * s, Color.White.WithAlpha(0.95f));
        Raylib.DrawCircleV(basePt + new Vector2(24f * s, -4f * s), 26f * s, Color.White.WithAlpha(0.93f));
        Raylib.DrawCircleV(basePt + new Vector2(42f * s, 6f * s), 18f * s, Color.White.WithAlpha(0.88f));
    }

    private static void DrawSandGrassTuft(Vector2 root, float s)
    {
        VectorArt.Petal(root, 36f * s, 8f * s, -118f, Theme.Hex(0x4E9E56), 5);
        VectorArt.Petal(root, 44f * s, 9f * s, -94f, Theme.Hex(0x63B86A), 5);
        VectorArt.Petal(root, 34f * s, 8f * s, -68f, Theme.Hex(0x46924E), 5);
    }

    private static void DrawDetailedShell(Vector2 center, float r, Color col, bool castShadows)
    {
        if (castShadows)
            Raylib.DrawEllipseV(center + new Vector2(2f, r * 0.42f), r * 0.95f, r * 0.28f, Theme.Hex(0x9E7A42).WithAlpha(0.32f));

        Raylib.DrawCircleV(center, r, col.Darken(0.08f));
        Raylib.DrawCircleV(center + new Vector2(-r * 0.14f, -r * 0.14f), r * 0.72f, col.Lighten(0.18f));
        for (var i = -2; i <= 2; i++)
        {
            var a = (-90f + (i * 26f)) * VectorArt.Deg2Rad;
            Raylib.DrawLineEx(
                center + new Vector2(0f, r * 0.45f),
                center + new Vector2(MathF.Cos(a) * r * 0.86f, MathF.Sin(a) * r * 0.86f),
                1.4f,
                col.Darken(0.24f).WithAlpha(0.65f));
        }
    }

    private static void DrawDetailedStarfish(Vector2 center, float r, bool castShadows)
    {
        if (castShadows)
            Raylib.DrawEllipseV(center + new Vector2(3f, r * 0.36f), r * 0.96f, r * 0.34f, Theme.Hex(0x9E7A42).WithAlpha(0.32f));

        Shapes.DrawStar(center, r, Theme.Orange.Darken(0.05f), 18f);
        Shapes.DrawStar(center + new Vector2(-1f, -1f), r * 0.62f, Theme.Orange.Lighten(0.28f), 18f);
        Raylib.DrawCircleV(center, 2.4f, Theme.Yellow.Lighten(0.35f));
    }

    private static void DrawCanopyCluster(Vector2 center, float s, float dir)
    {
        Raylib.DrawCircleV(center + new Vector2(-52f * s * dir, 12f * s), 58f * s, Theme.Hex(0x216E3C));
        Raylib.DrawCircleV(center + new Vector2(18f * s * dir, -6f * s), 68f * s, Theme.Hex(0x2B874B));
        Raylib.DrawCircleV(center + new Vector2(74f * s * dir, 18f * s), 52f * s, Theme.Hex(0x37A05A));
        Raylib.DrawCircleV(center + new Vector2(8f * s * dir, -14f * s), 42f * s, Theme.Hex(0x4DB86E).WithAlpha(0.75f));
    }

    private static void DrawBromeliad(Vector2 root, float s, Color flower)
    {
        for (var i = -2; i <= 2; i++)
            VectorArt.Petal(root, 34f * s, 10f * s, -90f + (i * 28f), i % 2 == 0 ? Theme.Hex(0x2A884A) : Theme.Hex(0x3CA85E), 5);
        VectorArt.Petal(root + new Vector2(0f, -6f * s), 24f * s, 9f * s, -90f, flower, 5);
        VectorArt.Petal(root + new Vector2(-4f * s, -4f * s), 18f * s, 7f * s, -112f, flower.Lighten(0.18f), 5);
        VectorArt.Petal(root + new Vector2(4f * s, -4f * s), 18f * s, 7f * s, -68f, flower.Lighten(0.18f), 5);
    }
}
