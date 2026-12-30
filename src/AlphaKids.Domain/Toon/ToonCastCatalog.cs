namespace AlphaKids.Domain.Toon;

/// <summary>Papel narrativo/jogável de um personagem do elenco Toon 2D (docs/toon2d/01_BIBLIA_DE_ARTE_TOON2D.md §4).</summary>
public enum ToonRole
{
    /// <summary>Protagonista jogável (Lalá, Lucas, Bia, Tico).</summary>
    Protagonist = 0,

    /// <summary>Anfitrião de ilha (apresenta lições e celebra conquistas).</summary>
    IslandHost = 1,

    /// <summary>Sub-chefe cômico das fases extras (prancha "capangas").</summary>
    SubBoss = 2,

    /// <summary>Chefe da ilha (BossGate; mesmo nome do <c>BossLoreCatalog</c>).</summary>
    IslandBoss = 3,

    /// <summary>Chefe final da Ilha 6 (A Torre Cifra-Cinza).</summary>
    FinalBoss = 4,
}

/// <summary>
/// As 6 expressões canônicas exigidas de todo personagem falante (alinhadas a <c>MascotMood</c> do jogo atual,
/// para migração 1:1 durante a repaginação).
/// </summary>
public enum ToonExpression
{
    /// <summary>Neutra (repouso, respiração).</summary>
    Neutral = 0,

    /// <summary>Falando (lip-sync por visemas).</summary>
    Talking = 1,

    /// <summary>Alegre (acerto, saudação).</summary>
    Happy = 2,

    /// <summary>Dúvida gentil (pensando, nunca "erro" punitivo).</summary>
    Thinking = 3,

    /// <summary>Incentivo (após tentativa, "vamos de novo?").</summary>
    Encouraging = 4,

    /// <summary>Vitória (celebração, fim de fase).</summary>
    Celebrating = 5,
}

/// <summary>
/// Estado da paleta de um personagem: amostrada da arte de referência (as pranchas; no caso do Lucas, as poses
/// ilustradas, DEC-10) ou ainda pendente de amostragem (gate G-ART).
/// </summary>
public enum ToonPaletteStatus
{
    Pending = 0,
    MeasuredFromBoard = 1,
}

/// <summary>
/// Ficha canônica de um personagem do elenco Toon 2D, rastreável até as pranchas de referência (<see cref="ToonBoardRegistry"/>).
/// </summary>
/// <param name="Key">Chave estável em snake_case (usada em IDs de assets: <c>chr_{key}_*</c>).</param>
/// <param name="DisplayName">Nome exibido em pt-BR.</param>
/// <param name="Archetype">Descrição curta do visual (espécie/arquétipo), conforme prancha.</param>
/// <param name="Role">Papel no elenco.</param>
/// <param name="IslandId">Ilha de origem (1–6); 0 = protagonista que viaja por todas as ilhas.</param>
/// <param name="HeightInBlocks">Altura em blocos de 32 px (apenas jogáveis; 0 = não se aplica).</param>
/// <param name="CoyoteTimeMs">Tolerância de pulo após deixar a borda, em ms (apenas jogáveis; 0 = não se aplica).</param>
/// <param name="CanFly">Personagem com voo/planeio (Lalá).</param>
/// <param name="PaletteStatus">Se a paleta já foi amostrada da arte de referência.</param>
/// <param name="SignaturePalette">Cores de assinatura (RGB 24 bits), da mais dominante para a de detalhe.</param>
/// <param name="BoardRefs">IDs de prancha (<see cref="ToonBoardSpec.Id"/>) que definem o personagem.</param>
public sealed record ToonCharacterSpec(
    string Key,
    string DisplayName,
    string Archetype,
    ToonRole Role,
    int IslandId,
    float HeightInBlocks,
    int CoyoteTimeMs,
    bool CanFly,
    ToonPaletteStatus PaletteStatus,
    IReadOnlyList<uint> SignaturePalette,
    IReadOnlyList<string> BoardRefs)
{
    /// <summary>Verdadeiro para personagens controláveis pela criança (Fase B — plataforma).</summary>
    public bool IsPlayable => Role == ToonRole.Protagonist;
}

