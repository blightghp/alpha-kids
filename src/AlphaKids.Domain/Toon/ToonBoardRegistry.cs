using System.Text;

namespace AlphaKids.Domain.Toon;

/// <summary>Categoria de uma prancha de referência de arte em <c>docs/toons</c>.</summary>
public enum ToonBoardKind
{
    Character = 0,
    AnimationGuide = 1,
    SpriteSheet = 2,
    UiKit = 3,
    VfxAtlas = 4,
    ModularKit = 5,
    Parallax = 6,
    LevelSchematic = 7,
    EnemiesAndProjectiles = 8,
}

/// <summary>Formato real de um arquivo de imagem, detectado pela assinatura binária (magic bytes) — nunca pela extensão.</summary>
public enum ToonImageFormat
{
    Unknown = 0,
    Jpeg = 1,
    Png = 2,
    WebP = 3,
}

/// <summary>Uma prancha de referência versionada, com ID estável usado em toda a rastreabilidade (spec → asset → código → teste).</summary>
/// <param name="Id">ID estável (ex.: <c>PR-G3</c>).</param>
/// <param name="FileName">Nome exato do arquivo em <c>docs/toons</c>.</param>
/// <param name="Title">O que a prancha define.</param>
/// <param name="Kind">Categoria.</param>
/// <param name="ActualFormat">Formato real conferido por assinatura binária (auditoria TA-00).</param>
public sealed record ToonBoardSpec(string Id, string FileName, string Title, ToonBoardKind Kind, ToonImageFormat ActualFormat)
{
    /// <summary>Formato que a extensão do arquivo promete.</summary>
    public ToonImageFormat DeclaredFormat => ToonImageSignature.FromExtension(FileName);

    /// <summary>Verdadeiro quando a extensão mente sobre o conteúdo (ex.: WebP salvo como <c>.jpg</c>).</summary>
    public bool IsMislabeled => DeclaredFormat != ActualFormat;
}

