using System.Numerics;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Geometria (em coordenadas locais, relativa ao pivô do sprite) do desenho de substituição de uma arte ausente. Valores puros,
/// calculados sem GPU por <see cref="ToonPlaceholder.Layout"/>.
/// </summary>
/// <param name="Outer">Retângulo externo (contorno de tinta incluído).</param>
/// <param name="Inner">Retângulo interno, onde ficam a hachura e o "?".</param>
/// <param name="Ink">Espessura do contorno de tinta.</param>
/// <param name="Roundness">Arredondamento dos cantos (0…1).</param>
/// <param name="GlyphCenter">Centro do "?".</param>
/// <param name="GlyphSize">Tamanho de fonte do "?".</param>
/// <param name="HatchCount">Quantidade de traços de hachura.</param>
/// <param name="HatchSpacing">Distância entre traços (medida em x+y).</param>
/// <param name="HatchWidth">Espessura de cada traço.</param>
/// <param name="LabelCenter">Centro do rótulo de desenvolvimento (id da arte).</param>
/// <param name="LabelSize">Tamanho de fonte do rótulo.</param>
public readonly record struct ToonPlaceholderLayout(
    Rectangle Outer,
    Rectangle Inner,
    float Ink,
    float Roundness,
    Vector2 GlyphCenter,
    float GlyphSize,
    int HatchCount,
    float HatchSpacing,
    float HatchWidth,
    Vector2 LabelCenter,
    float LabelSize);

/// <summary>
/// Arte de substituição procedural (princípio P6: arte ausente nunca derruba nem "estraga" a cena): retângulo arredondado com
/// contorno de tinta sépia, hachura suave e um "?" — tom acolhedor, nada de aviso de erro. Sem texto além de ASCII (Lexend Latin-1).
/// A decisão de forma é pura (<see cref="Layout"/>, <see cref="TryGetHatchSegment"/>); o desenho Raylib é a última linha.
/// </summary>
public static class ToonPlaceholder
{
    /// <summary>Tamanho lógico usado quando quem pede não informa um (ou informa algo inválido).</summary>
    public static readonly Vector2 DefaultSize = new(64f, 64f);

    /// <summary>Menor lado aceito para a arte de substituição.</summary>
    public const float MinSide = 8f;

    /// <summary>Maior lado aceito (igual ao maior desenho lógico do atlas).</summary>
    public const float MaxSide = 2048f;

    private const int MaxHatchLines = 48;

    /// <summary>Tamanho utilizável: valores não finitos ou ≤ 0 viram <see cref="DefaultSize"/>; cada lado é limitado a [<see cref="MinSide"/>, <see cref="MaxSide"/>].</summary>
    public static Vector2 NormalizeSize(Vector2 size)
    {
        if (!float.IsFinite(size.X) || !float.IsFinite(size.Y) || size.X <= 0f || size.Y <= 0f)
            return DefaultSize;

        return new Vector2(Math.Clamp(size.X, MinSide, MaxSide), Math.Clamp(size.Y, MinSide, MaxSide));
    }

