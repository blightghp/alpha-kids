using System.Numerics;
using AlphaKids.Game.Core;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>Reusable 2D vector primitives (cards, stars, speaker icon, speech bubbles, clouds).</summary>
public static class Shapes
{
    public static void DrawCard(
        Rectangle rect,
        Color fill,
        Color? border = null,
        float roundness = 0.2f,
        float borderThickness = 3f,
        bool shadow = true)
    {
        // Os desenhos vetoriais abaixo são no-op sem janela: as telas rodam sua lógica nos testes
        if (!Raylib.IsWindowReady())
            return;

        var radiusPx = Math.Clamp(roundness * 0.5f * MathF.Min(rect.Width, rect.Height), 4f, 44f);
        var borderCol = border ?? fill;
        var bw = border.HasValue ? borderThickness : 0f;

        if (ShaderLibrary.Active is { IsSdfCardReady: true } shaders && shaders.TryDrawSdfCard(
            rect,
            fill,
            borderCol,
            radiusPx,
            bw,
            shadow: shadow,
            tilt: Vector2.Zero,
            foilStrength: 0f,
            foilColor: Color.White,
            paperStrength: 0.45f,
            glossStrength: 0.55f,
            innerAccent: 0f,
            shadowOffsetY: 5.5f,
            shadowBlur: 10.5f,
            shadowAlpha: 0.19f))
        {
            return;
        }

        DrawCardFallback(rect, fill, border, roundness, borderThickness, shadow);
    }

    internal static void DrawCardFallback(
        Rectangle rect,
        Color fill,
        Color? border = null,
        float roundness = 0.2f,
        float borderThickness = 3f,
        bool shadow = true)
    {
        if (shadow)
        {
            var sh = new Rectangle(rect.X, rect.Y + 6, rect.Width, rect.Height);
            Raylib.DrawRectangleRounded(sh, roundness, 12, Theme.Shadow);
        }

        Raylib.DrawRectangleRounded(rect, roundness, 12, fill);
        if (border is { } b)
            Raylib.DrawRectangleRoundedLinesEx(rect, roundness, 12, borderThickness, b);
    }

    /// <summary>Draws a 5-pointed star (filled or outline).</summary>
    public static void DrawStar(Vector2 center, float outerRadius, Color color, float rotationDeg = 0f, bool outlineOnly = false)
    {
        if (!Raylib.IsWindowReady())
            return;

        var innerRadius = outerRadius * 0.45f;
        Span<Vector2> pts = stackalloc Vector2[10]; // pilha: 0 B/quadro
        var rotRad = (rotationDeg - 90f) * MathF.PI / 180f;
        for (var i = 0; i < 10; i++)
        {
            var r = i % 2 == 0 ? outerRadius : innerRadius;
            var a = rotRad + (i * MathF.PI / 5f);
            pts[i] = new Vector2(center.X + (MathF.Cos(a) * r), center.Y + (MathF.Sin(a) * r));
        }

        if (outlineOnly)
        {
            for (var i = 0; i < 10; i++)
                Raylib.DrawLineEx(pts[i], pts[(i + 1) % 10], 3f, color);
            return;
        }

        for (var i = 0; i < 10; i++)
        {
            var next = pts[(i + 1) % 10];
            // Raylib DrawTriangle requires counter-clockwise winding
            Raylib.DrawTriangle(center, next, pts[i], color);
        }
    }

    /// <summary>Draws a 4-pointed sparkle.</summary>
    public static void DrawSparkle(Vector2 center, float radius, Color color, float rotationDeg = 0f)
    {
        var inner = radius * 0.25f;
        var rot = rotationDeg * MathF.PI / 180f;
        Span<Vector2> pts = stackalloc Vector2[8]; // pilha: 0 B/quadro
        for (var i = 0; i < 8; i++)
        {
            var r = i % 2 == 0 ? radius : inner;
            var a = rot + (i * MathF.PI / 4f);
            pts[i] = center + new Vector2(MathF.Cos(a) * r, MathF.Sin(a) * r);
        }

        for (var i = 0; i < 8; i++)
            Raylib.DrawTriangle(center, pts[(i + 1) % 8], pts[i], color);
    }

    /// <summary>Draws a clear speaker icon (for the replay-audio button). Animates sound waves when <paramref name="speaking"/>,
    /// or draws a clear mute slash when <paramref name="muted"/> is true.</summary>
    public static void DrawSpeakerIcon(Vector2 center, float size, Color color, bool speaking = false, float time = 0f, bool muted = false)
    {
        if (!Raylib.IsWindowReady())
            return;

        var s = size * 0.5f;
        // Speaker body
        Raylib.DrawRectangleRounded(new Rectangle(center.X - (s * 0.85f), center.Y - (s * 0.35f), s * 0.45f, s * 0.7f), 0.3f, 6, color);
        // Speaker cone (CCW)
        Raylib.DrawTriangle(
            new Vector2(center.X - (s * 0.45f), center.Y - (s * 0.35f)),
            new Vector2(center.X - (s * 0.45f), center.Y + (s * 0.35f)),
            new Vector2(center.X + (s * 0.15f), center.Y + (s * 0.72f)),
            color);
        Raylib.DrawTriangle(
            new Vector2(center.X - (s * 0.45f), center.Y - (s * 0.35f)),
            new Vector2(center.X + (s * 0.15f), center.Y + (s * 0.72f)),
            new Vector2(center.X + (s * 0.15f), center.Y - (s * 0.72f)),
            color);

        if (muted)
        {
            var xOrigin = center + new Vector2(s * 0.56f, 0f);
            var xr = s * 0.28f;
            Raylib.DrawLineEx(xOrigin + new Vector2(-xr, -xr), xOrigin + new Vector2(xr, xr), MathF.Max(2.5f, s * 0.16f), color);
            Raylib.DrawLineEx(xOrigin + new Vector2(-xr, xr), xOrigin + new Vector2(xr, -xr), MathF.Max(2.5f, s * 0.16f), color);
            return;
        }

        // Sound waves
        var wave1Alpha = speaking ? 0.5f + (0.5f * MathF.Sin(time * 9f)) : 0.9f;
        var wave2Alpha = speaking ? 0.5f + (0.5f * MathF.Sin((time * 9f) - 1.2f)) : 0.7f;
        var origin = new Vector2(center.X + (s * 0.18f), center.Y);
        Raylib.DrawRing(origin, s * 0.35f, s * 0.50f, -45, 45, 12, color.WithAlpha(wave1Alpha));
        Raylib.DrawRing(origin, s * 0.65f, s * 0.80f, -45, 45, 12, color.WithAlpha(wave2Alpha));
    }

