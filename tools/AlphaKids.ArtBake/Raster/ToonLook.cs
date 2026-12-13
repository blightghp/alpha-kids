using System.Numerics;
using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;

namespace AlphaKids.ArtBake.Raster;

/// <summary>
/// O "visual" Toon 2D do baker (Bíblia de Arte §2–§3): paleta vinda de <see cref="ToonPaletteTokens"/>, tinta sépia, três
/// tons chapados (base, sombra mais quente e luz) e luz principal no canto superior esquerdo. Nada de gradiente.
/// </summary>
internal static class ToonLook
{
    /// <summary>Espessura mínima do contorno externo em px lógicos (igual a <c>ToonShapes.MinInk</c>).</summary>
    public const float MinInk = 2.5f;

    /// <summary>Espessura máxima do contorno externo em px lógicos (igual a <c>ToonShapes.MaxInk</c>).</summary>
    public const float MaxInk = 6f;

    /// <summary>Fração do tamanho do elemento que vira espessura de tinta (igual a <c>ToonShapes.InkWidth</c>: 6%).</summary>
    public const float InkFraction = 0.06f;

    /// <summary>Linhas internas medem 60% do contorno externo (Bíblia de Arte §2).</summary>
    public const float InnerInkRatio = 0.6f;

    /// <summary>Contorno sépia <c>#2B1608</c> (<see cref="ToonPaletteTokens.Ink"/>).</summary>
    public static readonly Rgba8 Ink = FromToken(ToonPaletteTokens.Ink);

    /// <summary>Tom base do ouro (<see cref="ToonPaletteTokens.Star"/>).</summary>
    public static readonly Rgba8 GoldBase = FromToken(ToonPaletteTokens.Star);

    /// <summary>Tom de luz: o ouro base clareado em direção ao creme.</summary>
    public static readonly Rgba8 GoldLight = Mix(GoldBase, FromRgb(0xFFFFFF), 0.42f);

    /// <summary>
    /// Tom de sombra: o ouro de ação (<see cref="ToonPaletteTokens.ActionGoldArrow"/>) puxado para um vinho quente — mais escuro,
    /// mais quente e levemente arroxeado, como pede a Bíblia de Arte.
    /// </summary>
    public static readonly Rgba8 GoldShade = Mix(FromToken(ToonPaletteTokens.ActionGoldArrow), FromRgb(0xA0507A), 0.16f);

    /// <summary>Brilho cartum: mistura do tom da superfície com branco (alfa 35–55% da Bíblia de Arte).</summary>
    public const float HighlightMix = 0.55f;

    /// <summary>Creme quente do núcleo dos brilhos (<see cref="ToonPaletteTokens.CreamFace"/> clareado).</summary>
    public static readonly Rgba8 Cream = Mix(FromToken(ToonPaletteTokens.CreamFace), FromRgb(0xFFFFFF), 0.55f);

    /// <summary>Luz principal em espaço de vista (X direita, Y cima, Z para o observador): superior esquerda e à frente.</summary>
    public static readonly Vector3 LightDirection = Vector3.Normalize(new Vector3(-0.50f, 0.55f, 0.67f));

    /// <summary>N·L acima disto = banda de luz.</summary>
    public const float LightBandThreshold = 0.80f;

    /// <summary>N·L abaixo disto = banda de sombra.</summary>
    public const float ShadeBandThreshold = 0.34f;

    /// <summary>Espessura do contorno externo (px lógicos) para um elemento de <paramref name="size"/> px — a regra de <c>ToonShapes.InkWidth</c>.</summary>
    public static float InkWidth(float size) => Math.Clamp(size * InkFraction, MinInk, MaxInk);

    /// <summary>Pixel opaco a partir de <c>0xRRGGBB</c>.</summary>
    public static Rgba8 FromRgb(uint rgb) =>
        new((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF), 255);

    /// <summary>Pixel opaco a partir de um token da paleta.</summary>
    public static Rgba8 FromToken(ToonColorToken token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return FromRgb(token.Rgb);
    }

    /// <summary>Mistura linear de duas cores opacas (<paramref name="amount"/> 0 = <paramref name="from"/>, 1 = <paramref name="to"/>).</summary>
    public static Rgba8 Mix(Rgba8 from, Rgba8 to, float amount)
    {
        var t = Math.Clamp(amount, 0f, 1f);
        return new Rgba8(
            Channel(from.R, to.R, t),
            Channel(from.G, to.G, t),
            Channel(from.B, to.B, t),
            255);
    }

    private static byte Channel(byte from, byte to, float t) =>
        (byte)Math.Clamp((int)MathF.Round(from + ((to - from) * t)), 0, 255);
}
