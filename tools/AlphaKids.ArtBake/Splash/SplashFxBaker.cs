using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;

namespace AlphaKids.ArtBake.Splash;

/// <summary>
/// Gerador determinístico de sprites cartum de FX e props para os 6 wallpapers animados da Tela Inicial
/// (<c>splash_fx</c> — Micro-Fase B.1 / PR-PAISAGEM-1…6): notas musicais com traço sépia <c>#2B1608</c>,
/// brilho de brisa/luz em 4 quadros, concha costeira e halo radial suave do farol/lampião.
/// Renderizado por supersampling 4× em CPU (zero dependências, 100% reproduzível byte a byte).
/// </summary>
internal static class SplashFxBaker
{
    private const int Supersample = 4;

    // Paleta fiel à Bíblia de Arte & PR-PAISAGEM-1 (nunca preto puro).
    private static readonly (float R, float G, float B) Ink = (0x2B / 255f, 0x16 / 255f, 0x08 / 255f);
    private static readonly (float R, float G, float B) GoldLight = (0xFF / 255f, 0xF5 / 255f, 0xB8 / 255f);
    private static readonly (float R, float G, float B) GoldMid = (0xF7 / 255f, 0xCA / 255f, 0x4Cu / 255f);
    private static readonly (float R, float G, float B) ShellCream = (0xFA / 255f, 0xEB / 255f, 0xD2 / 255f);
    private static readonly (float R, float G, float B) ShellCoral = (0xEA / 255f, 0xA2 / 255f, 0x9Au / 255f);

    public static IReadOnlyList<BakedAsset> BakeAll() =>
    [
        BakeStaticProp("vfx_note_eighth", 32, 32, RenderEighthNote),
        BakeStaticProp("vfx_note_beamed", 40, 32, RenderBeamedNote),
        BakeBreezeSparkle("vfx_breeze_sparkle", 24, 4),
        BakeStaticProp("prop_seashell", 36, 28, RenderSeashell),
        BakeStaticProp("prop_lantern_glow", 64, 64, RenderLanternGlow),
    ];

    private static BakedAsset BakeStaticProp(string assetId, int logicalW, int logicalH, Func<float, float, (float R, float G, float B, float A)> sample)
    {
        var frameId = AssetExporter.FrameId(assetId, 0);
        var scales = new List<ScaleFrames>(ExportFiles.Scales.Count);
        foreach (var scale in ExportFiles.Scales)
        {
            var pw = ToonAtlasScalePolicy.ScaledSize(logicalW, scale);
            var ph = ToonAtlasScalePolicy.ScaledSize(logicalH, scale);
            scales.Add(new ScaleFrames(scale, [RenderSupersampled(pw, ph, sample)]));
        }

        var drawings = new List<ToonAtlasDrawing>
        {
            new()
            {
                Id = frameId,
                Width = logicalW,
                Height = logicalH,
                PivotX = logicalW * 0.5f,
                PivotY = logicalH * 0.5f,
            },
        };

        var clip = new ToonAtlasClip
        {
            Id = assetId,
            Fps = 0,
            Loop = ToonLoopMode.Once,
            Cadence = ToonClipCadence.Effect,
            Frames = [frameId],
        };

        return new BakedAsset(assetId, drawings, clip, scales);
    }

    private static BakedAsset BakeBreezeSparkle(string assetId, int size, int frames)
    {
        var frameIds = new string[frames];
        for (var i = 0; i < frames; i++)
            frameIds[i] = AssetExporter.FrameId(assetId, i);

        var scales = new List<ScaleFrames>(ExportFiles.Scales.Count);
        foreach (var scale in ExportFiles.Scales)
        {
            var px = ToonAtlasScalePolicy.ScaledSize(size, scale);
            var imgs = new List<PngImage>(frames);
            for (var f = 0; f < frames; f++)
            {
                var phase = f / (float)frames;
                var pulse = 0.60f + (0.40f * MathF.Sin(phase * MathF.Tau));
                imgs.Add(RenderSupersampled(px, px, (u, v) => SampleBreezeSparkle(u, v, pulse)));
            }

            scales.Add(new ScaleFrames(scale, imgs));
        }

        var drawings = new List<ToonAtlasDrawing>(frames);
        foreach (var id in frameIds)
        {
            drawings.Add(new ToonAtlasDrawing
            {
                Id = id,
                Width = size,
                Height = size,
                PivotX = size * 0.5f,
                PivotY = size * 0.5f,
            });
        }

        var clip = new ToonAtlasClip
        {
            Id = assetId,
            Fps = 12,
            Loop = ToonLoopMode.Loop,
            Cadence = ToonClipCadence.Effect,
            Frames = frameIds,
        };

        return new BakedAsset(assetId, drawings, clip, scales);
    }