/// <summary>Uma fase (nível de plataforma) desenhada nas pranchas "FASE x-y" — insumo da Fase B do programa.</summary>
/// <param name="Code">Código da fase (ex.: <c>1-A</c>).</param>
/// <param name="Title">Título da prancha.</param>
/// <param name="ChallengeLevel">Nível de desafio (0 = A/fácil, 1 = B/sub-chefe, 2 = C/médio-difícil, 3 = D/chefão).</param>
/// <param name="BoardId">Prancha de origem; <c>null</c> quando a fase ainda não foi desenhada.</param>
/// <param name="WidthTiles">Largura da fase em tiles; a fase do chefão é mais curta (<see cref="ToonCastCatalog.BossPhaseWidthTiles"/>).</param>
public sealed record ToonPhaseSpec(
    string Code,
    string Title,
    int ChallengeLevel,
    string? BoardId,
    int WidthTiles = ToonCastCatalog.PhaseWidthTiles)
{
    /// <summary>Primeira coluna da arena na fase do chefão (0 quando a fase não é a do chefão).</summary>
    public int BossArenaStartTile => IsBossPhase ? WidthTiles - ToonCastCatalog.BossArenaWidthTiles : 0;

    /// <summary>Verdadeiro na quarta fase da ilha, em que a segunda parte é o encontro com o chefão.</summary>
    public bool IsBossPhase => ChallengeLevel == ToonCastCatalog.BossChallengeLevel;
}

/// <summary>Elenco e fases de uma ilha — a "folha de chamada" que amarra personagens, chefes e níveis.</summary>
public sealed record ToonIslandRoster(
    int IslandId,
    string IslandName,
    IReadOnlyList<string> HostKeys,
    string? SubBossKey,
    IReadOnlyList<string> BossKeys,
    IReadOnlyList<ToonPhaseSpec> Phases,
    string? ParallaxBoardId,
    string? ModularKitBoardId,
    string? WallpaperBoardId = null);

/// <summary>
/// Catálogo canônico do elenco da repaginação Toon 2D (Programa Toon 2D, pacote TA-01).
/// Fonte de verdade para nomes, papéis, ilhas, proporções jogáveis e paletas medidas nas pranchas de <c>docs/toons</c>
/// (a do Lucas, nas poses ilustradas: DEC-10).
/// Decisões ainda abertas ficam registradas em <c>docs/toon2d/00_CARTA_DO_PROGRAMA.md §9</c> (ex.: DEC-01).
/// </summary>
public static class ToonCastCatalog
{
    /// <summary>Altura de referência de um bloco (tile) nas pranchas de fase, em pixels da tela virtual 1280×720.</summary>
    public const int BlockSizePx = 32;

    /// <summary>Largura padrão de uma fase nas pranchas (tiles).</summary>
    public const int PhaseWidthTiles = 160;

    /// <summary>Largura da fase do chefão (x-D): três setores de 32 tiles, com o percurso difícil e a arena (ADR-0032).</summary>
    public const int BossPhaseWidthTiles = 96;

    /// <summary>Largura da arena do chefão: 40 tiles, exatamente uma tela de 1280 px com câmera parada.</summary>
    public const int BossArenaWidthTiles = 40;

    /// <summary>Nível de desafio da fase do chefão (<see cref="ToonPhaseSpec.ChallengeLevel"/>).</summary>
    public const int BossChallengeLevel = 3;

    /// <summary>Altura padrão de uma fase nas pranchas (tiles).</summary>
    public const int PhaseHeightTiles = 24;

    private static readonly uint[] Empty = [];

