using System.Collections.Concurrent;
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
    public static string FormatReading(string text)
    {
        // Guarda o resultado: converter a cada quadro criava uma string nova sempre que a caixa mudava o texto
        var lower = Case == LetterCase.Lower;
        var cache = lower ? LowerReadingCache : UpperReadingCache;
        if (cache.TryGetValue(text, out var formatted))
            return formatted;

        formatted = lower ? text.ToLower(PtBr) : text.ToUpper(PtBr);
        if (cache.Count >= ReadingCacheCapacity)
            cache.Clear();
        cache[text] = formatted;
        return formatted;
    }

    private const int ReadingCacheCapacity = 1024;
    private static readonly ConcurrentDictionary<string, string> UpperReadingCache = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, string> LowerReadingCache = new(StringComparer.Ordinal);

    /// <summary>True when <paramref name="text"/> contains Unicode arrow glyphs rendered via inline vector fallback when absent from Lexend TTF.</summary>
    internal static bool ContainsInlineArrow(string? text) =>
        !string.IsNullOrEmpty(text) && (text.Contains('→') || text.Contains('←'));

    public static Vector2 Measure(string text, float size, bool bold = false)
    {
        var font = bold ? Fonts.Bold : Fonts.Regular;
        var spacing = SpacingFor(size);
        if (!ContainsInlineArrow(text))
            return Raylib.MeasureTextEx(font, text, size, spacing);

        var arrowW = size * 0.72f;
        var totalW = 0f;
        var maxH = size;
        var segStart = 0;
        for (var i = 0; i <= text.Length; i++)
        {
            var isArrow = i < text.Length && text[i] is '→' or '←';
            if (isArrow || i == text.Length)
            {
                if (i > segStart)
                {
                    var seg = Raylib.MeasureTextEx(font, text[segStart..i], size, spacing);
                    totalW += seg.X;
                    if (seg.Y > maxH) maxH = seg.Y;
                }

                if (isArrow)
                    totalW += arrowW + spacing;

                segStart = i + 1;
            }
        }

        return new Vector2(totalW, maxH);
    }

    public static void Draw(string text, Vector2 position, float size, Color color, bool bold = false)
    {
        // Os desenhos de texto são no-op sem janela (testes): sem fonte na GPU a chamada nativa derrubaria o processo
        if (!Raylib.IsWindowReady())
            return;

        var font = bold ? Fonts.Bold : Fonts.Regular;
        var spacing = SpacingFor(size);
        if (!ContainsInlineArrow(text))
        {
            Raylib.DrawTextEx(font, text, position, size, spacing, color);
            return;
        }

        var arrowW = size * 0.72f;
        var x = position.X;
        var segStart = 0;
        for (var i = 0; i <= text.Length; i++)
        {
            var isArrow = i < text.Length && text[i] is '→' or '←';
            if (isArrow || i == text.Length)
            {
                if (i > segStart)
                {
                    var slice = text[segStart..i];
                    Raylib.DrawTextEx(font, slice, new Vector2(x, position.Y), size, spacing, color);
                    x += Raylib.MeasureTextEx(font, slice, size, spacing).X;
                }

                if (isArrow)
                {
                    DrawInlineArrowGlyph(new Vector2(x, position.Y), arrowW, size, color, pointsRight: text[i] == '→');
                    x += arrowW + spacing;
                }

                segStart = i + 1;
            }
        }
    }

    private static void DrawInlineArrowGlyph(Vector2 origin, float width, float size, Color color, bool pointsRight)
    {
        var cy = origin.Y + (size * 0.50f);
        var pad = width * 0.14f;
        var left = origin.X + pad;
        var right = origin.X + width - pad;
        var thick = Math.Clamp(size * 0.095f, 1.5f, 4.5f);
        var head = size * 0.20f;

        Raylib.DrawLineEx(new Vector2(left, cy), new Vector2(right, cy), thick, color);
        if (pointsRight)
        {
            var tip = new Vector2(right, cy);
            Raylib.DrawLineEx(tip, new Vector2(right - head, cy - head), thick, color);
            Raylib.DrawLineEx(tip, new Vector2(right - head, cy + head), thick, color);
        }
        else
        {
            var tip = new Vector2(left, cy);
            Raylib.DrawLineEx(tip, new Vector2(left + head, cy - head), thick, color);
            Raylib.DrawLineEx(tip, new Vector2(left + head, cy + head), thick, color);
        }
    }

    public static void Draw(string text, float x, float y, float size, Color color, bool bold = false) =>
        Draw(text, new Vector2(x, y), size, color, bold);

    /// <summary>Draws text centered horizontally and vertically around <paramref name="center"/>.</summary>
    public static void DrawCentered(string text, Vector2 center, float size, Color color, bool bold = false)
    {
        if (!Raylib.IsWindowReady())
            return;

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

    /// <summary>Palavra entalhada numa tábua: brilho claro logo abaixo e tinta escura, girada com a placa.</summary>
    public static void DrawCarved(string text, Vector2 center, float size, float rotationDeg = 0f)
    {
        // Sem janela não há fonte na GPU (testes): desenhar derrubaria o processo
        if (!Raylib.IsWindowReady())
            return;

        var font = Fonts.Bold;
        var spacing = SpacingFor(size);
        var origin = Raylib.MeasureTextEx(font, text, size, spacing) * 0.5f;
        var light = center + Vector2.Transform(new Vector2(0f, size * 0.07f), Matrix3x2.CreateRotation(rotationDeg * MathF.PI / 180f));
        Raylib.DrawTextPro(font, text, light, origin, rotationDeg, size, spacing, new Color(255, 232, 186, 190));
        Raylib.DrawTextPro(font, text, center, origin, rotationDeg, size, spacing, new Color(84, 45, 20, 255));
    }

    /// <summary>Draws playful rounded display typography (Fredoka) for logos, banners and world headings.</summary>
    public static void DrawDisplayCentered(string text, Vector2 center, float size, Color color, bool extraBold = true)
    {
        if (!Raylib.IsWindowReady())
            return;

        var font = extraBold ? Fonts.Display : Fonts.DisplaySemi;
        var spacing = size * 0.04f;
        var m = Raylib.MeasureTextEx(font, text, size, spacing);
        Raylib.DrawTextEx(font, text, new Vector2(center.X - (m.X * 0.5f), center.Y - (m.Y * 0.5f)), size, spacing, color);
    }

    /// <summary>Draws a single rotated 3D sticker letter with thick crisp outline and drop extrusion (storybook title art).</summary>
    public static void DrawStickerGlyph(
        string glyph,
        Vector2 center,
        float size,
        float rotationDeg,
        Color fill,
        Color outline,
        Color extrusion,
        float outlinePx = 6f,
        float extrudePx = 7f)
    {
        if (!Raylib.IsWindowReady())
            return;

        var font = Fonts.Display;
        var spacing = size * 0.02f;
        var m = Raylib.MeasureTextEx(font, glyph, size, spacing);
        var origin = new Vector2(m.X * 0.5f, m.Y * 0.5f);

        // 1. Deep 3D extrusion below the sticker
        for (var step = extrudePx; step >= 1f; step -= 1.5f)
        {
            Raylib.DrawTextPro(
                font,
                glyph,
                center + new Vector2(0f, step + (outlinePx * 0.35f)),
                origin,
                rotationDeg,
                size,
                spacing,
                extrusion);
        }

        // 2. Crisp thick 12-sample sticker outline
        const int samples = 12;
        for (var i = 0; i < samples; i++)
        {
            var a = i * (2f * MathF.PI / samples);
            var off = new Vector2(MathF.Cos(a) * outlinePx, MathF.Sin(a) * outlinePx);
            Raylib.DrawTextPro(font, glyph, center + off, origin, rotationDeg, size, spacing, outline);
        }

        // 3. Vibrant main letter face
        Raylib.DrawTextPro(font, glyph, center, origin, rotationDeg, size, spacing, fill);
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
        if (syllables.Count == 0 || !Raylib.IsWindowReady()) return;

        var useColors = colorSyllables || AlwaysColorSyllables;
        var font = bold ? Fonts.Bold : Fonts.Regular;
        var spacing = SpacingFor(size);
        // Sem cores, o espaço entre sílabas é o mesmo entre letras: o resultado é a palavra inteira
        var gap = useColors ? size * 0.14f : spacing;
        var count = syllables.Count;
        Span<float> widths = count <= 32 ? stackalloc float[count] : new float[count];
        var totalWidth = gap * (count - 1);
        for (var i = 0; i < count; i++)
        {
            widths[i] = Raylib.MeasureTextEx(font, FormatReading(syllables[i]), size, spacing).X;
            totalWidth += widths[i];
        }

        var x = center.X - (totalWidth / 2f);
        var y = center.Y - (size / 2f);
        for (var i = 0; i < count; i++)
        {
            var col = !useColors ? normalColor : i % 2 == 0 ? Theme.SyllableA : Theme.SyllableB;
            Raylib.DrawTextEx(font, FormatReading(syllables[i]), new Vector2(x, y), size, spacing, col);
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
        if (!Raylib.IsWindowReady())
            return 0f;

        var lines = WrapLines(text, maxWidth, size, bold);
        var step = size * lineSpacing;
        var y = topLeft.Y;
        // for, e não foreach: percorrer a interface criaria um enumerador a cada quadro
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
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

    public static IReadOnlyList<string> WrapLines(string text, float maxWidth, float size, bool bold = false)
    {
        // A quebra mede e concatena palavra a palavra: o resultado fica guardado para não refazer a cada quadro
        var key = (text, maxWidth, size, bold, (bold ? Fonts.Bold : Fonts.Regular).Texture.Id);
        if (WrapCache.TryGetValue(key, out var cached))
            return cached;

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

        if (WrapCache.Count >= ReadingCacheCapacity)
            WrapCache.Clear();
        return WrapCache[key] = [.. lines];
    }

    private static readonly ConcurrentDictionary<(string Text, float Width, float Size, bool Bold, uint Font), string[]> WrapCache = new();
}
