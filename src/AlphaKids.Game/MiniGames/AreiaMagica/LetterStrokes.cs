using System.Globalization;
using System.Numerics;
using System.Text;
using Raylib_cs;

namespace AlphaKids.Game.MiniGames.AreiaMagica;

/// <summary>
/// Normalized [0..1, 0..1] polyline stroke definitions for all 26 uppercase Portuguese alphabet letters A–Z,
/// following standard Brazilian school stroke direction (top-to-bottom, left-to-right; 1–3 strokes per letter).
/// </summary>
public static class LetterStrokes
{
    public static readonly IReadOnlyList<char> AllLetters =
        "ABCDEFGHIJKLMNOPQRSTUVWXYZ".ToCharArray();

    private static readonly Dictionary<char, IReadOnlyList<IReadOnlyList<Vector2>>> Definitions = BuildAll();

    /// <summary>Extracts the normalized uppercase A–Z letter from a prompt string (strips accents, falls back to 'A').</summary>
    public static char NormalizeLetter(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return 'A';

        var decomposed = text.Trim().Normalize(NormalizationForm.FormD);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
                continue;

            var upper = char.ToUpperInvariant(ch);
            if (upper is >= 'A' and <= 'Z')
                return upper;
        }

        return 'A';
    }

    /// <summary>Returns the ordered strokes for an uppercase letter A–Z (falls back to 'A').</summary>
    public static IReadOnlyList<IReadOnlyList<Vector2>> GetStrokes(char letter)
    {
        var upper = char.ToUpperInvariant(letter);
        return Definitions.TryGetValue(upper, out var strokes) ? strokes : Definitions['A'];
    }

    /// <summary>
    /// Transforms a normalized stroke into <paramref name="bounds"/> and resamples it into evenly spaced
    /// guide checkpoints (~<paramref name="stepPx"/> apart), preserving every corner and endpoint.
    /// </summary>
    public static IReadOnlyList<Vector2> SampleCheckpoints(
        IReadOnlyList<Vector2> normalizedStroke,
        Rectangle bounds,
        float stepPx = 34f)
    {
        var result = new List<Vector2>();
        if (normalizedStroke.Count == 0)
            return result;

        var first = ToWorld(normalizedStroke[0], bounds);
        result.Add(first);

        for (var i = 1; i < normalizedStroke.Count; i++)
        {
            var a = ToWorld(normalizedStroke[i - 1], bounds);
            var b = ToWorld(normalizedStroke[i], bounds);
            var dist = Vector2.Distance(a, b);
            if (dist < 1f)
                continue;

            var steps = Math.Max(1, (int)MathF.Ceiling(dist / stepPx));
            for (var s = 1; s <= steps; s++)
            {
                var pt = Vector2.Lerp(a, b, s / (float)steps);
                // Avoid crowding checkpoints too close on tiny arc chords
                if (s < steps || i < normalizedStroke.Count - 1)
                {
                    if (Vector2.Distance(result[^1], pt) >= stepPx * 0.55f)
                        result.Add(pt);
                }
                else
                {
                    // Always include the exact final endpoint of the stroke
                    if (Vector2.Distance(result[^1], pt) < stepPx * 0.4f && result.Count > 1)
                        result[^1] = pt;
                    else
                        result.Add(pt);
                }
            }
        }

        return result;
    }

    /// <summary>Transforms all normalized vertices of a stroke into screen coordinates for smooth groove rendering.</summary>
    public static IReadOnlyList<Vector2> ToWorldPolyline(IReadOnlyList<Vector2> normalizedStroke, Rectangle bounds)
    {
        var pts = new Vector2[normalizedStroke.Count];
        for (var i = 0; i < normalizedStroke.Count; i++)
            pts[i] = ToWorld(normalizedStroke[i], bounds);
        return pts;
    }

    /// <summary>Samples a world-space polyline at normalized arc-length <paramref name="t"/> in [0, 1].</summary>
    public static Vector2 SampleAt(IReadOnlyList<Vector2> polyline, float t)
    {
        if (polyline.Count == 0)
            return Vector2.Zero;
        if (polyline.Count == 1)
            return polyline[0];

        t = Math.Clamp(t, 0f, 1f);
        var total = 0f;
        for (var i = 1; i < polyline.Count; i++)
            total += Vector2.Distance(polyline[i - 1], polyline[i]);

        if (total <= 0.001f)
            return polyline[0];

        var target = total * t;
        var walked = 0f;
        for (var i = 1; i < polyline.Count; i++)
        {
            var seg = Vector2.Distance(polyline[i - 1], polyline[i]);
            if (walked + seg >= target && seg > 0.001f)
            {
                var localT = (target - walked) / seg;
                return Vector2.Lerp(polyline[i - 1], polyline[i], localT);
            }

            walked += seg;
        }

        return polyline[^1];
    }

    private static Vector2 ToWorld(Vector2 norm, Rectangle bounds) =>
        new(bounds.X + (norm.X * bounds.Width), bounds.Y + (norm.Y * bounds.Height));

    private static Vector2 P(float x, float y) => new(x, y);

    private static List<Vector2> Arc(
        float cx,
        float cy,
        float rx,
        float ry,
        float startDeg,
        float endDeg,
        int segments)
    {
        var pts = new List<Vector2>(segments + 1);
        for (var i = 0; i <= segments; i++)
        {
            var deg = startDeg + ((endDeg - startDeg) * (i / (float)segments));
            var rad = deg * (MathF.PI / 180f);
            pts.Add(new Vector2(cx + (MathF.Cos(rad) * rx), cy + (MathF.Sin(rad) * ry)));
        }

        return pts;
    }

    private static List<Vector2> Concat(params IEnumerable<Vector2>[] parts)
    {
        var list = new List<Vector2>();
        foreach (var part in parts)
        {
            foreach (var pt in part)
            {
                if (list.Count == 0 || Vector2.Distance(list[^1], pt) > 0.002f)
                    list.Add(pt);
            }
        }

        return list;
    }

    private static Dictionary<char, IReadOnlyList<IReadOnlyList<Vector2>>> BuildAll()
    {
        return new Dictionary<char, IReadOnlyList<IReadOnlyList<Vector2>>>
        {
            ['A'] =
            [
                [P(0.50f, 0.08f), P(0.16f, 0.92f)],
                [P(0.50f, 0.08f), P(0.84f, 0.92f)],
                [P(0.27f, 0.62f), P(0.73f, 0.62f)],
            ],
            ['B'] =
            [
                [P(0.22f, 0.08f), P(0.22f, 0.92f)],
                Concat([P(0.22f, 0.08f)], Arc(0.54f, 0.28f, 0.24f, 0.20f, -90f, 90f, 10), [P(0.22f, 0.48f)]),
                Concat([P(0.22f, 0.48f)], Arc(0.56f, 0.70f, 0.27f, 0.22f, -90f, 90f, 10), [P(0.22f, 0.92f)]),
            ],
            ['C'] =
            [
                Arc(0.52f, 0.50f, 0.34f, 0.42f, -42f, -318f, 18),
            ],
            ['D'] =
            [
                [P(0.22f, 0.08f), P(0.22f, 0.92f)],
                Concat([P(0.22f, 0.08f)], Arc(0.48f, 0.50f, 0.34f, 0.42f, -90f, 90f, 14), [P(0.22f, 0.92f)]),
            ],
            ['E'] =
            [
                [P(0.24f, 0.08f), P(0.24f, 0.92f), P(0.78f, 0.92f)],
                [P(0.24f, 0.08f), P(0.78f, 0.08f)],
                [P(0.24f, 0.49f), P(0.68f, 0.49f)],
            ],
            ['F'] =
            [
                [P(0.24f, 0.08f), P(0.24f, 0.92f)],
                [P(0.24f, 0.08f), P(0.78f, 0.08f)],
                [P(0.24f, 0.49f), P(0.68f, 0.49f)],
            ],
            ['G'] =
            [
                Arc(0.51f, 0.50f, 0.34f, 0.42f, -40f, -356f, 20),
                [P(0.54f, 0.53f), P(0.85f, 0.53f)],
            ],
            ['H'] =
            [
                [P(0.22f, 0.08f), P(0.22f, 0.92f)],
                [P(0.78f, 0.08f), P(0.78f, 0.92f)],
                [P(0.22f, 0.50f), P(0.78f, 0.50f)],
            ],
            ['I'] =
            [
                [P(0.50f, 0.08f), P(0.50f, 0.92f)],
            ],
            ['J'] =
            [
                Concat([P(0.66f, 0.08f), P(0.66f, 0.68f)], Arc(0.44f, 0.68f, 0.22f, 0.24f, 0f, 165f, 10)),
                [P(0.40f, 0.08f), P(0.84f, 0.08f)],
            ],
            ['K'] =
            [
                [P(0.24f, 0.08f), P(0.24f, 0.92f)],
                [P(0.78f, 0.08f), P(0.24f, 0.52f)],
                [P(0.36f, 0.44f), P(0.80f, 0.92f)],
            ],
            ['L'] =
            [
                [P(0.24f, 0.08f), P(0.24f, 0.92f)],
                [P(0.24f, 0.92f), P(0.78f, 0.92f)],
            ],
            ['M'] =
            [
                [P(0.14f, 0.08f), P(0.14f, 0.92f)],
                [P(0.14f, 0.08f), P(0.50f, 0.64f), P(0.86f, 0.08f)],
                [P(0.86f, 0.08f), P(0.86f, 0.92f)],
            ],
            ['N'] =
            [
                [P(0.20f, 0.08f), P(0.20f, 0.92f)],
                [P(0.20f, 0.08f), P(0.80f, 0.92f)],
                [P(0.80f, 0.08f), P(0.80f, 0.92f)],
            ],
            ['O'] =
            [
                Arc(0.50f, 0.50f, 0.34f, 0.42f, -90f, -450f, 20),
            ],
            ['P'] =
            [
                [P(0.24f, 0.08f), P(0.24f, 0.92f)],
                Concat([P(0.24f, 0.08f)], Arc(0.54f, 0.30f, 0.27f, 0.22f, -90f, 90f, 10), [P(0.24f, 0.52f)]),
            ],
            ['Q'] =
            [
                Arc(0.50f, 0.48f, 0.33f, 0.40f, -90f, -450f, 20),
                [P(0.56f, 0.66f), P(0.86f, 0.94f)],
            ],
            ['R'] =
            [
                [P(0.24f, 0.08f), P(0.24f, 0.92f)],
                Concat([P(0.24f, 0.08f)], Arc(0.54f, 0.30f, 0.27f, 0.22f, -90f, 90f, 10), [P(0.24f, 0.52f)]),
                [P(0.50f, 0.52f), P(0.82f, 0.92f)],
            ],
            ['S'] =
            [
                Concat(
                    Arc(0.50f, 0.29f, 0.26f, 0.21f, -35f, -255f, 12),
                    Arc(0.50f, 0.71f, 0.28f, 0.21f, -80f, 150f, 12)),
            ],
            ['T'] =
            [
                [P(0.16f, 0.08f), P(0.84f, 0.08f)],
                [P(0.50f, 0.08f), P(0.50f, 0.92f)],
            ],
            ['U'] =
            [
                Concat([P(0.20f, 0.08f)], Arc(0.50f, 0.62f, 0.30f, 0.30f, 180f, 0f, 12), [P(0.80f, 0.08f)]),
            ],
            ['V'] =
            [
                [P(0.16f, 0.08f), P(0.50f, 0.92f), P(0.84f, 0.08f)],
            ],
            ['W'] =
            [
                [P(0.10f, 0.08f), P(0.30f, 0.92f), P(0.50f, 0.34f)],
                [P(0.50f, 0.34f), P(0.70f, 0.92f), P(0.90f, 0.08f)],
            ],
            ['X'] =
            [
                [P(0.20f, 0.08f), P(0.80f, 0.92f)],
                [P(0.80f, 0.08f), P(0.20f, 0.92f)],
            ],
            ['Y'] =
            [
                [P(0.18f, 0.08f), P(0.50f, 0.50f)],
                [P(0.82f, 0.08f), P(0.50f, 0.50f)],
                [P(0.50f, 0.50f), P(0.50f, 0.92f)],
            ],
            ['Z'] =
            [
                [P(0.20f, 0.08f), P(0.80f, 0.08f), P(0.20f, 0.92f), P(0.80f, 0.92f)],
            ],
        };
    }
}