    /// <summary>Draws a simple left-pointing back arrow.</summary>
    public static void DrawBackArrow(Vector2 center, float size, Color color)
    {
        if (!Raylib.IsWindowReady())
            return;

        var s = size * 0.45f;
        Raylib.DrawLineEx(new Vector2(center.X + s, center.Y), new Vector2(center.X - (s * 0.65f), center.Y), 5f, color);
        Raylib.DrawLineEx(new Vector2(center.X - (s * 0.8f), center.Y), new Vector2(center.X - (s * 0.05f), center.Y - (s * 0.7f)), 5f, color);
        Raylib.DrawLineEx(new Vector2(center.X - (s * 0.8f), center.Y), new Vector2(center.X - (s * 0.05f), center.Y + (s * 0.7f)), 5f, color);
    }

    /// <summary>Draws a checkmark icon.</summary>
    public static void DrawCheck(Vector2 center, float size, Color color)
    {
        if (!Raylib.IsWindowReady())
            return;

        var s = size * 0.45f;
        var a = new Vector2(center.X - (s * 0.8f), center.Y);
        var b = new Vector2(center.X - (s * 0.15f), center.Y + (s * 0.65f));
        var c = new Vector2(center.X + (s * 0.9f), center.Y - (s * 0.65f));
        Raylib.DrawLineEx(a, b, 6f, color);
        Raylib.DrawLineEx(b, c, 6f, color);
    }

    /// <summary>Draws a crisp 8-tooth settings gear icon (Stage P-02 / Settings access).</summary>
    public static void DrawGearIcon(Vector2 center, float size, Color color)
    {
        if (!Raylib.IsWindowReady())
            return;

        var rOuter = size * 0.44f;
        var rMid = size * 0.31f;
        var rInner = size * 0.14f;
        var toothThick = MathF.Max(2.5f, size * 0.14f);

        for (var i = 0; i < 8; i++)
        {
            var a = i * (MathF.PI / 4f);
            var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
            Raylib.DrawLineEx(center + (dir * (rMid * 0.72f)), center + (dir * rOuter), toothThick, color);
        }

        Raylib.DrawRing(center, rInner, rMid, 0f, 360f, 20, color);
    }

    /// <summary>Draws a fluffy cloud using analytical 2D SDF polynomial <c>smin</c> when shaders are available.</summary>
    public static void DrawCloud(Vector2 center, float scale, Color color)
    {
        if (ShaderLibrary.Active is { IsSdfOrganicReady: true } shaders
            && shaders.TryDrawSdfOrganicCloud(
                center,
                138f * scale,
                74f * scale,
                color,
                color.Darken(0.05f),
                RenderClock.Time))
        {
            return;
        }

        Raylib.DrawCircleV(center + (new Vector2(-28, 6) * scale), 24 * scale, color);
        Raylib.DrawCircleV(center + (new Vector2(0, -6) * scale), 30 * scale, color);
        Raylib.DrawCircleV(center + (new Vector2(30, 6) * scale), 22 * scale, color);
        Raylib.DrawRectangleRounded(
            new Rectangle(center.X - (36 * scale), center.Y + (4 * scale), 72 * scale, 26 * scale),
            0.5f, 8, color);
    }

    /// <summary>Draws a rounded speech bubble pointing toward <paramref name="tailTarget"/>.</summary>
    public static void DrawSpeechBubble(Rectangle rect, Vector2 tailTarget, Color fill, Color border)
    {
        if (!Raylib.IsWindowReady())
            return;

        DrawCard(rect, fill, border, 0.25f, 3f, shadow: true);
        var cx = Math.Clamp(tailTarget.X, rect.X + 36, rect.X + rect.Width - 36);
        var baseY = tailTarget.Y >= rect.Y + rect.Height ? rect.Y + rect.Height - 2 : rect.Y + 2;
        var p1 = new Vector2(cx - 14, baseY);
        var p2 = new Vector2(cx + 14, baseY);
        if (tailTarget.Y >= baseY)
        {
            Raylib.DrawTriangle(p1, tailTarget, p2, fill);
            Raylib.DrawLineEx(p1, tailTarget, 3f, border);
            Raylib.DrawLineEx(p2, tailTarget, 3f, border);
        }
        else
        {
            Raylib.DrawTriangle(p2, tailTarget, p1, fill);
            Raylib.DrawLineEx(p1, tailTarget, 3f, border);
            Raylib.DrawLineEx(p2, tailTarget, 3f, border);
        }
    }
}