    public static readonly IReadOnlyList<ToonCharacterSpec> All =
    [
        // ── Protagonistas (prancha de elenco + guias de animação/rigging) ──
        new("lala", "Lalá", "arara-azul exploradora (voa e plana)", ToonRole.Protagonist, 0, 1.5f, 150, true,
            ToonPaletteStatus.MeasuredFromBoard, [0x3578D2, 0xF7C979, 0x6C697E, 0x5F6271],
            ["PR-ELENCO", "PR-RIG-LALA", "PR-SPR-ELENCO", "PR-G3"]),
        new("lucas", "Lucas", "menino explorador de chapéu e mochila", ToonRole.Protagonist, 0, 1.5f, 120, false,
            // Cores das poses ilustradas, em ordem de área: pele, chapéu, bermuda, colete e camisa (DEC-10).
            ToonPaletteStatus.MeasuredFromBoard, [0xC27B4D, 0xD1A86E, 0x5D5939, 0x839148, 0xF6A371],
            ["PR-ELENCO", "PR-RIG-LUCAS", "PR-SPR-ELENCO", "PR-G3"]),
        new("bia", "Bia", "menina leitora de óculos e macacão", ToonRole.Protagonist, 0, 1.4f, 120, false,
            ToonPaletteStatus.MeasuredFromBoard, [0xAB69C5, 0xFABD29, 0x2B1817, 0x9F6A48, 0x833F30],
            ["PR-ELENCO", "PR-RIG-BIA", "PR-SPR-ELENCO", "PR-G3"]),
        new("tico", "Tico", "tucano de lenço, anfitrião da Ilha 1", ToonRole.Protagonist, 0, 1.5f, 120, false,
            ToonPaletteStatus.MeasuredFromBoard, [0x252834, 0xFE8B14, 0xF5EB8B],
            ["PR-ELENCO", "PR-RIG-TICO", "PR-SPR-ELENCO", "PR-G3"]),

        // ── Anfitriões das ilhas 2–5 (Tico acumula o papel na Ilha 1) ──
        new("caju_sapo", "Caju Sapo", "sapo anfitrião da floresta", ToonRole.IslandHost, 2, 0f, 0, false,
            ToonPaletteStatus.Pending, Empty, ["PR-ANF"]),
        new("dona_capivara", "Dona Capivara", "capivara sanfoneira do arraial", ToonRole.IslandHost, 3, 0f, 0, false,
            ToonPaletteStatus.Pending, Empty, ["PR-ANF"]),
        new("pipoca", "Pipoca", "boto-cor-de-rosa brincalhão", ToonRole.IslandHost, 4, 0f, 0, false,
            ToonPaletteStatus.Pending, Empty, ["PR-ANF"]),
        new("saci", "Saci", "saci-pererê contador de adivinhas", ToonRole.IslandHost, 5, 0f, 0, false,
            ToonPaletteStatus.Pending, Empty, ["PR-ANF"]),
        new("boi_estrela", "Boi Estrela", "boi-bumbá do terreiro", ToonRole.IslandHost, 5, 0f, 0, false,
            ToonPaletteStatus.Pending, Empty, ["PR-ANF"]),

        // ── Sub-chefes das fases extras (prancha "capangas") ──
        new("beto_betoneira", "Beto Betoneira", "pedreiro com betoneira", ToonRole.SubBoss, 1, 0f, 0, false,
            ToonPaletteStatus.Pending, Empty, ["PR-CAP", "PR-SPR-CAP", "PR-C1-INIMIGOS", "PR-RIG-SUB1"]),
        new("ze_faisca", "Zé Faísca", "operador de garra mecânica com abafador", ToonRole.SubBoss, 2, 0f, 0, false,
            ToonPaletteStatus.Pending, Empty, ["PR-CAP", "PR-SPR-CAP", "PR-C2-INIMIGOS", "PR-RIG-SUB2"]),
        new("tio_tedio", "Tio Tédio", "o fiscal do psiu, de apito e placa de proibido", ToonRole.SubBoss, 3, 0f, 0, false,
            ToonPaletteStatus.Pending, Empty, ["PR-CAP", "PR-SPR-CAP", "PR-C3-INIMIGOS", "PR-RIG-SUB3"]),
        new("nando_nuvem_suja", "Nando Nuvem-Suja", "piloto de mochila a jato fumacenta", ToonRole.SubBoss, 4, 0f, 0, false,
            ToonPaletteStatus.Pending, Empty, ["PR-CAP", "PR-SPR-CAP", "PR-C4-INIMIGOS", "PR-RIG-SUB4"]),
        new("zuzu_zumbido", "Zuzu Zumbido", "patinador do megafone e dos panfletos", ToonRole.SubBoss, 5, 0f, 0, false,
            ToonPaletteStatus.Pending, Empty, ["PR-CAP", "PR-SPR-CAP", "PR-C5-INIMIGOS", "PR-RIG-SUB5"]),
        new("robo_cofre", "Robô-Cofre", "cofre gigante de pernas mecânicas que guarda o saguão da torre", ToonRole.SubBoss, 6, 0f, 0, false,
            ToonPaletteStatus.Pending, Empty, ["PR-F6B"]),

        // ── Chefes das ilhas (nomes idênticos ao BossLoreCatalog) ──
        new("murilo_muro_alto", "Murilo Muro-Alto", "chefe da Praia das Vogais", ToonRole.IslandBoss, 1, 0f, 0, false,
            ToonPaletteStatus.Pending, Empty, ["PR-CHF", "PR-SPR-CHF", "PR-C1-INIMIGOS", "PR-G2", "PR-RIG-CHF1"]),
        new("coronel_bento_bauxita", "Coronel Bento Bauxita", "chefe da Floresta Amazônica", ToonRole.IslandBoss, 2, 0f, 0, false,
            ToonPaletteStatus.Pending, Empty, ["PR-CHF", "PR-SPR-CHF", "PR-G2", "PR-RIG-CHF2"]),
        new("condessa_clotilde", "Condessa Clotilde Sem-Ritmo", "chefe do Arraial Junino", ToonRole.IslandBoss, 3, 0f, 0, false,
            ToonPaletteStatus.Pending, Empty, ["PR-CHF", "PR-SPR-CHF", "PR-G2", "PR-RIG-CHF3"]),
        new("capitao_escoria", "Capitão Escória", "chefe do Rio dos Botos", ToonRole.IslandBoss, 4, 0f, 0, false,
            ToonPaletteStatus.Pending, Empty, ["PR-CHF", "PR-SPR-CHF", "PR-C4-INIMIGOS", "PR-G2", "PR-RIG-CHF4"]),
        new("dr_espelho_torto", "Dr. Espelho-Torto", "chefe do Sítio do Folclore", ToonRole.IslandBoss, 5, 0f, 0, false,
            ToonPaletteStatus.Pending, Empty, ["PR-CHF", "PR-SPR-CHF", "PR-C5-INIMIGOS", "PR-G2", "PR-RIG-CHF5"]),

        // ── Chefe final (Ilha 6) ──
        new("barao_aurelio", "Barão Aurélio Mudo-Ouro", "barão das moedas e dos cofres (chefe final)", ToonRole.FinalBoss, 6, 0f, 0, false,
            ToonPaletteStatus.Pending, Empty, ["PR-CHF-FINAL", "PR-SPR-CHF-FINAL", "PR-C6-NPCS-FORTES", "PR-C6-INIMIGOS", "PR-G2", "PR-RIG-CHF6-E2", "PR-RIG-CHF6-E3"]),
        new("cofre_aranha", "Cofre-Aranha Dourado", "máquina-cofre de pernas mecânicas do Barão", ToonRole.FinalBoss, 6, 0f, 0, false,
            ToonPaletteStatus.Pending, Empty, ["PR-CHF-FINAL", "PR-SPR-CHF-FINAL", "PR-RIG-CHF6-E1", "PR-RIG-CHF6-E2"]),
    ];

