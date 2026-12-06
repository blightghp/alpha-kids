using System.Numerics;

namespace AlphaKids.Domain.Simulation;

/// <summary>Color-vision deficiency simulation modes inspired by <c>colord</c> (Viénot et al. 1999 / Brettel 1997).</summary>
public enum ColorVisionMode
{
    Normal = 0,
    Protanopia = 1,
    Deuteranopia = 2,
    Tritanopia = 3,
}

/// <summary>Immutable sRGB 8-bit color value in pure Domain (zero Raylib dependency).</summary>
public readonly record struct SrgbColor(byte R, byte G, byte B)
{
    public static SrgbColor FromHex(uint rgb) =>
        new((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF));

    public Vector3 ToNormalized() => new(R / 255f, G / 255f, B / 255f);

    public string ToHexString() => $"#{R:X2}{G:X2}{B:X2}";
}

/// <summary>Named swatch in the official <b>Paleta Gouache Pindorama Sonora</b> (Doc 04 &amp; Doc 09).</summary>
public sealed record PaletteSwatch(string Id, string Label, string Role, SrgbColor Color);

/// <summary>
/// Official color palette for <b>As Ilhas de Pindorama Sonora</b> (ADR-0012 / Doc 09) designed for:
/// <list type="bullet">
///   <item><b>Zone A Reading Calmness (BDA / WCAG AAA ≥ 7:1):</b> warm cream paper <c>#FBF5E6</c> with deep ink <c>#1E2436</c>.</item>
///   <item><b>Walkable vs. Parallax Readability:</b> distinct luminance and hue separation preserved across Protanopia, Deuteranopia, and Tritanopia.</item>
///   <item><b>Warm Gouache Ink Outlines:</b> deep sepia/indigo ink (<c>#2A2238</c> / <c>#2E241C</c>), never harsh pure black <c>#000000</c>.</item>
/// </list>
/// </summary>
public static class PindoramaPalette
{
    // Zone A — Dyslexia-Friendly Reading Canvas (WCAG AAA)
    public static readonly SrgbColor ZoneACream = SrgbColor.FromHex(0xFBF5E6);
    public static readonly SrgbColor ZoneACardSurface = SrgbColor.FromHex(0xFFFDF7);
    public static readonly SrgbColor ZoneAInkPrimary = SrgbColor.FromHex(0x1E2436);
    public static readonly SrgbColor ZoneAInkSecondary = SrgbColor.FromHex(0x3D465E);

    // Warm Gouache Cartoon Ink Outlines (never pure #000000)
    public static readonly SrgbColor InkCoastalIndigo = SrgbColor.FromHex(0x2A2238);
    public static readonly SrgbColor InkWarmSepia = SrgbColor.FromHex(0x2E241C);

    // Tropical Gouache World Swatches
    public static readonly SrgbColor AraraBlue = SrgbColor.FromHex(0x1E7CE8);
    public static readonly SrgbColor AraraGold = SrgbColor.FromHex(0xFFC733);
    public static readonly SrgbColor PraiaSand = SrgbColor.FromHex(0xF5D99B);
    public static readonly SrgbColor PraiaCliff = SrgbColor.FromHex(0xDF7A44);
    public static readonly SrgbColor LagoonTurquoise = SrgbColor.FromHex(0x2BC4C4);
    public static readonly SrgbColor DeepAtlantic = SrgbColor.FromHex(0x145E8A);
    public static readonly SrgbColor LighthouseRed = SrgbColor.FromHex(0xD94336);
    public static readonly SrgbColor LighthouseWhite = SrgbColor.FromHex(0xFFF6E8);
    public static readonly SrgbColor PalmLeafGreen = SrgbColor.FromHex(0x3CA357);
    public static readonly SrgbColor AmazonEmerald = SrgbColor.FromHex(0x1E7B48);
    public static readonly SrgbColor ArraialSunset = SrgbColor.FromHex(0xF28430);
    public static readonly SrgbColor BotoPink = SrgbColor.FromHex(0xF07BA4);
    public static readonly SrgbColor IpeYellow = SrgbColor.FromHex(0xF7C927);
    public static readonly SrgbColor FolcloreVelvet = SrgbColor.FromHex(0x3B2F63);

    // Platformer / 2.5D Layer Swatches (v4.0 readiness)
    public static readonly SrgbColor WalkableTopHighlight = SrgbColor.FromHex(0xFFF3C4);
    public static readonly SrgbColor ParallaxSkySoft = SrgbColor.FromHex(0xB8E2F4);
    public static readonly SrgbColor ParallaxDistantHill = SrgbColor.FromHex(0x8BBAD0);
    public static readonly SrgbColor BorraoCinzentoMist = SrgbColor.FromHex(0x8D95A2);
    public static readonly SrgbColor HazardSpikyViolet = SrgbColor.FromHex(0x6D2382);

