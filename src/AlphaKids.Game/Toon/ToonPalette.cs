using AlphaKids.Domain.Toon;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Cores Raylib derivadas 1:1 dos tokens canônicos de <see cref="ToonPaletteTokens"/> (Bíblia de Arte Toon 2D §3).
/// Nunca declare uma cor Toon "solta" em cena: acrescente o token no domínio (rastreável à prancha) e exponha aqui.
/// </summary>
public static class ToonPalette
{
    public static readonly Color Ink = From(ToonPaletteTokens.Ink);
    public static readonly Color WoodRim = From(ToonPaletteTokens.WoodRim);
    public static readonly Color WoodFrame = From(ToonPaletteTokens.WoodFrame);
    public static readonly Color WoodLight = From(ToonPaletteTokens.WoodLight);
    public static readonly Color CreamFace = From(ToonPaletteTokens.CreamFace);
    public static readonly Color CreamPanel = From(ToonPaletteTokens.CreamPanel);
    public static readonly Color IconBrown = From(ToonPaletteTokens.IconBrown);
    public static readonly Color GoldLight = From(ToonPaletteTokens.GoldLight);
    public static readonly Color Gold = From(ToonPaletteTokens.Gold);
    public static readonly Color ActionGoldRim = From(ToonPaletteTokens.ActionGoldRim);
    public static readonly Color ActionGreen = From(ToonPaletteTokens.ActionGreen);
    public static readonly Color ActionGoldArrow = From(ToonPaletteTokens.ActionGoldArrow);
    public static readonly Color ActionTeal = From(ToonPaletteTokens.ActionTeal);
    public static readonly Color Star = From(ToonPaletteTokens.Star);
    public static readonly Color LockFace = From(ToonPaletteTokens.LockFace);
    public static readonly Color LockBody = From(ToonPaletteTokens.LockBody);

    /// <summary>Fundo de leitura (Zona A) — invariante, idêntico a <see cref="Theme.Background"/>.</summary>
    public static readonly Color ReadBackground = From(ToonPaletteTokens.ReadBackground);

    /// <summary>Texto de leitura — invariante, idêntico a <see cref="Theme.Text"/>.</summary>
    public static readonly Color ReadText = From(ToonPaletteTokens.ReadText);

    /// <summary>Sílaba ímpar na Zona A — invariante, idêntico a <see cref="Theme.SyllableA"/>.</summary>
    public static readonly Color ReadSyllableA = From(ToonPaletteTokens.ReadSyllableA);

    /// <summary>Sílaba par na Zona A — invariante, idêntico a <see cref="Theme.SyllableB"/>.</summary>
    public static readonly Color ReadSyllableB = From(ToonPaletteTokens.ReadSyllableB);

    /// <summary>Sombra projetada cartum (tinta translúcida, nunca preto puro).</summary>
    public static readonly Color DropShadow = From(ToonPaletteTokens.Ink, 70);

    public static Color From(ToonColorToken token, byte alpha = 255)
    {
        ArgumentNullException.ThrowIfNull(token);
        return Theme.Hex(token.Rgb, alpha);
    }

    /// <summary>Fundo do retrato circular de um protagonista (PR-G3).</summary>
    public static Color PortraitBackground(string characterKey) => From(ToonPaletteTokens.PortraitFor(characterKey));
}