    public static readonly IReadOnlyList<ToonIslandRoster> Islands =
    [
        new(1, "Praia das Vogais", ["tico"], "beto_betoneira", ["murilo_muro_alto"],
            [
                new("1-A", "Orla das Jangadas", 0, "PR-F1A"),
                new("1-B", "Dunas do Vento Cantante", 1, "PR-F1B"),
                new("1-C", "Escadaria do Farol Cercado", 2, "PR-F1C"),
                new("1-D", "O Canteiro do Muro-Alto", BossChallengeLevel, null, BossPhaseWidthTiles),
            ],
            "PR-PLX-1", "PR-B1", "PR-PAISAGEM-1"),
        new(2, "Floresta Amazônica", ["caju_sapo"], "ze_faisca", ["coronel_bento_bauxita"],
            [
                new("2-A", "Passarelas das Samaúmas", 0, "PR-F2A"),
                new("2-B", "Jardim das Vitórias-Régias", 1, "PR-F2B"),
                new("2-C", "A Clareira das Máquinas", 2, "PR-F2C"),
                new("2-D", "A Mina Vermelha do Coronel", BossChallengeLevel, null, BossPhaseWidthTiles),
            ],
            "PR-PLX-2", "PR-B2", "PR-PAISAGEM-2"),
        new(3, "Arraial Junino", ["dona_capivara"], "tio_tedio", ["condessa_clotilde"],
            [
                new("3-A", "Ladeira das Bandeirinhas", 0, "PR-F3A"),
                new("3-B", "Noite do Forró Encantado", 1, "PR-F3B"),
                new("3-C", "O Coreto do Grande Forró", 2, "PR-F3C"),
                new("3-D", "O Salão do Silêncio", BossChallengeLevel, null, BossPhaseWidthTiles),
            ],
            "PR-PLX-3", "PR-B3", "PR-PAISAGEM-3"),
        new(4, "Rio dos Botos", ["pipoca"], "nando_nuvem_suja", ["capitao_escoria"],
            [
                new("4-A", "As Palafitas dos Pescadores", 0, "PR-F4A"),
                new("4-B", "As Correntes do Rio Silencioso", 1, "PR-F4B"),
                new("4-C", "O Dique das Águas Presas", 2, "PR-F4C"),
                new("4-D", "O Casco do Escória", BossChallengeLevel, null, BossPhaseWidthTiles),
            ],
            "PR-PLX-4", "PR-B4", "PR-PAISAGEM-4"),
        new(5, "Sítio do Folclore", ["saci", "boi_estrela"], "zuzu_zumbido", ["dr_espelho_torto"],
            [
                new("5-A", "Estrada dos Ipês e Moinhos", 0, "PR-F5A"),
                new("5-B", "O Bosque das Sombras e Boatos", 1, "PR-F5B"),
                new("5-C", "O Grande Terreiro do Boi Estrela", 2, "PR-F5C"),
                new("5-D", "O Dirigível dos Boatos", BossChallengeLevel, null, BossPhaseWidthTiles),
            ],
            "PR-PLX-5", "PR-B5", "PR-PAISAGEM-5"),
        new(6, "A Torre Cifra-Cinza", [], "robo_cofre", ["barao_aurelio", "cofre_aranha"],
            [
                new("6-A", "A Base da Torre Cifra-Cinza", 0, "PR-F6A"),
                new("6-B", "O Saguão das Engrenagens e o Robô-Cofre", 1, "PR-F6B"),
                new("6-C", "A Subida da Torre", 2, "PR-F6C"),
                new("6-D", "O Topo da Torre", BossChallengeLevel, null, BossPhaseWidthTiles),
            ],
            "PR-PLX-6", "PR-B6", "PR-PAISAGEM-6"),
    ];