    public static readonly IReadOnlyList<PaletteSwatch> CanonicalSwatches =
    [
        new("zone_a_cream", "Papel Creme BDA", "Zona A (Fundo)", ZoneACream),
        new("zone_a_ink", "Tinta Leitura AAA", "Zona A (Texto)", ZoneAInkPrimary),
        new("ink_outline", "Tinta Contorno", "Contorno Toon", InkCoastalIndigo),
        new("arara_blue", "Azul Arara (Lalá)", "Herói", AraraBlue),
        new("arara_gold", "Ouro Paçoca / Sol", "Herói / Destaque", AraraGold),
        new("praia_sand", "Areia Dourada", "Ilha 1 (Pisável)", PraiaSand),
        new("lighthouse_red", "Vermelho Farol", "Ilha 1 (Marco)", LighthouseRed),
        new("lagoon_turq", "Turquesa Restinga", "Mar Raso", LagoonTurquoise),
        new("palm_green", "Verde Coqueiro", "Vegetação", PalmLeafGreen),
        new("amazon_emerald", "Esmeralda Samaúma", "Ilha 2", AmazonEmerald),
        new("arraial_sunset", "Laranja São João", "Ilha 3", ArraialSunset),
        new("boto_pink", "Rosa Pipoca", "Ilha 4", BotoPink),
        new("folclore_velvet", "Veludo Vaga-Lume", "Ilha 5", FolcloreVelvet),
        new("borrao_gray", "Borrão Cinzento", "Antagonista (Suave)", BorraoCinzentoMist),
        new("parallax_hill", "Horizonte Paralaxe", "Camada 0 (-35% sat)", ParallaxDistantHill),
        new("hazard_violet", "Perigo Pontiagudo", "Dano (+Forma+Som)", HazardSpikyViolet),
    ];
}

/// <summary>
/// Deterministic WCAG 2.2 contrast &amp; colorblindness (Protanopia / Deuteranopia / Tritanopia) verifier
/// inspired by <c>colord</c> (Doc 02 §3, Doc 04 §1.2, Doc 09 §2). Runs headless in CI and live in the Style Guide scene.
/// </summary>
public static class ColorAccessibilityAudit
{
    public const double WcagAaNormalText = 4.5;
    public const double WcagAaaNormalText = 7.0;

    /// <summary>Computes WCAG 2.2 relative luminance in [0, 1] from an sRGB color.</summary>
    public static double RelativeLuminance(SrgbColor c)
    {
        var r = SrgbToLinear(c.R / 255.0);
        var g = SrgbToLinear(c.G / 255.0);
        var b = SrgbToLinear(c.B / 255.0);
        return (0.2126 * r) + (0.7152 * g) + (0.0722 * b);
    }

    /// <summary>Computes exact WCAG 2.2 contrast ratio in [1, 21] between two sRGB colors.</summary>
    public static double ContrastRatio(SrgbColor a, SrgbColor b)
    {
        var l1 = RelativeLuminance(a);
        var l2 = RelativeLuminance(b);
        var hi = Math.Max(l1, l2);
        var lo = Math.Min(l1, l2);
        return (hi + 0.05) / (lo + 0.05);
    }

    /// <summary>
    /// Simulates dichromatic color vision (Protanopia / Deuteranopia / Tritanopia) in linear-RGB LMS space
    /// (Viénot, Brettel &amp; Mollon 1999 matrices).
    /// </summary>
    public static SrgbColor Simulate(SrgbColor c, ColorVisionMode mode)
    {
        if (mode == ColorVisionMode.Normal)
            return c;

        var r = SrgbToLinear(c.R / 255.0);
        var g = SrgbToLinear(c.G / 255.0);
        var b = SrgbToLinear(c.B / 255.0);

        // Linear sRGB -> LMS (Hunt-Pointer-Estevez D65)
        var l = (0.31399022 * r) + (0.63951294 * g) + (0.04649755 * b);
        var m = (0.15537241 * r) + (0.75789446 * g) + (0.08670142 * b);
        var s = (0.01775239 * r) + (0.10944209 * g) + (0.87256922 * b);

        double sl = l, sm = m, ss = s;
        switch (mode)
        {
            case ColorVisionMode.Protanopia:
                sl = (1.05118294 * m) - (0.05116099 * s);
                break;
            case ColorVisionMode.Deuteranopia:
                sm = (0.9513092 * l) + (0.04866992 * s);
                break;
            case ColorVisionMode.Tritanopia:
                ss = (-0.86744736 * l) + (1.86727089 * m);
                break;
        }

        // LMS -> Linear sRGB
        var rr = (5.47221206 * sl) - (4.6419601 * sm) + (0.16963708 * ss);
        var gg = (-1.1252419 * sl) + (2.29317094 * sm) - (0.1678952 * ss);
        var bb = (0.02980165 * sl) - (0.19318073 * sm) + (1.16364789 * ss);

        return new SrgbColor(
            LinearToSrgbByte(rr),
            LinearToSrgbByte(gg),
            LinearToSrgbByte(bb));
    }

    /// <summary>Computes perceptually weighted sRGB distance (redmean metric, 0..765) for accessibility separation checks.</summary>
    public static double PerceptualDistance(SrgbColor a, SrgbColor b)
    {
        var rMean = (a.R + b.R) * 0.5;
        var dr = a.R - b.R;
        var dg = a.G - b.G;
        var db = a.B - b.B;
        return Math.Sqrt(
            ((2.0 + (rMean / 256.0)) * dr * dr)
            + (4.0 * dg * dg)
            + ((2.0 + ((255.0 - rMean) / 256.0)) * db * db));
    }

    /// <summary>Minimum perceptual separation between two colors across Normal, Protanopia, Deuteranopia, and Tritanopia.</summary>
    public static double MinimumSeparationAcrossVisionModes(SrgbColor a, SrgbColor b)
    {
        var min = double.MaxValue;
        foreach (var mode in Enum.GetValues<ColorVisionMode>())
        {
            var d = PerceptualDistance(Simulate(a, mode), Simulate(b, mode));
            if (d < min) min = d;
        }

        return min;
    }

    private static double SrgbToLinear(double v) =>
        v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);

    private static byte LinearToSrgbByte(double v)
    {
        var clamped = Math.Clamp(v, 0.0, 1.0);
        var srgb = clamped <= 0.0031308 ? clamped * 12.92 : (1.055 * Math.Pow(clamped, 1.0 / 2.4)) - 0.055;
        return (byte)Math.Clamp((int)Math.Round(srgb * 255.0), 0, 255);
    }
}