/// <summary>
/// Registro canônico das 89 pranchas de <c>docs/toons</c> (mantidas localmente em <c>.gitignore</c>, fora do
/// repositório remoto/CI) — 100% em JPEG real (incluindo os 13 guias de animação de chefes e sub-chefes, os 6
/// wallpapers animados de tela inicial, os esquemas 6-A/6-B e os 11 modelos repaginados de telas de sistema, mapas
/// internos das 6 ilhas e prêmio do baú; pacotes
/// TA-00 / DEC-02 e DEC-05 concluídos). Toda prancha nova deve ser registrada aqui; no ambiente local com
/// <c>docs/toons</c>, o teste de repositório falha se existir arquivo não registrado, extensão mentirosa
/// (<see cref="ToonBoardSpec.IsMislabeled"/>) ou formato real divergente.
/// </summary>
public static class ToonBoardRegistry
{
    public static readonly IReadOnlyList<ToonBoardSpec> All =
    [
        // ── Elenco, guias de animação e sprites (JPEG reais) ──
        new("PR-ELENCO", "personagens_jogaveis.jpg", "Protagonistas jogáveis: proporções, silhuetas e paleta", ToonBoardKind.Character, ToonImageFormat.Jpeg),
        new("PR-SPR-ELENCO", "sprites_e_rigging_personagens_jogaveis.jpg", "Sprites e rigging dos protagonistas", ToonBoardKind.SpriteSheet, ToonImageFormat.Jpeg),
        new("PR-RIG-LALA", "guia_animacao_lala.jpg", "Guia de animação da Lalá (voo, coyote time 150 ms)", ToonBoardKind.AnimationGuide, ToonImageFormat.Jpeg),
        new("PR-RIG-LUCAS", "guia_animacao_lucas.jpg", "Guia de animação do Lucas", ToonBoardKind.AnimationGuide, ToonImageFormat.Jpeg),
        new("PR-RIG-BIA", "guia_animacao_bia.jpg", "Guia de animação da Bia", ToonBoardKind.AnimationGuide, ToonImageFormat.Jpeg),
        new("PR-RIG-TICO", "guia_animacao_tico.jpg", "Guia de animação do Tico", ToonBoardKind.AnimationGuide, ToonImageFormat.Jpeg),
        new("PR-ANF", "anfitrioes_das_ilhas.jpg", "Anfitriões das ilhas", ToonBoardKind.Character, ToonImageFormat.Jpeg),
        new("PR-CAP", "capangas.jpg", "Sub-chefes das fases extras (Ilhas 1–5)", ToonBoardKind.Character, ToonImageFormat.Jpeg),
        new("PR-SPR-CAP", "sprites_capangas.jpg", "Sprites dos sub-chefes", ToonBoardKind.SpriteSheet, ToonImageFormat.Jpeg),
        new("PR-CHF", "chefes.jpg", "Chefes das Ilhas 1–5", ToonBoardKind.Character, ToonImageFormat.Jpeg),
        new("PR-SPR-CHF", "sprites_chefes.jpg", "Sprites dos chefes", ToonBoardKind.SpriteSheet, ToonImageFormat.Jpeg),
        new("PR-CHF-FINAL", "chefe_final.jpg", "Chefe final (Ilha 6)", ToonBoardKind.Character, ToonImageFormat.Jpeg),
        new("PR-SPR-CHF-FINAL", "sprites_chefe_final.jpg", "Sprites do chefe final", ToonBoardKind.SpriteSheet, ToonImageFormat.Jpeg),

        // ── Guias de animação individuais dos chefes e sub-chefes, 8 poses cada (JPEG reais) ──
        new("PR-RIG-CHF1", "Prancha de Animação - Chefão 1 (Ilha 1) Murilo Muro-Alto.jpeg", "Guia de animação do chefe Murilo Muro-Alto — Ilha 1", ToonBoardKind.AnimationGuide, ToonImageFormat.Jpeg),
        new("PR-RIG-CHF2", "Prancha de Animação - Chefão 2 (Ilha 2) Coronel Bento Bauxita.jpeg", "Guia de animação do chefe Coronel Bento Bauxita — Ilha 2", ToonBoardKind.AnimationGuide, ToonImageFormat.Jpeg),
        new("PR-RIG-CHF3", "Prancha de Animação - Chefão 3 (Ilha 3) Condessa Clotilde.jpeg", "Guia de animação da chefe Condessa Clotilde — Ilha 3", ToonBoardKind.AnimationGuide, ToonImageFormat.Jpeg),
        new("PR-RIG-CHF4", "Prancha de Animação - Chefão 4 (Ilha 4) Capitão Escória.jpeg", "Guia de animação do chefe Capitão Escória — Ilha 4", ToonBoardKind.AnimationGuide, ToonImageFormat.Jpeg),
        new("PR-RIG-CHF5", "Prancha de Animação - Chefão 5 (Ilha 5) Doutor Espelho-Torto.jpeg", "Guia de animação do chefe Doutor Espelho-Torto — Ilha 5", ToonBoardKind.AnimationGuide, ToonImageFormat.Jpeg),
        new("PR-RIG-CHF6-E1", "Prancha de Animação - Chefão 6 (Ilha 6) Cofre-Aranha Dourado.jpeg", "Guia de animação do Cofre-Aranha Dourado — Ilha 6, encontro 1", ToonBoardKind.AnimationGuide, ToonImageFormat.Jpeg),
        new("PR-RIG-CHF6-E2", "Prancha de Animação - Chefão 6 (Ilha 6) -Encontro 2 - Barão Aurélio Mudo-Ouro no Cofre-Aranha Dourado.jpeg", "Guia de animação do Barão Aurélio no Cofre-Aranha — Ilha 6, encontro 2", ToonBoardKind.AnimationGuide, ToonImageFormat.Jpeg),
        new("PR-RIG-CHF6-E3", "Prancha de Animação - Chefão 6 (Ilha 6) -Encontro Final - Barão Aurélio Mudo-Ouro.jpeg", "Guia de animação do Barão Aurélio — Ilha 6, encontro final", ToonBoardKind.AnimationGuide, ToonImageFormat.Jpeg),
        new("PR-RIG-SUB1", "Prancha de Animação - Sub-chefe 1 (Ilha 1) Beto Betoneira.jpeg", "Guia de animação do sub-chefe Beto Betoneira — Ilha 1", ToonBoardKind.AnimationGuide, ToonImageFormat.Jpeg),
        new("PR-RIG-SUB2", "Prancha de Animação - Sub-chefe 2 (Ilha 2) Ze Faisca.jpeg", "Guia de animação do sub-chefe Zé Faísca — Ilha 2", ToonBoardKind.AnimationGuide, ToonImageFormat.Jpeg),
        new("PR-RIG-SUB3", "Prancha de Animação - Sub-chefe 3 (Ilha 3) Tio Tedio.jpeg", "Guia de animação do sub-chefe Tio Tédio — Ilha 3", ToonBoardKind.AnimationGuide, ToonImageFormat.Jpeg),
        new("PR-RIG-SUB4", "Prancha de Animação - Sub-chefe 4 (Ilha 4) Nando Nuvem-Suja.jpeg", "Guia de animação do sub-chefe Nando Nuvem-Suja — Ilha 4", ToonBoardKind.AnimationGuide, ToonImageFormat.Jpeg),
        new("PR-RIG-SUB5", "Prancha de Animação - Sub-chefe 5 (Ilha 5) Zuzu Zumbido.jpeg", "Guia de animação do sub-chefe Zuzu Zumbido — Ilha 5", ToonBoardKind.AnimationGuide, ToonImageFormat.Jpeg),

        // ── Parallax por ilha (JPEG reais) ──
        new("PR-PLX-1", "parallax_ilha1.jpg", "Camadas de parallax — Ilha 1", ToonBoardKind.Parallax, ToonImageFormat.Jpeg),
        new("PR-PLX-2", "parallax_ilha2.jpg", "Camadas de parallax — Ilha 2", ToonBoardKind.Parallax, ToonImageFormat.Jpeg),
        new("PR-PLX-3", "parallax_ilha3.jpg", "Camadas de parallax — Ilha 3", ToonBoardKind.Parallax, ToonImageFormat.Jpeg),
        new("PR-PLX-4", "parallax_ilha4.jpg", "Camadas de parallax — Ilha 4", ToonBoardKind.Parallax, ToonImageFormat.Jpeg),
        new("PR-PLX-5", "parallax_ilha5.jpg", "Camadas de parallax — Ilha 5", ToonBoardKind.Parallax, ToonImageFormat.Jpeg),
        new("PR-PLX-6", "parallax_ilha6_segredo.jpg", "Camadas de parallax — Ilha 6 (segredo)", ToonBoardKind.Parallax, ToonImageFormat.Jpeg),

        // ── Paisagens / wallpapers animados da tela inicial (16:9 HD, guia de 4 camadas) ──
        new("PR-PAISAGEM-1", "PRANCHA DE PAISAGEM - WALLPAPER ANIMADO (TELA INICIAL) - MODELO ILHA 1.jpeg", "Wallpaper animado (tela inicial) — Ilha 1: Praia das Vogais", ToonBoardKind.Parallax, ToonImageFormat.Jpeg),
        new("PR-PAISAGEM-2", "PRANCHA DE PAISAGEM - WALLPAPER ANIMADO (TELA INICIAL) - MODELO ILHA 2.jpeg", "Wallpaper animado (tela inicial) — Ilha 2: Floresta Amazônica", ToonBoardKind.Parallax, ToonImageFormat.Jpeg),
        new("PR-PAISAGEM-3", "PRANCHA DE PAISAGEM - WALLPAPER ANIMADO (TELA INICIAL) - MODELO ILHA 3.jpeg", "Wallpaper animado (tela inicial) — Ilha 3: Arraial Junino", ToonBoardKind.Parallax, ToonImageFormat.Jpeg),
        new("PR-PAISAGEM-4", "PRANCHA DE PAISAGEM - WALLPAPER ANIMADO (TELA INICIAL) - MODELO ILHA 4.jpeg", "Wallpaper animado (tela inicial) — Ilha 4: Rio dos Botos", ToonBoardKind.Parallax, ToonImageFormat.Jpeg),
        new("PR-PAISAGEM-5", "PRANCHA DE PAISAGEM - WALLPAPER ANIMADO (TELA INICIAL) - MODELO ILHA 5.jpeg", "Wallpaper animado (tela inicial) — Ilha 5: Sítio do Folclore", ToonBoardKind.Parallax, ToonImageFormat.Jpeg),
        new("PR-PAISAGEM-6", "PRANCHA DE PAISAGEM - WALLPAPER ANIMADO (TELA INICIAL) - MODELO ILHA 6.jpeg", "Wallpaper animado (tela inicial pós-campanha) — Ilha 6: A Torre Cifra-Cinza", ToonBoardKind.Parallax, ToonImageFormat.Jpeg),

        // ── Kits globais em alta resolução (JPEG reais) ──
        new("PR-G1", "Kit_universal_1.jpg", "Kit universal: coletáveis, checkpoints e blocos", ToonBoardKind.UiKit, ToonImageFormat.Jpeg),
        new("PR-G2", "Kit_universal_2.jpg", "Atlas de explosões/bursts de VFX e ataques dos vilões", ToonBoardKind.VfxAtlas, ToonImageFormat.Jpeg),
        new("PR-G3", "Kit_universal_3.jpg", "HUD, retratos circulares e controles touch", ToonBoardKind.UiKit, ToonImageFormat.Jpeg),
        new("PR-UI-CONFIG", "NOVO MODELO REPAGINADO - PAINEL DE CONFIGURAÇÕES.jpeg", "Modelo repaginado: Painel de Configurações", ToonBoardKind.UiKit, ToonImageFormat.Jpeg),
        new("PR-UI-MAPA-ILHAS", "NOVO MODELO REPAGINADO - TELA DE MAPA DAS ILHAS (MUNDOS).jpeg", "Modelo repaginado: Mapa das Ilhas (Mundos)", ToonBoardKind.UiKit, ToonImageFormat.Jpeg),
        new("PR-UI-EDUCADOR-RESUMO", "NOVO MODELO REPAGINADO - PAINEL DO EDUCADOR (TELA DE RESUMO).jpeg", "Modelo repaginado: Painel do Educador (Resumo)", ToonBoardKind.UiKit, ToonImageFormat.Jpeg),
        new("PR-UI-EDUCADOR-IA", "NOVO MODELO REPAGINADO - PAINEL DO EDUCADOR (TELA DE SISTEMA DE IA).jpeg", "Modelo repaginado: Painel do Educador (Sistema & IA)", ToonBoardKind.UiKit, ToonImageFormat.Jpeg),
        new("PR-UI-PREMIO-BAU", "NOVO MODELO REPAGINADO - TELA DE PRÊMIO DO BAÚ.jpeg", "Modelo repaginado: Tela de Prêmio do Baú (Resultado)", ToonBoardKind.UiKit, ToonImageFormat.Jpeg),
        new("PR-UI-ILHA-1", "NOVO MODELO REPAGINADO - MAPA INTERNO DA ILHA 1 COM FASES NO MINIGAME INCLUSAS.jpeg", "Modelo repaginado: Mapa Interno da Ilha 1 com Fases do Minigame", ToonBoardKind.UiKit, ToonImageFormat.Jpeg),
        new("PR-UI-ILHA-2", "NOVO MODELO REPAGINADO - MAPA INTERNO DA ILHA 2 COM FASES NO MINIGAME INCLUSAS.jpeg", "Modelo repaginado: Mapa Interno da Ilha 2 com Fases do Minigame", ToonBoardKind.UiKit, ToonImageFormat.Jpeg),
        new("PR-UI-ILHA-3", "NOVO MODELO REPAGINADO - MAPA INTERNO DA ILHA 3 COM FASES NO MINIGAME INCLUSAS.jpeg", "Modelo repaginado: Mapa Interno da Ilha 3 com Fases do Minigame", ToonBoardKind.UiKit, ToonImageFormat.Jpeg),
        new("PR-UI-ILHA-4", "NOVO MODELO REPAGINADO - MAPA INTERNO DA ILHA 4 COM FASES NO MINIGAME INCLUSAS.jpeg", "Modelo repaginado: Mapa Interno da Ilha 4 com Fases do Minigame", ToonBoardKind.UiKit, ToonImageFormat.Jpeg),
        new("PR-UI-ILHA-5", "NOVO MODELO REPAGINADO - MAPA INTERNO DA ILHA 5 COM FASES NO MINIGAME INCLUSAS.jpeg", "Modelo repaginado: Mapa Interno da Ilha 5 com Fases do Minigame", ToonBoardKind.UiKit, ToonImageFormat.Jpeg),
        new("PR-UI-ILHA-6", "NOVO MODELO REPAGINADO - MAPA INTERNO DA ILHA 6 COM FASES NO MINIGAME INCLUSAS.jpeg", "Modelo repaginado: Mapa Interno da Ilha 6 com Fases do Minigame", ToonBoardKind.UiKit, ToonImageFormat.Jpeg),

        // ── Kits modulares 32×32 por ilha (JPEG reais) ──
        new("PR-B1", "Prancha B1 (Kit Modular — Ilha 1 Praia das Vogais).jpeg", "Kit modular 32×32 — Ilha 1", ToonBoardKind.ModularKit, ToonImageFormat.Jpeg),
        new("PR-B2", "Prancha B2 (Kit Modular — Ilha 2 Floresta Amazônica).jpeg", "Kit modular 32×32 — Ilha 2", ToonBoardKind.ModularKit, ToonImageFormat.Jpeg),
        new("PR-B3", "Prancha B3 (Kit Modular — Ilha 3 Arraial Junino).jpeg", "Kit modular 32×32 — Ilha 3", ToonBoardKind.ModularKit, ToonImageFormat.Jpeg),
        new("PR-B4", "Prancha B4 (Kit Modular — Ilha 4 Rio dos Botos).jpeg", "Kit modular 32×32 — Ilha 4", ToonBoardKind.ModularKit, ToonImageFormat.Jpeg),
        new("PR-B5", "Prancha B5 (Kit Modular — Ilha 5 Sítio do Folclore).jpeg", "Kit modular 32×32 — Ilha 5", ToonBoardKind.ModularKit, ToonImageFormat.Jpeg),
        new("PR-B6", "Prancha B6 (Kit Modular — Ilha 6 A Torre Cifra-Cinza).jpeg", "Kit modular 32×32 — Ilha 6", ToonBoardKind.ModularKit, ToonImageFormat.Jpeg),

        // ── Inimigos comuns, NPCs amigos e capangas por ilha (JPEG reais) ──
        new("PR-C1-AMIGOS", "Prancha C1 (Kit NPCs amigos — Ilha 1).jpg", "Kit NPCs amigos — Ilha 1", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.Jpeg),
        new("PR-C1-INIMIGOS", "Prancha C1 (Kit inimigos — Ilha 1).jpeg", "Kit inimigos — Ilha 1", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.Jpeg),
        new("PR-C2-AMIGOS", "Prancha C2 (Kit NPCs amigos — Ilha 2).jpeg", "Kit NPCs amigos — Ilha 2", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.Jpeg),
        new("PR-C2-INIMIGOS", "Prancha C2 (Kit inimigos — Ilha 2).jpeg", "Kit inimigos — Ilha 2", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.Jpeg),
        new("PR-C3-AMIGOS", "Prancha C3 (Kit NPCs amigos — Ilha 3).jpeg", "Kit NPCs amigos — Ilha 3", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.Jpeg),
        new("PR-C3-INIMIGOS", "Prancha C3 (Kit inimigos — Ilha 3).jpeg", "Kit inimigos — Ilha 3", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.Jpeg),
        new("PR-C4-AMIGOS", "Prancha C4 (Kit NPCs amigos — Ilha 4).jpeg", "Kit NPCs amigos — Ilha 4", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.Jpeg),
        new("PR-C4-INIMIGOS", "Prancha C4 (Kit inimigos — Ilha 4).jpeg", "Kit inimigos — Ilha 4", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.Jpeg),
        new("PR-C5-AMIGOS", "Prancha C5 (Kit NPCs amigos — Ilha 5).jpeg", "Kit NPCs amigos — Ilha 5", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.Jpeg),
        new("PR-C5-INIMIGOS", "Prancha C5 (Kit inimigos — Ilha 5).jpeg", "Kit inimigos — Ilha 5", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.Jpeg),
        new("PR-C6-NPCS", "Prancha C6 (Kit NPCs amigos — Ilha 6).jpeg", "Kit NPCs amigos — Ilha 6 (A Torre Cifra-Cinza)", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.Jpeg),
        new("PR-C6-INIMIGOS", "Prancha C6 (Kit Inimigos menores — Ilha 6 A Torre Cifra-Cinza).jpeg", "Kit inimigos menores — Ilha 6 (A Torre Cifra-Cinza)", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.Jpeg),
        new("PR-C6-NPCS-FORTES", "Prancha C6 (Kit Capangas fortes (fases 2 e 3 — Ilha 6 A Torre Cifra-Cinza).jpeg", "Kit capangas fortes (fases 2 e 3) — Ilha 6 (A Torre Cifra-Cinza)", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.Jpeg),

        // ── Esquemas de fase 160×24 tiles (JPEG reais) ──
        new("PR-F1A", "FASE 1-A ORLA DAS JANGADAS (ILHA 1).jpeg", "Fase 1-A: Orla das Jangadas", ToonBoardKind.LevelSchematic, ToonImageFormat.Jpeg),
        new("PR-F1B", "FASE 1-B DUNAS DO VENTO CANTANTE (ILHA 1).jpeg", "Fase 1-B: Dunas do Vento Cantante", ToonBoardKind.LevelSchematic, ToonImageFormat.Jpeg),
        new("PR-F1C", "FASE 1-C ESCADARIA DO FAROL CERCADO (ILHA 1).jpeg", "Fase 1-C: Escadaria do Farol Cercado", ToonBoardKind.LevelSchematic, ToonImageFormat.Jpeg),
        new("PR-F2A", "FASE 2-A PASSARELAS DAS SAMAÚMAS (ILHA 2).jpeg", "Fase 2-A: Passarelas das Samaúmas", ToonBoardKind.LevelSchematic, ToonImageFormat.Jpeg),
        new("PR-F2B", "FASE 2-B JARDIM DAS VITORIAS-REGIAS (ILHA 2).jpeg", "Fase 2-B: Jardim das Vitórias-Régias", ToonBoardKind.LevelSchematic, ToonImageFormat.Jpeg),
        new("PR-F2C", "FASE 2-C A CLAREIRA DAS MÁQUINAS (ILHA 2).jpeg", "Fase 2-C: A Clareira das Máquinas", ToonBoardKind.LevelSchematic, ToonImageFormat.Jpeg),
        new("PR-F3A", "FASE 3-A LADEIRA DAS BANDEIRINHAS (ILHA 3).jpeg", "Fase 3-A: Ladeira das Bandeirinhas", ToonBoardKind.LevelSchematic, ToonImageFormat.Jpeg),
        new("PR-F3B", "FASE 3-B NOITE DO FORRÓ ENCANTADO (ILHA 3).jpeg", "Fase 3-B: Noite do Forró Encantado", ToonBoardKind.LevelSchematic, ToonImageFormat.Jpeg),
        new("PR-F3C", "FASE 3-C O CORETO DO GRANDE FORRÓ (ILHA 3).jpeg", "Fase 3-C: O Coreto do Grande Forró", ToonBoardKind.LevelSchematic, ToonImageFormat.Jpeg),
        new("PR-F4A", "FASE 4-A AS PALAFITAS DOS PESCADORES (ILHA 4).jpeg", "Fase 4-A: As Palafitas dos Pescadores", ToonBoardKind.LevelSchematic, ToonImageFormat.Jpeg),
        new("PR-F4B", "FASE 4-B AS CORRENTES DO RIO SILENCIOSO (ILHA 4).jpeg", "Fase 4-B: As Correntes do Rio Silencioso", ToonBoardKind.LevelSchematic, ToonImageFormat.Jpeg),
        new("PR-F4C", "FASE 4-C RIO DOS BOTOS (ILHA 4).jpeg", "Fase 4-C: O Dique das Águas Presas", ToonBoardKind.LevelSchematic, ToonImageFormat.Jpeg),
        new("PR-F5A", "FASE 5-A ESTRADA DOS IPÊS E MOINHOS (ILHA 5).jpeg", "Fase 5-A: Estrada dos Ipês e Moinhos", ToonBoardKind.LevelSchematic, ToonImageFormat.Jpeg),
        new("PR-F5B", "FASE 5-B O BOSQUE DAS SOMBRAS E BOATOS (ILHA 5).jpeg", "Fase 5-B: O Bosque das Sombras e Boatos", ToonBoardKind.LevelSchematic, ToonImageFormat.Jpeg),
        new("PR-F5C", "FASE 5-C O GRANDE TERREIRO DO BOI ESTRELA (ILHA 5).jpeg", "Fase 5-C: O Grande Terreiro do Boi Estrela", ToonBoardKind.LevelSchematic, ToonImageFormat.Jpeg),
        new("PR-F6A", "FASE 6-A BASE DA TORRE CIFRA-CINZA (ILHA 6).jpeg", "Fase 6-A: A Base da Torre Cifra-Cinza", ToonBoardKind.LevelSchematic, ToonImageFormat.Jpeg),
        new("PR-F6B", "FASE 6-B O SAGUÃO DAS ENGRENAGENS E O ROBÔ-COFRE (ILHA 6).jpeg", "Fase 6-B: O Saguão das Engrenagens e o Robô-Cofre", ToonBoardKind.LevelSchematic, ToonImageFormat.Jpeg),
        new("PR-F6C", "FASE 6-C CONFRONTO FINAL (ILHA 6).jpeg", "Fase 6-C: Confronto Final", ToonBoardKind.LevelSchematic, ToonImageFormat.Jpeg),
    ];

