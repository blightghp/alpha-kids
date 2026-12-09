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
/// Registro canônico das 60 pranchas de <c>docs/toons</c> (pacote TA-00 — higiene de fontes de arte).
/// Toda prancha nova deve ser registrada aqui; o teste de repositório falha se existir arquivo não registrado
/// ou se o formato real divergir do declarado neste registro.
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

        // ── Parallax por ilha (JPEG reais) ──
        new("PR-PLX-1", "parallax_ilha1.jpg", "Camadas de parallax — Ilha 1", ToonBoardKind.Parallax, ToonImageFormat.Jpeg),
        new("PR-PLX-2", "parallax_ilha2.jpg", "Camadas de parallax — Ilha 2", ToonBoardKind.Parallax, ToonImageFormat.Jpeg),
        new("PR-PLX-3", "parallax_ilha3.jpg", "Camadas de parallax — Ilha 3", ToonBoardKind.Parallax, ToonImageFormat.Jpeg),
        new("PR-PLX-4", "parallax_ilha4.jpg", "Camadas de parallax — Ilha 4", ToonBoardKind.Parallax, ToonImageFormat.Jpeg),
        new("PR-PLX-5", "parallax_ilha5.jpg", "Camadas de parallax — Ilha 5", ToonBoardKind.Parallax, ToonImageFormat.Jpeg),
        new("PR-PLX-6", "parallax_ilha6_segredo.jpg", "Camadas de parallax — Ilha 6 (segredo)", ToonBoardKind.Parallax, ToonImageFormat.Jpeg),

        // ── Kits globais (WebP com extensão .jpg) ──
        new("PR-G1", "Prancha_global1 - kit universal.jpg", "Kit universal: coletáveis, checkpoints e blocos", ToonBoardKind.UiKit, ToonImageFormat.WebP),
        new("PR-G2", "Prancha Global 2 (Atlas Bursts de VFX).jpg", "Atlas de explosões/bursts de VFX", ToonBoardKind.VfxAtlas, ToonImageFormat.WebP),
        new("PR-G3", "Prancha Global 3 (HUD, Retratos Circulares e Controles Touch).jpg", "HUD, retratos circulares e controles touch", ToonBoardKind.UiKit, ToonImageFormat.WebP),

        // ── Kits modulares 32×32 por ilha (WebP com extensão .jpg) ──
        new("PR-B1", "Prancha B1 (Kit Modular — Ilha 1 Praia das Vogais).jpg", "Kit modular 32×32 — Ilha 1", ToonBoardKind.ModularKit, ToonImageFormat.WebP),
        new("PR-B2", "Prancha B2 (Kit Modular — Ilha 2 Floresta Amazônica).jpg", "Kit modular 32×32 — Ilha 2", ToonBoardKind.ModularKit, ToonImageFormat.WebP),
        new("PR-B3", "Prancha B3 (Kit Modular — Ilha 3 Arraial Junino).jpg", "Kit modular 32×32 — Ilha 3", ToonBoardKind.ModularKit, ToonImageFormat.WebP),
        new("PR-B4", "Prancha B4 (Kit Modular — Ilha 4 Rio dos Botos).jpg", "Kit modular 32×32 — Ilha 4", ToonBoardKind.ModularKit, ToonImageFormat.WebP),
        new("PR-B5", "Prancha B5 (Kit Modular — Ilha 5 Sítio do Folclore).jpg", "Kit modular 32×32 — Ilha 5", ToonBoardKind.ModularKit, ToonImageFormat.WebP),
        new("PR-B6", "Prancha B6 (Kit Modular — Ilha 6 A Torre Cifra-Cinza).jpg", "Kit modular 32×32 — Ilha 6", ToonBoardKind.ModularKit, ToonImageFormat.WebP),

        // ── Inimigos comuns, NPCs amigos e projéteis de chefes (WebP com extensão .jpeg/.jpg) ──
        new("PR-BLOCO-C", "Bloco C (Pranchas de Inimigos Comuns e Projéteis de Chefes).jpeg", "Inimigos comuns, ajudantes e projéteis de chefes", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.WebP),
        new("PR-C1-AMIGOS", "Prancha C1 (Kit NPCs amigos — Ilha 5).jpg", "Kit NPCs amigos — Ilha 1 (arquivo rotulado Ilha 5)", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.WebP),
        new("PR-C1-INIMIGOS", "Prancha C1 (Kit inimigos — Ilha 5).jpg", "Kit inimigos — Ilha 1 (arquivo rotulado Ilha 5)", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.WebP),
        new("PR-C2-AMIGOS", "Prancha C2 (Kit NPCs amigos — Ilha 2).jpg", "Kit NPCs amigos — Ilha 2", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.WebP),
        new("PR-C2-INIMIGOS", "Prancha C2 (Kit inimigos — Ilha 2).jpg", "Kit inimigos — Ilha 2", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.WebP),
        new("PR-C3-AMIGOS", "Prancha C3 (Kit NPCs amigos — Ilha 3).jpg", "Kit NPCs amigos — Ilha 3", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.WebP),
        new("PR-C3-INIMIGOS", "Prancha C3 (Kit inimigos — Ilha 3).jpg", "Kit inimigos — Ilha 3", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.WebP),
        new("PR-C4-AMIGOS", "Prancha C4 (Kit NPCs amigos — Ilha 4).jpg", "Kit NPCs amigos — Ilha 4", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.WebP),
        new("PR-C4-INIMIGOS", "Prancha C4 (Kit inimigos — Ilha 4).jpg", "Kit inimigos — Ilha 4", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.WebP),
        new("PR-C5-AMIGOS", "Prancha C5 (Kit NPCs amigos — Ilha 5).jpg", "Kit NPCs amigos — Ilha 5", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.WebP),
        new("PR-C5-INIMIGOS", "Prancha C5 (Kit inimigos — Ilha 5).jpg", "Kit inimigos — Ilha 5", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.WebP),
        new("PR-C6-NPCS", "Prancha C6 (Kit NPCs — Ilha 6 A Torre Cifra-Cinza).jpg", "Kit NPCs — Ilha 6 (A Torre Cifra-Cinza)", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.WebP),
        new("PR-C6-NPCS-FORTES", "Prancha C6 (Kit NPCs fortes (fases 2 e 3 — Ilha 6 A Torre Cifra-Cinza).jpg", "Kit NPCs fortes (fases 2 e 3) — Ilha 6 (A Torre Cifra-Cinza)", ToonBoardKind.EnemiesAndProjectiles, ToonImageFormat.WebP),

        // ── Esquemas de fase 160×24 tiles (WebP com extensão .jpg, exceto 6-C) ──
        new("PR-F1A", "FASE 1-A ORLA DAS JANGADAS (ILHA 1).jpg", "Fase 1-A: Orla das Jangadas", ToonBoardKind.LevelSchematic, ToonImageFormat.WebP),
        new("PR-F1B", "FASE 1-B DUNAS DO VENTO CANTANTE (ILHA 1).jpg", "Fase 1-B: Dunas do Vento Cantante", ToonBoardKind.LevelSchematic, ToonImageFormat.WebP),
        new("PR-F1C", "FASE 1-C ESCADARIA DO FAROL CERCADO (ILHA 1).jpg", "Fase 1-C: Escadaria do Farol Cercado", ToonBoardKind.LevelSchematic, ToonImageFormat.WebP),
        new("PR-F2A", "FASE 2-A PASSARELAS DAS SAMAÚMAS (ILHA 2).jpg", "Fase 2-A: Passarelas das Samaúmas", ToonBoardKind.LevelSchematic, ToonImageFormat.WebP),
        new("PR-F2B", "FASE 2-B JARDIM DAS VITORIAS-REGIAS (ILHA 2).jpg", "Fase 2-B: Jardim das Vitórias-Régias", ToonBoardKind.LevelSchematic, ToonImageFormat.WebP),
        new("PR-F2C", "FASE 2-C A CLAREIRA DAS MÁQUINAS (ILHA 2).jpg", "Fase 2-C: A Clareira das Máquinas", ToonBoardKind.LevelSchematic, ToonImageFormat.WebP),
        new("PR-F3A", "FASE 3-A LADEIRA DAS BANDEIRINHAS (ILHA 3).jpg", "Fase 3-A: Ladeira das Bandeirinhas", ToonBoardKind.LevelSchematic, ToonImageFormat.WebP),
        new("PR-F3B", "FASE 3-B NOITE DO FORRÓ ENCANTADO (ILHA 3).jpg", "Fase 3-B: Noite do Forró Encantado", ToonBoardKind.LevelSchematic, ToonImageFormat.WebP),
        new("PR-F3C", "FASE 3-C O CORETO DO GRANDE FORRÓ (ILHA 3).jpg", "Fase 3-C: O Coreto do Grande Forró", ToonBoardKind.LevelSchematic, ToonImageFormat.WebP),
        new("PR-F4A", "FASE 4-A AS PALAFITAS DOS PESCADORES (ILHA 4).jpg", "Fase 4-A: As Palafitas dos Pescadores", ToonBoardKind.LevelSchematic, ToonImageFormat.WebP),
        new("PR-F4B", "FASE 4-B AS CORRENTES DO RIO SILENCIOSO (ILHA 4).jpg", "Fase 4-B: As Correntes do Rio Silencioso", ToonBoardKind.LevelSchematic, ToonImageFormat.WebP),
        new("PR-F4C", "FASE 4-C RIO DOS BOTOS (ILHA 4).jpg", "Fase 4-C: O Dique das Águas Presas", ToonBoardKind.LevelSchematic, ToonImageFormat.WebP),
        new("PR-F5A", "FASE 5-A ESTRADA DOS IPÊS E MOINHOS (ILHA 5).jpg", "Fase 5-A: Estrada dos Ipês e Moinhos", ToonBoardKind.LevelSchematic, ToonImageFormat.WebP),
        new("PR-F5B", "FASE 5-B O BOSQUE DAS SOMBRAS E BOATOS (ILHA 5).jpg", "Fase 5-B: O Bosque das Sombras e Boatos", ToonBoardKind.LevelSchematic, ToonImageFormat.WebP),
        new("PR-F5C", "FASE 5-C O GRANDE TERREIRO DO BOI ESTRELA (ILHA 5).jpg", "Fase 5-C: O Grande Terreiro do Boi Estrela", ToonBoardKind.LevelSchematic, ToonImageFormat.WebP),
        new("PR-F6A", "FASE 6-A A BASE DA TORRE CIFRA-CINZA - ILHA 6.jpg", "Fase 6-A: A Base da Torre Cifra-Cinza", ToonBoardKind.LevelSchematic, ToonImageFormat.WebP),
        new("PR-F6B", "FASE 6-B O SAGUÃO DAS ENGRENAGENS E O ROBÔ-COFRE - ILHA 6.jpg", "Fase 6-B: O Saguão das Engrenagens e o Robô-Cofre", ToonBoardKind.LevelSchematic, ToonImageFormat.WebP),
        new("PR-F6C", "FASE 6-C O PÁTIO DAS ENGRENAGENS MUDAS - ILHA 6.jpg", "Fase 6-C: O Pátio das Engrenagens Mudas", ToonBoardKind.LevelSchematic, ToonImageFormat.Jpeg),
        new("PR-F6C-BOSS", "FASE 6-C CONFRONTO FINAL - ILHA 6.jpg", "Fase 6-C: Confronto Final", ToonBoardKind.LevelSchematic, ToonImageFormat.WebP),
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
