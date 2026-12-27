namespace AlphaKids.Domain.Toon;

/// <summary>Um token de cor da Bíblia de Arte Toon 2D, com a prancha de onde foi amostrado.</summary>
/// <param name="Key">Chave estável (ex.: <c>ui.wood_rim</c>).</param>
/// <param name="Rgb">Cor RGB de 24 bits.</param>
/// <param name="BoardRef">Prancha de origem (<see cref="ToonBoardRegistry"/>) ou <c>INVARIANTE</c> para cores de leitura.</param>
/// <param name="Usage">Onde usar (e onde nunca usar).</param>
public sealed record ToonColorToken(string Key, uint Rgb, string BoardRef, string Usage);

/// <summary>
/// Paleta canônica Toon 2D (docs/toon2d/01_BIBLIA_DE_ARTE_TOON2D.md §3). Valores amostrados por mediana 9×9 das pranchas
/// (contorno: pixel mais escuro em janela 13×13), revisáveis no gate G-ART.
/// As cores de leitura (<c>read.*</c>) são invariantes de acessibilidade para dislexia e NÃO podem ser alteradas pela repaginação.
/// </summary>
public static class ToonPaletteTokens
{
    /// <summary>Marcador de <see cref="ToonColorToken.BoardRef"/> para cores invariantes de leitura (Zona A).</summary>
    public const string Invariant = "INVARIANTE";

    // ── Leitura (Zona A) — invariantes, idênticas a Theme/PindoramaPalette ──
    public static readonly ToonColorToken ReadBackground = new("read.background", 0xFBF5E6, Invariant, "Fundo creme de toda superfície de leitura.");
    public static readonly ToonColorToken ReadText = new("read.text", 0x2B2B2B, Invariant, "Texto de leitura (nunca preto puro).");
    public static readonly ToonColorToken ReadSyllableA = new("read.syllable_a", 0x1A66CC, Invariant, "Sílaba ímpar (alternância de cores, WCAG AA >= 4,50:1 sobre #FBF5E6).");
    public static readonly ToonColorToken ReadSyllableB = new("read.syllable_b", 0xC62828, Invariant, "Sílaba par (alternância de cores).");

    // ── Tinta e madeira (PR-G3) ──
    public static readonly ToonColorToken Ink = new("ui.ink", 0x2B1608, "PR-G3", "Contorno sépia de toda arte e moldura; nunca em texto de leitura.");
    public static readonly ToonColorToken WoodRim = new("ui.wood_rim", 0xC4935D, "PR-G3", "Aro de madeira dos botões circulares e barras de HUD.");
    public static readonly ToonColorToken WoodFrame = new("ui.wood_frame", 0xC7986F, "PR-G3", "Moldura de madeira de painéis e placas.");
    public static readonly ToonColorToken WoodLight = new("ui.wood_light", 0xE4C9A4, "PR-G3", "Realce interno da madeira (veio claro).");
    public static readonly ToonColorToken CreamFace = new("ui.cream_face", 0xFAF3DA, "PR-G3", "Face creme dos botões circulares.");
    public static readonly ToonColorToken CreamPanel = new("ui.cream_panel", 0xF9F1DB, "PR-G3", "Pílulas, balões de fala e interior de molduras (cromo de UI).");
    public static readonly ToonColorToken IconBrown = new("ui.icon_brown", 0x935F38, "PR-G3", "Ícones (setas, pausa, som) sobre face creme.");

    // ── Ouro e ação (PR-G3) ──
    public static readonly ToonColorToken GoldLight = new("ui.gold_light", 0xF5D270, "PR-G3", "Realce do aro dourado dos retratos.");
    public static readonly ToonColorToken Gold = new("ui.gold", 0xEBB54D, "PR-G3", "Aro dourado dos retratos circulares.");
    public static readonly ToonColorToken ActionGoldRim = new("ui.action_gold_rim", 0xF3EA7C, "PR-G3", "Aro dourado dos botões de ação (pular, música).");
    public static readonly ToonColorToken ActionGreen = new("ui.action_green", 0x93C446, "PR-G3", "Botão de ação primária (confirmar, pular).");
    public static readonly ToonColorToken ActionGoldArrow = new("ui.action_gold_arrow", 0xD59831, "PR-G3", "Ícone dourado sobre botão verde.");
    public static readonly ToonColorToken ActionTeal = new("ui.action_teal", 0x2BACB9, "PR-G3", "Botão de ação secundária (ouvir de novo, música).");
    public static readonly ToonColorToken Star = new("ui.star", 0xFCCC32, "PR-G3", "Estrela de contador e recompensa.");
    public static readonly ToonColorToken LockFace = new("ui.lock_face", 0xCEC6B2, "PR-G3", "Retrato bloqueado (face).");
    public static readonly ToonColorToken LockBody = new("ui.lock_body", 0x5C4F3C, "PR-G3", "Cadeado de conteúdo bloqueado.");

    // ── Fundos dos retratos circulares (PR-G3) ──
    public static readonly ToonColorToken PortraitLala = new("portrait.lala", 0xA4D6EA, "PR-G3", "Fundo do retrato da Lalá (céu).");
    public static readonly ToonColorToken PortraitLucas = new("portrait.lucas", 0xA8D18A, "PR-G3", "Fundo do retrato do Lucas (verde).");
    public static readonly ToonColorToken PortraitBia = new("portrait.bia", 0xD0B1EA, "PR-G3", "Fundo do retrato da Bia (lilás).");
    public static readonly ToonColorToken PortraitTico = new("portrait.tico", 0xFE936C, "PR-G3", "Fundo do retrato do Tico (coral).");

    public static readonly IReadOnlyList<ToonColorToken> All =
    [
        ReadBackground, ReadText, ReadSyllableA, ReadSyllableB,
        Ink, WoodRim, WoodFrame, WoodLight, CreamFace, CreamPanel, IconBrown,
        GoldLight, Gold, ActionGoldRim, ActionGreen, ActionGoldArrow, ActionTeal, Star, LockFace, LockBody,
        PortraitLala, PortraitLucas, PortraitBia, PortraitTico,
    ];

    /// <summary>Fundo do retrato circular de um protagonista (ou <see cref="LockFace"/> para chaves desconhecidas).</summary>
    public static ToonColorToken PortraitFor(string characterKey) => characterKey switch
    {
        "lala" => PortraitLala,
        "lucas" => PortraitLucas,
        "bia" => PortraitBia,
        "tico" => PortraitTico,
        _ => LockFace,
    };
}
