using AlphaKids.Domain.Common;
using AlphaKids.Domain.Literacy;

namespace AlphaKids.Domain.Worlds;

public enum WorldTheme
{
    Praia,
    Floresta,
    Arraial,
    Rio,
    Folclore,
}

/// <summary>
/// Vertical adaptive music intensity layers synchronized to world color restoration (Stage P-05 / v4.0, Doc 09 §5.1):
/// <list type="bullet">
///   <item><see cref="Stem1Base"/>: Percussion &amp; bass groove (calm exploration / Borrão Cinzento).</item>
///   <item><see cref="Stem2Harmony"/>: Adds Brazilian guitars, arpeggios &amp; comping (Brisa Despertando).</item>
///   <item><see cref="Stem3Full"/>: Full celebratory arrangement with iconic Brazilian lead melody (Onda de Cor!).</item>
/// </list>
/// </summary>
public enum MusicIntensityTier
{
    Stem1Base = 1,
    Stem2Harmony = 2,
    Stem3Full = 3,
}

/// <summary>An island on the 3D map (docs/GAME_DESIGN.md §3).</summary>
public sealed record World(
    int Id,
    string Name,
    WorldTheme Theme,
    ReadingLevel MinLevel,
    string Welcome,
    IReadOnlyList<SkillId> Skills);

public static class WorldCatalog
{
    private static SkillId S(string v) => new(v);

    private static readonly string[] Consonants = ["F", "V", "M", "N", "L", "S", "J", "Z", "P", "B", "T", "D", "C", "G", "R", "X", "H"];

    public static readonly IReadOnlyList<World> All =
    [
        new(1, "Praia das Vogais", WorldTheme.Praia, ReadingLevel.PreSilabico,
            "Bem-vindo à Praia das Vogais! Vamos brincar com rimas, palmas e as vogais.",
            [S("PA.RIMA"), S("PA.SILABAS"), S("PA.SOM_INICIAL"), S("L.A"), S("L.E"), S("L.I"), S("L.O"), S("L.U")]),
        new(2, "Floresta Amazônica", WorldTheme.Floresta, ReadingLevel.Silabico,
            "Bem-vindo à Floresta Amazônica! Aqui moram as consoantes e as famílias silábicas.",
            Consonants.SelectMany(c => new[] { SkillId.Letter(c), SkillId.SyllableFamily(c) }).ToArray()),
        new(3, "Arraial Junino", WorldTheme.Arraial, ReadingLevel.Alfabetico,
            "Olha a festa junina! No Arraial vamos ler e montar palavras.",
            [S("W.CVCV"), S("W.CVCVCV"), S("D.ESPELHADAS"), S("D.SURDAS_SONORAS")]),
        new(4, "Rio dos Botos", WorldTheme.Rio, ReadingLevel.Ortografico,
            "Bem-vindo ao Rio dos Botos! Vamos descobrir os dígrafos e as sílabas difíceis.",
            [S("G.CH"), S("G.LH"), S("G.NH"), S("G.RR"), S("G.SS"), S("G.QU_GU"), S("C.NASAL"), S("C.CVC"), S("C.CCV")]),
        new(5, "Sítio do Folclore", WorldTheme.Folclore, ReadingLevel.Fluente,
            "Bem-vindo ao Sítio do Folclore! O Saci e a Iara querem ler frases com você.",
            [S("F.FRASE_SIMPLES"), S("F.COMPREENSAO")]),
    ];

    public static World Get(int id) => All.First(w => w.Id == id);

    public static World? ForSkill(SkillId skill) => All.FirstOrDefault(w => w.Skills.Contains(skill));
}