    /// <summary>Geometria da arte de substituição dentro de <paramref name="bounds"/> (largura e altura positivas; lados mínimos garantidos).</summary>
    public static ToonPlaceholderLayout Layout(Rectangle bounds)
    {
        var w = float.IsFinite(bounds.Width) ? MathF.Max(1f, bounds.Width) : DefaultSize.X;
        var h = float.IsFinite(bounds.Height) ? MathF.Max(1f, bounds.Height) : DefaultSize.Y;
        var x = float.IsFinite(bounds.X) ? bounds.X : 0f;
        var y = float.IsFinite(bounds.Y) ? bounds.Y : 0f;

        var shortSide = MathF.Min(w, h);
        var ink = MathF.Min(ToonShapes.InkWidth(shortSide), shortSide * 0.25f);
        var outer = new Rectangle(x, y, w, h);
        var inner = new Rectangle(x + ink, y + ink, MathF.Max(0f, w - (2f * ink)), MathF.Max(0f, h - (2f * ink)));

        var spacing = MathF.Max(6f, (inner.Width + inner.Height) / MaxHatchLines);
        var count = (int)MathF.Floor((inner.Width + inner.Height) / spacing) - 1;
        var labelSize = Math.Clamp(h * 0.12f, 10f, 18f);
        var center = new Vector2(x + (w / 2f), y + (h / 2f));

        return new ToonPlaceholderLayout(
            outer,
            inner,
            ink,
            0.28f,
            center - new Vector2(0f, h * 0.04f),
            MathF.Max(10f, shortSide * 0.55f),
            Math.Clamp(count, 0, MaxHatchLines),
            spacing,
            MathF.Max(1f, ink * 0.4f),
            new Vector2(center.X, y + h - (ink * 1.2f) - (labelSize * 0.5f)),
            labelSize);
    }

    /// <summary>
    /// Extremos do traço de hachura <paramref name="index"/> (diagonal de 45°, recortado ao retângulo interno). Falso para índice
    /// fora de 0…<see cref="ToonPlaceholderLayout.HatchCount"/>-1.
    /// </summary>
    public static bool TryGetHatchSegment(in ToonPlaceholderLayout layout, int index, out Vector2 start, out Vector2 end)
    {
        start = default;
        end = default;
        if ((uint)index >= (uint)layout.HatchCount)
            return false;

        var inner = layout.Inner;
        var c = inner.X + inner.Y + ((index + 1) * layout.HatchSpacing); // linha x + y = c
        var x0 = MathF.Max(inner.X, c - (inner.Y + inner.Height));
        var x1 = MathF.Min(inner.X + inner.Width, c - inner.Y);
        if (x1 <= x0)
            return false;

        start = new Vector2(x0, c - x0);
        end = new Vector2(x1, c - x1);
        return true;
    }

    /// <summary>
    /// Desenha a arte de substituição no estado de transformação atual, em torno de <paramref name="pivotPosition"/>
    /// (<paramref name="origin"/> é o pivô dentro de <paramref name="size"/>). Sem janela não faz nada.
    /// </summary>
    internal static void Draw(Vector2 pivotPosition, Vector2 size, Vector2 origin, float rotationDegrees, string? label, Color tint)
    {
        if (!Raylib.IsWindowReady())
            return;

        var layout = Layout(new Rectangle(-origin.X, -origin.Y, size.X, size.Y));

        Rlgl.PushMatrix();
        Rlgl.Translatef(pivotPosition.X, pivotPosition.Y, 0f);
        Rlgl.Rotatef(rotationDegrees, 0f, 0f, 1f);

        Raylib.DrawRectangleRounded(layout.Outer, layout.Roundness, 12, Tint(ToonPalette.Ink, tint));
        Raylib.DrawRectangleRounded(layout.Inner, layout.Roundness, 12, Tint(ToonPalette.CreamPanel, tint));

        var hatch = Tint(ToonPalette.WoodLight.WithAlpha(0.45f), tint);
        for (var i = 0; i < layout.HatchCount; i++)
        {
            if (TryGetHatchSegment(layout, i, out var a, out var b))
                Raylib.DrawLineEx(a, b, layout.HatchWidth, hatch);
        }

        Text.DrawCentered("?", layout.GlyphCenter, layout.GlyphSize, Tint(ToonPalette.IconBrown, tint), bold: true);
        if (!string.IsNullOrEmpty(label))
            Text.DrawCentered(label, layout.LabelCenter, layout.LabelSize, Tint(ToonPalette.IconBrown, tint));

        Rlgl.PopMatrix();
    }

    private static Color Tint(Color color, Color tint) => new(
        (byte)(color.R * tint.R / 255),
        (byte)(color.G * tint.G / 255),
        (byte)(color.B * tint.B / 255),
        (byte)(color.A * tint.A / 255));
}
