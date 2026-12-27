using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// Colour palette. Dyslexia-friendly: cream background, dark gray text (never pure black on pure white).
/// </summary>
public static class Theme
{
    public static readonly Color Background = Hex(0xFBF5E6);
    public static readonly Color Panel = Hex(0xFFFDF7);
    public static readonly Color Text = Hex(0x2B2B2B);
    public static readonly Color TextSoft = Hex(0x6B6B6B);
    public static readonly Color Shadow = new(40, 30, 20, 50);

    /// <summary>Arara-azul cobalt — primary brand colour.</summary>
    public static readonly Color Primary = Hex(0x1E6FD9);
    public static readonly Color PrimaryDark = Hex(0x1553A6);
    public static readonly Color Yellow = Hex(0xFFC93C);
    public static readonly Color Orange = Hex(0xFF8C42);
    public static readonly Color Red = Hex(0xE5484D);
    public static readonly Color Pink = Hex(0xFF6FA5);
    public static readonly Color Purple = Hex(0x8E6CEF);
    public static readonly Color Green = Hex(0x3DBE6B);
    public static readonly Color GreenDark = Hex(0x2A9A52);
    public static readonly Color Sky = Hex(0x8FD3FE);
    public static readonly Color Sea = Hex(0x2EC4B6);
    public static readonly Color Sand = Hex(0xF4D9A0);
    public static readonly Color Forest = Hex(0x2E8B57);
    public static readonly Color Wood = Hex(0x9C6B3C);
    public static readonly Color Gray = Hex(0xB8B2A7);

    /// <summary>Alternating syllable colours (PEDAGOGY §6 — WCAG AA &gt;= 4.50:1 on #FBF5E6 Zona A &amp; #FFFDF7 panels).</summary>
    public static readonly Color SyllableA = Hex(0x1A66CC);
    public static readonly Color SyllableB = Hex(0xC62828);

    /// <summary>Feedback colours.</summary>
    public static readonly Color Correct = Hex(0x3DBE6B);
    public static readonly Color Hint = Hex(0xFFC93C);

    /// <summary>A cheerful set for option cards/balloons.</summary>
    public static readonly Color[] Playful =
    [
        Hex(0xFF6FA5), Hex(0xFFC93C), Hex(0x3DBE6B), Hex(0x8E6CEF), Hex(0xFF8C42), Hex(0x2EC4B6), Hex(0x1E6FD9),
    ];

    public static Color Hex(uint rgb, byte alpha = 255) =>
        new((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF), alpha);

    public static Color WithAlpha(this Color c, float alpha) =>
        new(c.R, c.G, c.B, (byte)Math.Clamp(alpha * 255f, 0, 255));

    public static Color Lerp(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0, 1);
        return new Color(
            (byte)(a.R + ((b.R - a.R) * t)),
            (byte)(a.G + ((b.G - a.G) * t)),
            (byte)(a.B + ((b.B - a.B) * t)),
            (byte)(a.A + ((b.A - a.A) * t)));
    }

    public static Color Darken(this Color c, float amount) => Lerp(c, new Color(0, 0, 0, (int)c.A), amount);

    public static Color Lighten(this Color c, float amount) => Lerp(c, new Color(255, 255, 255, (int)c.A), amount);
}