    public static bool Contains(string id) => TryGet(id, out _);

    public static bool TryGet(string id, out ToonBoardSpec board)
    {
        foreach (var b in All)
        {
            if (string.Equals(b.Id, id, StringComparison.Ordinal))
            {
                board = b;
                return true;
            }
        }

        board = null!;
        return false;
    }

    /// <summary>Procura pelo nome de arquivo, tolerando diferenças de normalização Unicode (NFC/NFD) entre sistemas de arquivos.</summary>
    public static ToonBoardSpec? FindByFileName(string fileName)
    {
        var wanted = fileName.Normalize(NormalizationForm.FormC);
        return All.FirstOrDefault(b => string.Equals(b.FileName.Normalize(NormalizationForm.FormC), wanted, StringComparison.Ordinal));
    }
}

/// <summary>Detecção de formato de imagem por assinatura binária (usada no registro de pranchas e na validação do pipeline de assets).</summary>
public static class ToonImageSignature
{
    /// <summary>Número mínimo de bytes iniciais necessários para <see cref="Detect"/>.</summary>
    public const int HeaderLength = 12;

    public static ToonImageFormat Detect(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
            return ToonImageFormat.Jpeg;

        if (header.Length >= 8
            && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
            && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
        {
            return ToonImageFormat.Png;
        }

        if (header.Length >= 12
            && header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F'
            && header[8] == (byte)'W' && header[9] == (byte)'E' && header[10] == (byte)'B' && header[11] == (byte)'P')
        {
            return ToonImageFormat.WebP;
        }

        return ToonImageFormat.Unknown;
    }

    /// <summary>Formato prometido pela extensão do arquivo.</summary>
    public static ToonImageFormat FromExtension(string fileName)
    {
        var ext = Path.GetExtension(fileName);
        if (ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) || ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase))
            return ToonImageFormat.Jpeg;
        if (ext.Equals(".png", StringComparison.OrdinalIgnoreCase))
            return ToonImageFormat.Png;
        if (ext.Equals(".webp", StringComparison.OrdinalIgnoreCase))
            return ToonImageFormat.WebP;
        return ToonImageFormat.Unknown;
    }
}