    // ───────────────────────────── Funções SDF cartum (u, v ∈ [-1, 1]) ─────────────────────────────

    private static (float R, float G, float B, float A) RenderEighthNote(float u, float v)
    {
        // Cabeça oval inclinada + haste vertical + bandeirola curva
        var headD = SdRotatedEllipse(u + 0.14f, v - 0.34f, 0.30f, 0.22f, -0.35f);
        var stemD = SdSegment(u, v, 0.08f, 0.28f, 0.08f, -0.58f) - 0.075f;
        var flagD = SdSegment(u, v, 0.08f, -0.58f, 0.52f, -0.26f) - 0.08f;
        var flagTailD = SdSegment(u, v, 0.52f, -0.26f, 0.44f, 0.06f) - 0.06f;
        var d = MathF.Min(MathF.Min(headD, stemD), MathF.Min(flagD, flagTailD));

        return ShadeToonGold(u, v, d, inkThickness: 0.095f);
    }

    private static (float R, float G, float B, float A) RenderBeamedNote(float u, float v)
    {
        var headL = SdRotatedEllipse(u + 0.44f, v - 0.36f, 0.24f, 0.19f, -0.32f);
        var headR = SdRotatedEllipse(u - 0.32f, v - 0.28f, 0.24f, 0.19f, -0.32f);
        var stemL = SdSegment(u, v, -0.26f, 0.30f, -0.26f, -0.48f) - 0.065f;
        var stemR = SdSegment(u, v, 0.50f, 0.22f, 0.50f, -0.58f) - 0.065f;
        var beam = SdSegment(u, v, -0.26f, -0.48f, 0.50f, -0.58f) - 0.09f;
        var d = MathF.Min(MathF.Min(headL, headR), MathF.Min(MathF.Min(stemL, stemR), beam));

        return ShadeToonGold(u, v, d, inkThickness: 0.085f);
    }

    private static (float R, float G, float B, float A) SampleBreezeSparkle(float u, float v, float pulse)
    {
        var r = MathF.Sqrt((u * u) + (v * v));
        var star = (MathF.Abs(u) * MathF.Abs(v)) + (0.28f * r * r);
        var core = MathF.Max(0f, 1f - (star / (0.14f * pulse + 0.04f)));
        var halo = MathF.Max(0f, 1f - (r / (0.85f * pulse + 0.10f)));
        var a = Math.Clamp((core * 0.92f) + (halo * halo * 0.55f), 0f, 1f);
        if (a <= 0.005f)
            return (0f, 0f, 0f, 0f);

        var t = Math.Clamp(core, 0f, 1f);
        return (
            Lerp(GoldMid.R, 1.0f, t),
            Lerp(GoldMid.G, 0.99f, t),
            Lerp(GoldMid.B, 0.88f, t),
            a);
    }

    private static (float R, float G, float B, float A) RenderSeashell(float u, float v)
    {
        // Leque de concha costeira + dobradiça na base
        var fan = SdEllipse(u, v + 0.06f, 0.78f, 0.62f);
        var baseHinge = SdEllipse(u, v - 0.56f, 0.26f, 0.16f);
        var d = MathF.Min(fan, baseHinge);
        const float inkW = 0.095f;
        if (d > inkW)
            return (0f, 0f, 0f, 0f);
        if (d > 0f)
            return (Ink.R, Ink.G, Ink.B, 1f);

        // Estrias radiais quentes saindo da base
        var angle = MathF.Atan2(u, 0.62f - v);
        var stripe = MathF.Abs(MathF.Sin(angle * 7.5f));
        var t = SmoothStep(0.35f, 0.78f, stripe);
        var shade = 1.04f - (0.16f * ((v + 1f) * 0.5f));
        return (
            Math.Clamp(Lerp(ShellCoral.R, ShellCream.R, t) * shade, 0f, 1f),
            Math.Clamp(Lerp(ShellCoral.G, ShellCream.G, t) * shade, 0f, 1f),
            Math.Clamp(Lerp(ShellCoral.B, ShellCream.B, t) * shade, 0f, 1f),
            1f);
    }

