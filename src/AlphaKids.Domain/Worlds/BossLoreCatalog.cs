namespace AlphaKids.Domain.Worlds;

/// <summary>
/// Comedic, zero-violence villain vignette introducing each island's culminating <see cref="StageNodeKind.BossGate"/>
/// (Stage P-05, Doc 01 §3, Doc 09 §1 &amp; §4.2), preparing the narrative arc of <i>As Ilhas de Pindorama Sonora</i>.
/// </summary>
public sealed record BossLoreVignette(
    int WorldId,
    string VillainKey,
    string VillainName,
    string VillainTitle,
    uint AccentColorHex,
    string IntroBanner,
    string IntroSpeech,
    string VictoryRetreatLine);

/// <summary>Canonical comedic vignettes for the 5 BossGate stages across Islands 1–5.</summary>
public static class BossLoreCatalog
{
    public static readonly IReadOnlyList<BossLoreVignette> All =
    [
        new(
            WorldId: 1,
            VillainKey: "murilo",
            VillainName: "Murilo Muro-Alto",
            VillainTitle: "Chefe das Muretas do Consórcio Cifra-Cinza",
            AccentColorHex: 0xE67E22,
            IntroBanner: "Murilo tentou tampar o Farol das Vogais com placas cinzas! Vamos ler e devolver a luz!",
            IntroSpeech: "Olha quem chegou: o atrapalhado Murilo Muro-Alto tentou tampar as vogais do Farol! Vamos responder com calma para devolver todas as cores da praia!",
            VictoryRetreatLine: "Murilo tropeçou no próprio megafone e recuou soltando confete colorido! O Farol das Vogais brilha de novo!"),
        new(
            WorldId: 2,
            VillainKey: "bauxita",
            VillainName: "Coronel Bento Bauxita",
            VillainTitle: "Construtor Barulhento da Floresta",
            AccentColorHex: 0xC07B32,
            IntroBanner: "Coronel Bauxita embaralhou as placas da Grande Samaúma! Vamos organizar as sílabas!",
            IntroSpeech: "O Coronel Bento Bauxita misturou as placas da Grande Samaúma! Mostre o poder das consoantes e sílabas para fazer a floresta cantar!",
            VictoryRetreatLine: "A máquina do Coronel Bauxita soltou bolhas de sabão e flores de ipê! A Grande Samaúma voltou a brilhar!"),
        new(
            WorldId: 3,
            VillainKey: "clotilde",
            VillainName: "Condessa Clotilde Sem-Ritmo",
            VillainTitle: "Fiscal do Silêncio no Arraial",
            AccentColorHex: 0x9B59B6,
            IntroBanner: "Condessa Clotilde quis desligar o forró e esconder as palavras do Arraial! Vamos ler juntos!",
            IntroSpeech: "A Condessa Clotilde Sem-Ritmo tentou esconder as palavras da festa junina! Leia cada desafio para a sanfona da Dona Capivara voltar a tocar!",
            VictoryRetreatLine: "A peruca-metrônomo da Condessa Clotilde começou a dançar xote! O Arraial explodiu em cores e música!"),
        new(
            WorldId: 4,
            VillainKey: "escoria",
            VillainName: "Capitão Escória",
            VillainTitle: "Comandante da Barcaça Borbulha",
            AccentColorHex: 0x2E86AB,
            IntroBanner: "Capitão Escória tentou esconder os dígrafos nas comportas do rio! Vamos abrir as águas!",
            IntroSpeech: "O Capitão Escória trancou as placas de dígrafos no Encontro das Águas! Desvende cada som para o Pipoca voltar a dar piruetas no rio!",
            VictoryRetreatLine: "O papagaio de lata do Capitão Escória aplaudiu você e a barcaça virou um jardim flutuante! O rio está cristalino!"),
        new(
            WorldId: 5,
            VillainKey: "espelho",
            VillainName: "Dr. Espelho-Torto",
            VillainTitle: "Inventor das Placas Trocadas",
            AccentColorHex: 0x6C5CE7,
            IntroBanner: "Dr. Espelho-Torto espalhou boatos e frases embaralhadas no Sítio! Vamos revelar a verdade!",
            IntroSpeech: "O Dr. Espelho-Torto embaralhou as histórias do Sítio do Folclore! Leia as frases com atenção ao lado do Saci e do Boi Estrela!",
            VictoryRetreatLine: "As antenas tortas do Dr. Espelho-Torto giraram em espiral e viraram vaga-lumes dourados! Você conquistou a Coroa do Leitor!"),
    ];

    public static BossLoreVignette GetForWorld(int worldId) =>
        All.FirstOrDefault(v => v.WorldId == worldId) ?? All[0];
}