    /// <summary>Os quatro protagonistas jogáveis, na ordem da prancha de elenco.</summary>
    public static IReadOnlyList<ToonCharacterSpec> Protagonists { get; } =
        All.Where(c => c.Role == ToonRole.Protagonist).ToArray();

    /// <summary>Retorna a ficha pela chave ou lança <see cref="KeyNotFoundException"/> (chaves são contrato de assets).</summary>
    public static ToonCharacterSpec Get(string key) =>
        TryGet(key, out var spec) ? spec : throw new KeyNotFoundException($"Personagem Toon desconhecido: '{key}'.");

    public static bool TryGet(string key, out ToonCharacterSpec spec)
    {
        foreach (var c in All)
        {
            if (string.Equals(c.Key, key, StringComparison.Ordinal))
            {
                spec = c;
                return true;
            }
        }

        spec = null!;
        return false;
    }

    /// <summary>Retorna a folha de chamada da ilha (1–6) ou <c>null</c>.</summary>
    public static ToonIslandRoster? RosterFor(int islandId) =>
        Islands.FirstOrDefault(r => r.IslandId == islandId);

    /// <summary>Todas as fases desenhadas ou planejadas, em ordem de ilha.</summary>
    public static IEnumerable<ToonPhaseSpec> AllPhases() => Islands.SelectMany(r => r.Phases);
}
