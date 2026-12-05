using System.Numerics;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Art;

/// <summary>
/// Allocation-free 2D vector drawing primitives for storybook illustrations.
/// Guarantees counter-clockwise triangle winding in screen coordinates (+Y down) so shapes never back-face cull.
/// </summary>
internal static class VectorArt
{
    public const float Deg2Rad = MathF.PI / 180f;

    /// <summary>Relative point helper from center and unit radius.</summary>
    public static Vector2 P(Vector2 c, float s, float dx, float dy) =>
        new(c.X + (dx * s), c.Y + (dy * s));

    /// <summary>Rotates a vector by <paramref name="angleDeg"/> degrees clockwise in screen space.</summary>
    public static Vector2 Rot(Vector2 v, float angleDeg)
    {
        var rad = angleDeg * Deg2Rad;
        var cos = MathF.Cos(rad);
        var sin = MathF.Sin(rad);
        return new Vector2((v.X * cos) - (v.Y * sin), (v.X * sin) + (v.Y * cos));
    }

    /// <summary>Draws a filled triangle with guaranteed CCW winding in screen space (+Y down).</summary>
    public static void Tri(Vector2 a, Vector2 b, Vector2 c, Color color)
    {
        var cross = ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));
        if (MathF.Abs(cross) < 1e-4f) return;
        if (cross > 0f)
            Raylib.DrawTriangle(a, c, b, color);
        else
            Raylib.DrawTriangle(a, b, c, color);
    }

    /// <summary>Draws a filled quad as two CCW-safe triangles.</summary>
    public static void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
    {
        Tri(a, b, c, color);
        Tri(a, c, d, color);
    }

    /// <summary>Draws a filled convex or star-shaped polygon using a centroid triangle fan.</summary>
    public static void Poly(ReadOnlySpan<Vector2> pts, Color color)
    {
        if (pts.Length < 3) return;
        var sum = Vector2.Zero;
        for (var i = 0; i < pts.Length; i++)
            sum += pts[i];
        var center = sum / pts.Length;
        for (var i = 0; i < pts.Length; i++)
            Tri(center, pts[i], pts[(i + 1) % pts.Length], color);
    }

    /// <summary>Draws a smooth outlined polygon with rounded circle joints.</summary>
    public static void PolyOutline(ReadOnlySpan<Vector2> pts, float thickness, Color color, bool closed = true)
    {
        if (pts.Length < 2) return;
        var t = MathF.Max(1f, thickness);
        var r = t * 0.5f;
        var count = closed ? pts.Length : pts.Length - 1;
        for (var i = 0; i < count; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % pts.Length];
            Raylib.DrawLineEx(a, b, t, color);
            Raylib.DrawCircleV(a, r, color);
        }

        if (!closed)
            Raylib.DrawCircleV(pts[^1], r, color);
    }

    /// <summary>Draws a thick line segment with smooth rounded end caps.</summary>
    public static void Capsule(Vector2 a, Vector2 b, float radius, Color color)
    {
        var r = MathF.Max(0.75f, radius);
        Raylib.DrawLineEx(a, b, r * 2f, color);
        Raylib.DrawCircleV(a, r, color);
        Raylib.DrawCircleV(b, r, color);
    }

    /// <summary>Draws a filled ellipse rotated by <paramref name="angleDeg"/> degrees.</summary>
    public static void RotatedEllipse(Vector2 center, float rx, float ry, float angleDeg, Color color, int segments = 22)
    {
        if (rx <= 0.1f || ry <= 0.1f) return;
        var segs = Math.Clamp(segments, 8, 48);
        var rad = angleDeg * Deg2Rad;
        var cos = MathF.Cos(rad);
        var sin = MathF.Sin(rad);
        var step = (MathF.PI * 2f) / segs;

        Vector2 Eval(int idx)
        {
            var a = idx * step;
            var lx = MathF.Cos(a) * rx;
            var ly = MathF.Sin(a) * ry;
            return new Vector2(center.X + (lx * cos) - (ly * sin), center.Y + (lx * sin) + (ly * cos));
        }

        var prev = Eval(0);
        for (var i = 1; i <= segs; i++)
        {
            var curr = Eval(i % segs);
            Tri(center, prev, curr, color);
            prev = curr;
        }
    }

    /// <summary>Draws an outlined rotated ellipse.</summary>
    public static void RotatedEllipseOutline(Vector2 center, float rx, float ry, float angleDeg, float thickness, Color color, int segments = 24)
    {
        if (rx <= 0.1f || ry <= 0.1f) return;
        var segs = Math.Clamp(segments, 8, 48);
        Span<Vector2> pts = stackalloc Vector2[segs];
        var rad = angleDeg * Deg2Rad;
        var cos = MathF.Cos(rad);
        var sin = MathF.Sin(rad);
        var step = (MathF.PI * 2f) / segs;
        for (var i = 0; i < segs; i++)
        {
            var a = i * step;
            var lx = MathF.Cos(a) * rx;
            var ly = MathF.Sin(a) * ry;
            pts[i] = new Vector2(center.X + (lx * cos) - (ly * sin), center.Y + (lx * sin) + (ly * cos));
        }

        PolyOutline(pts, thickness, color, closed: true);
    }

    /// <summary>Draws a filled pie sector (0 deg = +X right, 90 deg = +Y down, -90 deg = -Y up).</summary>
    public static void Pie(Vector2 center, float radius, float startDeg, float endDeg, Color color, int segments = 16)
    {
        if (radius <= 0.1f) return;
        var segs = Math.Clamp(segments, 4, 48);
        var startRad = startDeg * Deg2Rad;
        var endRad = endDeg * Deg2Rad;
        var prev = new Vector2(center.X + (MathF.Cos(startRad) * radius), center.Y + (MathF.Sin(startRad) * radius));
        for (var i = 1; i <= segs; i++)
        {
            var t = i / (float)segs;
            var a = startRad + ((endRad - startRad) * t);
            var curr = new Vector2(center.X + (MathF.Cos(a) * radius), center.Y + (MathF.Sin(a) * radius));
            Tri(center, prev, curr, color);
            prev = curr;
        }
    }

    /// <summary>Draws a circular arc with smooth round caps (0 deg = +X, 90 deg = +Y, -90 deg = -Y).</summary>
    public static void Arc(Vector2 center, float radius, float startDeg, float endDeg, float thickness, Color color, int segments = 14) =>
        EllipseArc(center, radius, radius, startDeg, endDeg, thickness, color, segments);

    /// <summary>Draws an elliptical arc with smooth round caps.</summary>
    public static void EllipseArc(Vector2 center, float rx, float ry, float startDeg, float endDeg, float thickness, Color color, int segments = 14)
    {
        var segs = Math.Clamp(segments, 4, 48);
        var t = MathF.Max(1f, thickness);
        var capR = t * 0.5f;
        var startRad = startDeg * Deg2Rad;
        var endRad = endDeg * Deg2Rad;
        var prev = new Vector2(center.X + (MathF.Cos(startRad) * rx), center.Y + (MathF.Sin(startRad) * ry));
        Raylib.DrawCircleV(prev, capR, color);
        for (var i = 1; i <= segs; i++)
        {
            var u = i / (float)segs;
            var a = startRad + ((endRad - startRad) * u);
            var curr = new Vector2(center.X + (MathF.Cos(a) * rx), center.Y + (MathF.Sin(a) * ry));
            Raylib.DrawLineEx(prev, curr, t, color);
            Raylib.DrawCircleV(curr, capR, color);
            prev = curr;
        }
    }

    /// <summary>Draws a smooth quadratic Bézier curve with round end caps.</summary>
    public static void BezierCurve(Vector2 p0, Vector2 p1, Vector2 p2, float thickness, Color color, int segments = 12)
    {
        var segs = Math.Clamp(segments, 4, 32);
        var t = MathF.Max(1f, thickness);
        var r = t * 0.5f;
        var prev = p0;
        Raylib.DrawCircleV(prev, r, color);
        for (var i = 1; i <= segs; i++)
        {
            var u = i / (float)segs;
            var inv = 1f - u;
            var curr = (inv * inv * p0) + (2f * inv * u * p1) + (u * u * p2);
            Raylib.DrawLineEx(prev, curr, t, color);
            Raylib.DrawCircleV(curr, r, color);
            prev = curr;
        }
    }

    /// <summary>
    /// Draws a smooth teardrop / feather / leaf / flame extending from <paramref name="basePos"/>
    /// in direction <paramref name="angleDeg"/> (0 deg = +X, 90 deg = +Y, -90 deg = -Y).
    /// </summary>
    public static void Petal(Vector2 basePos, float length, float width, float angleDeg, Color color, int steps = 10)
    {
        if (length <= 0.1f || width <= 0.1f) return;
        var n = Math.Clamp(steps, 5, 20);
        var rad = angleDeg * Deg2Rad;
        var fwd = new Vector2(MathF.Cos(rad), MathF.Sin(rad));
        var side = new Vector2(-fwd.Y, fwd.X);
        var halfW = width * 0.5f;

        var prevL = basePos;
        var prevR = basePos;
        for (var i = 1; i <= n; i++)
        {
            var t = i / (float)n;
            var w = i == n ? 0f : halfW * MathF.Sin(MathF.Pow(t, 0.72f) * MathF.PI);
            var spine = basePos + (fwd * (t * length));
            var currL = spine + (side * w);
            var currR = spine - (side * w);

            if (i == 1)
                Tri(basePos, currL, currR, color);
            else if (i == n)
                Tri(prevL, spine, prevR, color);
            else
                Quad(prevL, currL, currR, prevR, color);

            prevL = currL;
            prevR = currR;
        }
    }

    /// <summary>
    /// Draws a pure-geometry crescent (no cutout color needed, works over any gradient).
    /// <paramref name="bellyDeg"/> is the angle of the thickest part; <paramref name="spanDeg"/> is half the angular span.
    /// </summary>
    public static void Crescent(Vector2 center, float radius, float thicknessRatio, float bellyDeg, float spanDeg, Color color, int segments = 18)
    {
        var segs = Math.Clamp(segments, 8, 36);
        Vector2 prevOut = default;
        Vector2 prevIn = default;

        for (var i = 0; i <= segs; i++)
        {
            var u = -1f + (2f * (i / (float)segs));
            var a = (bellyDeg + (u * spanDeg)) * Deg2Rad;
            var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
            var outer = center + (dir * radius);
            var thick = radius * thicknessRatio * MathF.Cos(u * MathF.PI * 0.5f);
            var inner = center + (dir * MathF.Max(0f, radius - thick));

            if (i > 0)
                Quad(prevOut, outer, inner, prevIn, color);

            prevOut = outer;
            prevIn = inner;
        }
    }

    /// <summary>Draws a plump storybook heart centered at <paramref name="center"/>.</summary>
    public static void Heart(Vector2 center, float size, Color color)
    {
        var r = size * 0.28f;
        var left = center + new Vector2(-r * 0.85f, -r * 0.35f);
        var right = center + new Vector2(r * 0.85f, -r * 0.35f);
        Raylib.DrawCircleV(left, r, color);
        Raylib.DrawCircleV(right, r, color);
        Tri(
            center + new Vector2(-r * 1.72f, -r * 0.02f),
            center + new Vector2(r * 1.72f, -r * 0.02f),
            center + new Vector2(0f, size * 0.48f),
            color);
        Tri(left, right, center + new Vector2(0f, size * 0.48f), color);
    }

    /// <summary>Draws a centered rounded rectangle with optional border.</summary>
    public static void RoundedBox(Vector2 center, float w, float h, float roundness, Color fill, Color? border = null, float borderThick = 0f)
    {
        var rec = new Rectangle(center.X - (w * 0.5f), center.Y - (h * 0.5f), w, h);
        Raylib.DrawRectangleRounded(rec, roundness, 10, fill);
        if (border is { } b && borderThick > 0f)
            Raylib.DrawRectangleRoundedLinesEx(rec, roundness, 10, borderThick, b);
    }

    /// <summary>Draws a centered rotated rectangle.</summary>
    public static void RotatedRect(Vector2 center, float w, float h, float angleDeg, Color color)
    {
        var rec = new Rectangle(center.X, center.Y, w, h);
        Raylib.DrawRectanglePro(rec, new Vector2(w * 0.5f, h * 0.5f), angleDeg, color);
    }

    /// <summary>Draws a wavy filled horizon/water/hill band from <paramref name="x0"/> to <paramref name="x1"/>.</summary>
    public static void WaveBand(
        float x0,
        float x1,
        float baseY,
        float bottomY,
        float amp,
        float freq,
        float phase,
        Color color,
        int steps = 36,
        float amp2 = 0f,
        float freq2 = 0f,
        float phase2 = 0f)
    {
        var n = Math.Clamp(steps, 6, 80);
        var dx = (x1 - x0) / n;

        float EvalY(float x) =>
            baseY
            + (MathF.Sin((x * freq) + phase) * amp)
            + (amp2 != 0f ? MathF.Sin((x * freq2) + phase2) * amp2 : 0f);

        var prevX = x0;
        var prevY = EvalY(prevX);
        for (var i = 1; i <= n; i++)
        {
            var currX = x0 + (i * dx);
            var currY = EvalY(currX);
            Quad(
                new Vector2(prevX, prevY),
                new Vector2(currX, currY),
                new Vector2(currX, bottomY),
                new Vector2(prevX, bottomY),
                color);
            prevX = currX;
            prevY = currY;
        }
    }

    /// <summary>Draws a soft warm elliptical drop shadow.</summary>
    public static void SoftShadow(Vector2 center, float rx, float ry, float alpha = 0.16f) =>
        Raylib.DrawEllipseV(center, rx, ry, Theme.Hex(0x2D2014).WithAlpha(alpha));

    /// <summary>Draws a glossy angled white highlight oval.</summary>
    public static void Gloss(Vector2 center, float rx, float ry, float angleDeg = -28f, float alpha = 0.35f) =>
        RotatedEllipse(center, rx, ry, angleDeg, Color.White.WithAlpha(alpha), 14);

    /// <summary>Draws a soft rosy blush cheek.</summary>
    public static void Cheek(Vector2 pos, float rx, float ry, float alpha = 0.45f) =>
        Raylib.DrawEllipseV(pos, rx, ry, Theme.Pink.WithAlpha(alpha));

    /// <summary>Draws a cute storybook cartoon eye with sclera, iris, pupil and specular catchlight.</summary>
    public static void CuteEye(
        Vector2 pos,
        float radius,
        float lookX = 0f,
        float lookY = 0f,
        bool blinking = false,
        bool happy = false,
        Color? irisColor = null)
    {
        if (happy)
        {
            Arc(pos + new Vector2(0, radius * 0.25f), radius * 0.85f, 205f, 335f, MathF.Max(1.8f, radius * 0.34f), Theme.Text, 10);
            return;
        }

        if (blinking)
        {
            Arc(pos + new Vector2(0, -radius * 0.1f), radius * 0.85f, 25f, 155f, MathF.Max(1.8f, radius * 0.3f), Theme.Text, 10);
            return;
        }

        Raylib.DrawCircleV(pos, radius, Theme.Panel);
        var offset = new Vector2(lookX, lookY) * (radius * 0.24f);
        var pupilCenter = pos + offset;
        if (irisColor is { } iris)
            Raylib.DrawCircleV(pupilCenter, radius * 0.72f, iris);
        Raylib.DrawCircleV(pupilCenter, radius * 0.52f, Theme.Hex(0x23262E));
        Raylib.DrawCircleV(pupilCenter + new Vector2(-radius * 0.22f, -radius * 0.24f), MathF.Max(1.1f, radius * 0.24f), Color.White);
        Raylib.DrawCircleV(pupilCenter + new Vector2(radius * 0.18f, radius * 0.22f), MathF.Max(0.7f, radius * 0.11f), Color.White.WithAlpha(0.75f));
    }

    /// <summary>Draws a warm smiling mouth arc.</summary>
    public static void Smile(Vector2 center, float rx, float ry, float thickness, Color color) =>
        EllipseArc(center, rx, ry, 20f, 160f, thickness, color, 10);

    /// <summary>Draws the circular storybook medallion backdrop for an avatar portrait.</summary>
    public static void DrawAvatarFrame(Vector2 center, float size, Color bgColor, Color rimColor)
    {
        var r = size * 0.47f;
        SoftShadow(center + new Vector2(0, r * 0.12f), r * 0.94f, r * 0.88f, 0.18f);
        Raylib.DrawCircleV(center, r, rimColor);
        Raylib.DrawCircleV(center, r * 0.90f, Color.White);
        Raylib.DrawCircleV(center, r * 0.83f, bgColor);
        Arc(center, r * 0.75f, 205f, 335f, MathF.Max(1.5f, r * 0.08f), Color.White.WithAlpha(0.28f), 14);
    }

    /// <summary>Draws the glossy die-cut Brazilian sticker backdrop behind a collectible sticker subject.</summary>
    public static void DrawStickerBase(Vector2 center, float size, Color bgColor, Color rimColor)
    {
        var r = size * 0.475f;
        SoftShadow(center + new Vector2(0, r * 0.11f), r * 0.98f, r * 0.92f, 0.2f);
        Raylib.DrawCircleV(center, r, Color.White);
        Raylib.DrawCircleV(center, r * 0.88f, rimColor);
        Raylib.DrawCircleV(center, r * 0.81f, bgColor);
        Raylib.DrawCircleV(center + new Vector2(0, -r * 0.1f), r * 0.62f, bgColor.Lighten(0.22f).WithAlpha(0.55f));
    }

    /// <summary>Draws the glossy sheen and animated sparkle overlay on top of a collectible sticker.</summary>
    public static void DrawStickerOverlay(Vector2 center, float size, float time)
    {
        var r = size * 0.475f;
        var shimmer = 0.18f + (0.08f * MathF.Sin(time * 2.4f));
        Gloss(center + new Vector2(-r * 0.28f, -r * 0.36f), r * 0.34f, r * 0.14f, -34f, shimmer);
        Shapes.DrawSparkle(
            center + new Vector2(r * 0.56f, -r * 0.56f),
            MathF.Max(3f, r * (0.14f + (0.03f * MathF.Sin(time * 3.5f)))),
            Theme.Yellow.Lighten(0.2f),
            time * 25f);
    }
}
