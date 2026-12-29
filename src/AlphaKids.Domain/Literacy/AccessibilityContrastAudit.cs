namespace AlphaKids.Domain.Literacy;

/// <summary>Tipos de deficiência de visão de cores (daltonismo) avaliados na certificação TA-24.</summary>
public enum ColorVisionType
{
    Normal = 0,
    Protanopia = 1,
    Deuteranopia = 2,
    Tritanopia = 3,
}

/// <summary>
/// WCAG 2.1 / British Dyslexia Association (BDA) Style Guide luminance, contrast, color-vision (CVD)
/// and photosensitive flash safety evaluator (Etapa 6 / TA-08 / TA-24).
/// Verifies that dyslexia-friendly cream backgrounds (<c>#FBF5E6</c>, <c>#FFFDF7</c>) paired with soft dark text
/// (<c>#2B2B2B</c>) achieve <b>WCAG AAA (&ge; 7.0:1)</b>, syllable/UI color pairs remain distinct under
/// Protanopia/Deuteranopia/Tritanopia, and decorative pulses remain strictly &le; 3 Hz.
/// </summary>
public static class AccessibilityContrastAudit
{
    public const double WcagAaNormalTextMin = 4.5;
    public const double WcagAaaNormalTextMin = 7.0;
    public const double WcagAaLargeTextMin = 3.0;

    /// <summary>Teto rígido de frequência de lampejo luminoso seguro (WCAG 2.3.1 Three Flashes / TA-08).</summary>
    public const double MaxSafeFlashHz = 3.0;

    /// <summary>Computes WCAG 2.1 relative luminance <c>L ∈ [0, 1]</c> for an 8-bit sRGB color.</summary>
    public static double RelativeLuminance(byte r, byte g, byte b)
    {
        var rl = LinearizeChannel(r / 255.0);
        var gl = LinearizeChannel(g / 255.0);
        var bl = LinearizeChannel(b / 255.0);
        return (0.2126 * rl) + (0.7152 * gl) + (0.0722 * bl);
    }

    /// <summary>Computes WCAG 2.1 contrast ratio in <c>[1.0, 21.0]</c> between two 24-bit RGB hex colors.</summary>
    public static double ContrastRatio(uint rgbHexA, uint rgbHexB)
    {
        var l1 = RelativeLuminance((byte)((rgbHexA >> 16) & 0xFF), (byte)((rgbHexA >> 8) & 0xFF), (byte)(rgbHexA & 0xFF));
        var l2 = RelativeLuminance((byte)((rgbHexB >> 16) & 0xFF), (byte)((rgbHexB >> 8) & 0xFF), (byte)(rgbHexB & 0xFF));
        var lighter = Math.Max(l1, l2);
        var darker = Math.Min(l1, l2);
        return (lighter + 0.05) / (darker + 0.05);
    }

    /// <summary>Returns true if a background avoids pure harsh white (#FFFFFF) per BDA dyslexia visual-stress guidelines.</summary>
    public static bool IsDyslexiaSoftBackground(uint bgRgbHex) => bgRgbHex != 0xFFFFFFu;

    /// <summary>Converte velocidade angular <c>ω</c> (rad/s em <c>sin(ω·t)</c>) em frequência (Hz).</summary>
    public static double AngularSpeedToHz(double radPerSec) => Math.Abs(radPerSec) / (2.0 * Math.PI);

    /// <summary>Converte velocidade angular <c>ω</c> (rad/s em <c>|sin(ω·t)|</c> ou <c>sin²(ω·t)</c>) em frequência retificada (Hz).</summary>
    public static double RectifiedAngularSpeedToHz(double radPerSec) => Math.Abs(radPerSec) / Math.PI;

    /// <summary>Verdadeiro quando a frequência respeita o teto fotossensível WCAG 2.3.1 (&le; 3,0 Hz).</summary>
    public static bool IsPhotosensitiveSafeHz(double hz) => double.IsFinite(hz) && hz >= 0.0 && hz <= MaxSafeFlashHz;

