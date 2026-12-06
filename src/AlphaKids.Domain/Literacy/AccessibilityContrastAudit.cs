namespace AlphaKids.Domain.Literacy;

/// <summary>
/// WCAG 2.1 / British Dyslexia Association (BDA) Style Guide luminance &amp; contrast evaluator (Etapa 6).
/// Verifies that dyslexia-friendly cream backgrounds (<c>#FBF5E6</c>, <c>#FFFDF7</c>) paired with soft dark text
/// (<c>#2B2B2B</c>) achieve <b>WCAG AAA (&ge; 7.0:1)</b> while avoiding harsh pure black on pure white glare!
/// </summary>
public static class AccessibilityContrastAudit
{
    public const double WcagAaNormalTextMin = 4.5;
    public const double WcagAaaNormalTextMin = 7.0;
    public const double WcagAaLargeTextMin = 3.0;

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

    private static double LinearizeChannel(double c) =>
        c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
}
