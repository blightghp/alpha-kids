using System.Numerics;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Primitivas de desenho cartum com contorno de tinta sépia (Bíblia de Arte Toon 2D §5): círculos e retângulos com
/// contorno proporcional, estrelas com contorno, sombra projetada e contorno "fervendo" determinístico.
/// Implementação procedural de transição: os sprites finais das pranchas substituem estas formas asset a asset (TA-12+),
/// mantendo as mesmas assinaturas de componente em <see cref="ToonUiKit"/>.
/// </summary>
public static class ToonShapes
{
    /// <summary>Espessura mínima de tinta legível (px virtuais).</summary>
    public const float MinInk = 2.5f;

    /// <summary>Espessura máxima de tinta: painéis grandes não ganham contorno "pesado" (Bíblia de Arte §5).</summary>
    public const float MaxInk = 6f;

    /// <summary>Espessura de tinta proporcional ao tamanho do elemento, limitada a [<see cref="MinInk"/>, <see cref="MaxInk"/>].</summary>
    public static float InkWidth(float size) => Math.Clamp(size * 0.06f, MinInk, MaxInk);

    /// <summary>Preenche um triângulo em qualquer ordem de vértices (o Raylib descarta a ordem "errada").</summary>
    public static void FillTriangle(Vector2 a, Vector2 b, Vector2 c, Color color)
    {
        Raylib.DrawTriangle(a, b, c, color);
        Raylib.DrawTriangle(a, c, b, color);
    }

    /// <summary>
    /// Triângulo com contorno de tinta uniforme: o preenchimento é o mesmo triângulo encolhido em direção ao incentro
    /// pela espessura da tinta (offset paralelo exato das três arestas).
    /// </summary>
    public static void InkTriangle(Vector2 a, Vector2 b, Vector2 c, Color fill, float ink)
    {
        FillTriangle(a, b, c, ToonPalette.Ink);
        FillTriangle(ShrinkTowardIncenter(a, a, b, c, ink), ShrinkTowardIncenter(b, a, b, c, ink), ShrinkTowardIncenter(c, a, b, c, ink), fill);
    }

    /// <summary>Vértice <paramref name="v"/> do triângulo (a, b, c) após offset interno de <paramref name="inset"/> px.</summary>
    internal static Vector2 ShrinkTowardIncenter(Vector2 v, Vector2 a, Vector2 b, Vector2 c, float inset)
    {
        var la = Vector2.Distance(b, c);
        var lb = Vector2.Distance(c, a);
        var lc = Vector2.Distance(a, b);
        var perimeter = la + lb + lc;
        if (perimeter <= 1e-4f)
            return v;

        var incenter = ((a * la) + (b * lb) + (c * lc)) / perimeter;
        var area = MathF.Abs(((b.X - a.X) * (c.Y - a.Y)) - ((c.X - a.X) * (b.Y - a.Y))) * 0.5f;
        var inradius = 2f * area / perimeter;
        if (inradius <= inset)
            return incenter;

        return incenter + ((v - incenter) * ((inradius - inset) / inradius));
    }

    /// <summary>Sombra projetada elíptica e macia (contato com o chão ou com a página).</summary>
    public static void DropShadow(Vector2 center, float radiusX, float radiusY, float alpha = 1f)
    {
        var c = ToonPalette.DropShadow.WithAlpha((ToonPalette.DropShadow.A / 255f) * Math.Clamp(alpha, 0f, 1f));
        Raylib.DrawEllipseV(center, radiusX, radiusY, c);
    }

    /// <summary>Círculo preenchido com contorno de tinta.</summary>
    public static void InkCircle(Vector2 center, float radius, Color fill, float? inkWidth = null)
    {
        var ink = inkWidth ?? InkWidth(radius * 2f);
        Raylib.DrawCircleV(center, radius, ToonPalette.Ink);
        Raylib.DrawCircleV(center, MathF.Max(0f, radius - ink), fill);
    }

    /// <summary>Retângulo arredondado preenchido com contorno de tinta.</summary>
    public static void InkRoundedRect(Rectangle rect, float roundness, Color fill, float? inkWidth = null) =>
        InkRoundedRect(rect, roundness, fill, inkWidth ?? InkWidth(MathF.Min(rect.Width, rect.Height)), alpha: 1f);

    /// <summary>Retângulo arredondado preenchido com contorno de tinta e opacidade compartilhada.</summary>
    public static void InkRoundedRect(Rectangle rect, float roundness, Color fill, float inkWidth, float alpha)
    {
        var a = Math.Clamp(alpha, 0f, 1f);
        Raylib.DrawRectangleRounded(rect, roundness, 16, ToonPalette.Ink.WithAlpha(a));
        var inner = new Rectangle(rect.X + inkWidth, rect.Y + inkWidth, MathF.Max(0f, rect.Width - (2f * inkWidth)), MathF.Max(0f, rect.Height - (2f * inkWidth)));
        Raylib.DrawRectangleRounded(inner, roundness, 16, fill);
    }

    /// <summary>Brilho especular cartum (elipse clara no quadrante superior esquerdo).</summary>
    public static void Highlight(Vector2 center, float radiusX, float radiusY, float alpha = 0.38f) =>
        Raylib.DrawEllipseV(center, radiusX, radiusY, Color.White.WithAlpha(alpha));

    /// <summary>Estrela cartum com contorno de tinta (contadores, recompensas, bursts).</summary>
    public static void InkStar(Vector2 center, float outerRadius, Color fill, float rotationDeg = 0f)
    {
        var ink = InkWidth(outerRadius * 2f);
        Shapes.DrawStar(center, outerRadius + (ink * 1.6f), ToonPalette.Ink, rotationDeg);
        Shapes.DrawStar(center, outerRadius, fill, rotationDeg);
        Shapes.DrawStar(center + new Vector2(-outerRadius * 0.12f, -outerRadius * 0.14f), outerRadius * 0.42f, fill.Lighten(0.35f), rotationDeg);
    }

    /// <summary>
    /// Contorno circular "fervendo": cada vértice oscila por <see cref="CartoonMotion.BoilOffset"/> apenas a cada passo de desenho
    /// (12/s), imitando o traço à mão. Com amplitude zero (tier Essencial ou modo conforto) vira um contorno estável.
    /// </summary>
    public static void BoilCircleOutline(Vector2 center, float radius, float thickness, Color color, int seed, long drawingStep, float amplitude, int segments = 40)
    {
        segments = Math.Clamp(segments, 12, 96);
        var first = Vector2.Zero;
        var prev = Vector2.Zero;
        for (var i = 0; i <= segments; i++)
        {
            var index = i % segments;
            var angle = index / (float)segments * MathF.Tau;
            var p = center + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius) + CartoonMotion.BoilOffset(seed, drawingStep, index, amplitude);
            if (i == 0)
            {
                first = p;
                prev = p;
                continue;
            }

            var end = i == segments ? first : p;
            Raylib.DrawLineEx(prev, end, thickness, color);
            Raylib.DrawCircleV(end, thickness * 0.5f, color);
            prev = end;
        }
    }
}