    /// <summary>
    /// Simula percepção de cor em RGB linear usando matrizes de Machado, Oliveira &amp; Fernandes (2009)
    /// (severidade 1,0) para <see cref="ColorVisionType.Protanopia"/>,
    /// <see cref="ColorVisionType.Deuteranopia"/> e <see cref="ColorVisionType.Tritanopia"/>.
    /// </summary>
    public static uint SimulateCvd(uint rgbHex, ColorVisionType cvd)
    {
        if (cvd == ColorVisionType.Normal)
            return rgbHex & 0xFFFFFFu;

        var r = LinearizeChannel(((rgbHex >> 16) & 0xFF) / 255.0);
        var g = LinearizeChannel(((rgbHex >> 8) & 0xFF) / 255.0);
        var b = LinearizeChannel((rgbHex & 0xFF) / 255.0);

        double sr, sg, sb;
        switch (cvd)
        {
            case ColorVisionType.Protanopia:
                sr = (0.152286 * r) + (1.052583 * g) - (0.204868 * b);
                sg = (0.114503 * r) + (0.786281 * g) + (0.099216 * b);
                sb = (-0.003882 * r) - (0.048116 * g) + (1.051998 * b);
                break;
            case ColorVisionType.Deuteranopia:
                sr = (0.367322 * r) + (0.860646 * g) - (0.227968 * b);
                sg = (0.280085 * r) + (0.672501 * g) + (0.047413 * b);
                sb = (-0.011820 * r) + (0.042940 * g) + (0.968881 * b);
                break;
            case ColorVisionType.Tritanopia:
                sr = (1.255528 * r) - (0.076749 * g) - (0.178779 * b);
                sg = (-0.078411 * r) + (0.930809 * g) + (0.147602 * b);
                sb = (0.004733 * r) + (0.691367 * g) + (0.303900 * b);
                break;
            default:
                sr = r;
                sg = g;
                sb = b;
                break;
        }

        var r8 = DelinearizeToByte(sr);
        var g8 = DelinearizeToByte(sg);
        var b8 = DelinearizeToByte(sb);
        return ((uint)r8 << 16) | ((uint)g8 << 8) | b8;
    }

    /// <summary>Distância perceptual ponderada (redmean, escala 0..765) entre duas cores sRGB de 24 bits.</summary>
    public static double PerceptualColorDistance(uint rgbHexA, uint rgbHexB)
    {
        double r1 = (rgbHexA >> 16) & 0xFF, g1 = (rgbHexA >> 8) & 0xFF, b1 = rgbHexA & 0xFF;
        double r2 = (rgbHexB >> 16) & 0xFF, g2 = (rgbHexB >> 8) & 0xFF, b2 = rgbHexB & 0xFF;
        var rMean = 0.5 * (r1 + r2);
        var dr = r1 - r2;
        var dg = g1 - g2;
        var db = b1 - b2;
        return Math.Sqrt((((512.0 + rMean) * dr * dr) / 256.0) + (4.0 * dg * dg) + (((767.0 - rMean) * db * db) / 256.0));
    }

    /// <summary>Menor distância perceptual encontrada entre todas as simulações (Normal, Protanopia, Deuteranopia, Tritanopia).</summary>
    public static double MinCvdDistance(uint rgbHexA, uint rgbHexB)
    {
        var min = PerceptualColorDistance(rgbHexA, rgbHexB);
        min = Math.Min(min, PerceptualColorDistance(SimulateCvd(rgbHexA, ColorVisionType.Protanopia), SimulateCvd(rgbHexB, ColorVisionType.Protanopia)));
        min = Math.Min(min, PerceptualColorDistance(SimulateCvd(rgbHexA, ColorVisionType.Deuteranopia), SimulateCvd(rgbHexB, ColorVisionType.Deuteranopia)));
        min = Math.Min(min, PerceptualColorDistance(SimulateCvd(rgbHexA, ColorVisionType.Tritanopia), SimulateCvd(rgbHexB, ColorVisionType.Tritanopia)));
        return min;
    }

    private static double LinearizeChannel(double c) =>
        c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

    private static byte DelinearizeToByte(double linear)
    {
        var clamped = Math.Clamp(linear, 0.0, 1.0);
        var srgb = clamped <= 0.0031308 ? clamped * 12.92 : (1.055 * Math.Pow(clamped, 1.0 / 2.4)) - 0.055;
        return (byte)Math.Clamp(Math.Round(srgb * 255.0), 0.0, 255.0);
    }
}
