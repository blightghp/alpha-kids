using System.Globalization;
using System.Numerics;
using AlphaKids.Domain.Progress;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// Dyslexia-friendly text rendering helpers (Lexend font, +8% letter spacing, optional syllable colouring,
/// automatic pt-BR letter-case conversion for reading targets).
/// </summary>
public static class Text
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Active letter-case preference for reading targets (uppercase "letra bastão" by default).</summary>
    public static LetterCase Case { get; set; } = LetterCase.Upper;

    /// <summary>Educator override: always draw syllables in alternating colours.</summary>
    public static bool AlwaysColorSyllables { get; set; }

    /// <summary>Extra letter spacing (+8% of font size, PEDAGOGY §6).</summary>
    public static float SpacingFor(float size) => size * 0.08f;

    /// <summary>Formats a reading target (letter, syllable, word, sentence) respecting <see cref="Case"/>.</summary>
    public static string FormatReading(string text) =>
        Case == LetterCase.Lower ? text.ToLower(PtBr) : text.ToUpper(PtBr);

    public static Vector2 Measure(string text, float size, bool bold = false)
    {
        var font = bold ? Fonts.Bold : Fonts.Regular;
        return Raylib.MeasureTextEx(font, text, size, SpacingFor(size));
    }

    public static void Draw(string text, Vector2 position, float size, Color color, bool bold = false)
    {
        var font = bold ? Fonts.Bold : Fonts.Regular;
        Raylib.DrawTextEx(font, text, position, size, SpacingFor(size), color);
    }

    public static void Draw(string text, float x, float y, float size, Color color, bool bold = false) =>
        Draw(text, new Vector2(x, y), size, color, bold);

    /// <summary>Draws text centered horizontally and vertically around <paramref name="center"/>.</summary>
    public static void DrawCentered(string text, Vector2 center, float size, Color color, bool bold = false)
    {
        var m = Measure(text, size, bold);
        Draw(text, new Vector2(center.X - (m.X / 2f), center.Y - (m.Y / 2f)), size, color, bold);
    }

    public static void DrawCentered(string text, float cx, float cy, float size, Color color, bool bold = false) =>
        DrawCentered(text, new Vector2(cx, cy), size, color, bold);

    /// <summary>Draws text centered inside <paramref name="rect"/>.</summary>
    public static void DrawInRect(string text, Rectangle rect, float size, Color color, bool bold = false)
    {
        var center = new Vector2(rect.X + (rect.Width / 2f), rect.Y + (rect.Height / 2f));
        DrawCentered(text, center, size, color, bold);
    }

    /// <summary>Draws text with a soft drop shadow for legibility over colourful backgrounds.</summary>
    public static void DrawShadowed(string text, Vector2 center, float size, Color color, bool bold = false, float offset = 2.5f)
    {
        DrawCentered(text, center + new Vector2(0, offset), size, new Color(30, 25, 20, 90), bold);
        DrawCentered(text, center, size, color, bold);
    }

    /// <summary>
    /// Draws a word with its syllables in alternating colours (blue/red) when <paramref name="colorSyllables"/>
    /// or <see cref="AlwaysColorSyllables"/> is true; otherwise draws in <paramref name="normalColor"/>.
    /// Automatically applies <see cref="FormatReading"/>.
    /// </summary>
    public static void DrawSyllablesCentered(
        IReadOnlyList<string> syllables,
        Vector2 center,
        float size,
        bool colorSyllables,
        Color normalColor,
        bool bold = true)
    {
        if (syllables.Count == 0) return;

        var formatted = syllables.Select(FormatReading).ToArray();
        var useColors = colorSyllables || AlwaysColorSyllables;
        if (!useColors)
        {
            DrawCentered(string.Concat(formatted), center, size, normalColor, bold);
            return;
        }

        var font = bold ? Fonts.Bold : Fonts.Regular;
        var spacing = SpacingFor(size);
        var gap = size * 0.14f; // subtle visual breathing room between syllables
        var widths = formatted.Select(s => Raylib.MeasureTextEx(font, s, size, spacing).X).ToArray();
        var totalWidth = widths.Sum() + (gap * Math.Max(0, formatted.Length - 1));
        var x = center.X - (totalWidth / 2f);
        var y = center.Y - (size / 2f);

        for (var i = 0; i < formatted.Length; i++)
        {
            var col = i % 2 == 0 ? Theme.SyllableA : Theme.SyllableB;
            Raylib.DrawTextEx(font, formatted[i], new Vector2(x, y), size, spacing, col);
            x += widths[i] + gap;
        }
    }

    /// <summary>Word-wraps text left-aligned (never justified — PEDAGOGY §6) and returns total height drawn.</summary>
    public static float DrawWrapped(
        string text,
        Vector2 topLeft,
        float maxWidth,
        float size,
        Color color,
        bool bold = false,
        float lineSpacing = 1.32f,
        bool centerLines = false)
    {
        var lines = WrapLines(text, maxWidth, size, bold);
        var step = size * lineSpacing;
        var y = topLeft.Y;
        foreach (var line in lines)
        {
            if (centerLines)
            {
                var m = Measure(line, size, bold);
                Draw(line, new Vector2(topLeft.X + ((maxWidth - m.X) / 2f), y), size, color, bold);
            }
            else
            {
                Draw(line, new Vector2(topLeft.X, y), size, color, bold);
            }

            y += step;
        }

        return lines.Count * step;
    }

    public static List<string> WrapLines(string text, float maxWidth, float size, bool bold = false)
    {
        var lines = new List<string>();
        foreach (var paragraph in text.Split('\n'))
        {
            var words = paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0)
            {
                lines.Add("");
                continue;
            }

            var current = words[0];
            for (var i = 1; i < words.Length; i++)
            {
                var candidate = $"{current} {words[i]}";
                if (Measure(candidate, size, bold).X <= maxWidth)
                {
                    current = candidate;
                }
                else
                {
                    lines.Add(current);
                    current = words[i];
                }
            }

            lines.Add(current);
        }

        return lines;
    }
}