    private static (float R, float G, float B, float A) RenderLanternGlow(float u, float v)
    {
        var r = MathF.Sqrt((u * u) + (v * v));
        if (r >= 0.98f)
            return (0f, 0f, 0f, 0f);

        var falloff = 1f - SmoothStep(0.0f, 0.98f, r);
        var a = falloff * falloff;
        var core = 1f - SmoothStep(0.0f, 0.36f, r);
        return (
            Lerp(GoldMid.R, 1.0f, core),
            Lerp(GoldMid.G, 0.98f, core),
            Lerp(GoldMid.B, 0.85f, core),
            a);
    }

    private static (float R, float G, float B, float A) ShadeToonGold(float u, float v, float d, float inkThickness)
    {
        if (d > inkThickness)
            return (0f, 0f, 0f, 0f);
        if (d > 0f)
            return (Ink.R, Ink.G, Ink.B, 1f);

        var light = Math.Clamp(0.65f - (0.35f * v) - (0.20f * u), 0f, 1f);
        return (
            Lerp(GoldMid.R, GoldLight.R, light),
            Lerp(GoldMid.G, GoldLight.G, light),
            Lerp(GoldMid.B, GoldLight.B, light),
            1f);
    }

    private static PngImage RenderSupersampled(int width, int height, Func<float, float, (float R, float G, float B, float A)> sample)
    {
        var image = PngImage.CreateTransparent(width, height);
        const float invSamples = 1f / (Supersample * Supersample);

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                float pr = 0, pg = 0, pb = 0, pa = 0;
                for (var sy = 0; sy < Supersample; sy++)
                {
                    var v = ((((y + ((sy + 0.5f) / Supersample)) / height) * 2f) - 1f);
                    for (var sx = 0; sx < Supersample; sx++)
                    {
                        var u = ((((x + ((sx + 0.5f) / Supersample)) / width) * 2f) - 1f);
                        var (r, g, b, a) = sample(u, v);
                        pr += r * a;
                        pg += g * a;
                        pb += b * a;
                        pa += a;
                    }
                }

                pa *= invSamples;
                if (pa <= 0.002f)
                    continue;

                var invA = 1f / pa;
                image.SetPixel(x, y, new Rgba8(
                    ToByte(pr * invSamples * invA),
                    ToByte(pg * invSamples * invA),
                    ToByte(pb * invSamples * invA),
                    ToByte(pa)));
            }
        }

        return image;
    }

    private static float SdEllipse(float x, float y, float rx, float ry)
    {
        var nx = x / rx;
        var ny = y / ry;
        return (MathF.Sqrt((nx * nx) + (ny * ny)) - 1f) * MathF.Min(rx, ry);
    }

    private static float SdRotatedEllipse(float x, float y, float rx, float ry, float rad)
    {
        var c = MathF.Cos(rad);
        var s = MathF.Sin(rad);
        var lx = (x * c) - (y * s);
        var ly = (x * s) + (y * c);
        return SdEllipse(lx, ly, rx, ry);
    }

    private static float SdSegment(float px, float py, float ax, float ay, float bx, float by)
    {
        var pax = px - ax;
        var pay = py - ay;
        var bax = bx - ax;
        var bay = by - ay;
        var denom = (bax * bax) + (bay * bay);
        var h = denom > 1e-6f ? Math.Clamp(((pax * bax) + (pay * bay)) / denom, 0f, 1f) : 0f;
        var dx = pax - (bax * h);
        var dy = pay - (bay * h);
        return MathF.Sqrt((dx * dx) + (dy * dy));
    }

    private static float Lerp(float a, float b, float t) => a + ((b - a) * t);

    private static float SmoothStep(float e0, float e1, float x)
    {
        var t = Math.Clamp((x - e0) / (e1 - e0), 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    private static byte ToByte(float v) => (byte)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);
}
