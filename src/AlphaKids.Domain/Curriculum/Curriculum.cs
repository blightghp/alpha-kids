using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Domain.Curriculum;

/// <summary>Pedagogical definition of a curriculum skill (docs/PEDAGOGY.md §3).</summary>
public sealed record SkillDefinition(
    SkillId Id,
    string Name,
    int WorldId,
    ReadingLevel MinLevel,
    IReadOnlyList<SkillId> Prerequisites,
    IReadOnlyList<ExerciseType> ExerciseTypes);

/// <summary>
/// Full structured-literacy curriculum matching <see cref="Worlds.WorldCatalog"/> 1:1.
/// </summary>
public static class Curriculum
{
    private static SkillId S(string value) => new(value);

    public static readonly IReadOnlyList<SkillDefinition> All = BuildAll();

    private static readonly Dictionary<string, SkillDefinition> Map =
        All.ToDictionary(s => s.Id.Value, StringComparer.OrdinalIgnoreCase);

    private static IReadOnlyList<SkillDefinition> BuildAll()
    {
        var list = new List<SkillDefinition>
        {
            // === World 1: Praia das Vogais (Unit 1 + Unit 2) ===
            new(S("PA.RIMA"), "Rimas", 1, ReadingLevel.PreSilabico, [], [ExerciseType.Rhyme]),
            new(S("PA.SILABAS"), "Contar sílabas", 1, ReadingLevel.PreSilabico, [], [ExerciseType.SyllableCount]),
            new(S("PA.SOM_INICIAL"), "Som inicial", 1, ReadingLevel.PreSilabico, [S("PA.RIMA")], [ExerciseType.Rhyme, ExerciseType.PhonemeBlend]),
            new(S("L.A"), "Vogal A", 1, ReadingLevel.PreSilabico, [], [ExerciseType.LetterSound, ExerciseType.LetterTrace]),
            new(S("L.E"), "Vogal E", 1, ReadingLevel.PreSilabico, [S("L.A")], [ExerciseType.LetterSound, ExerciseType.LetterTrace]),
            new(S("L.I"), "Vogal I", 1, ReadingLevel.PreSilabico, [S("L.E")], [ExerciseType.LetterSound, ExerciseType.LetterTrace]),
            new(S("L.O"), "Vogal O", 1, ReadingLevel.Silabico, [S("L.I")], [ExerciseType.LetterSound, ExerciseType.LetterTrace, ExerciseType.MirrorLetters]),
            new(S("L.U"), "Vogal U", 1, ReadingLevel.Silabico, [S("L.O")], [ExerciseType.LetterSound, ExerciseType.LetterTrace, ExerciseType.MirrorLetters]),
        };

        // === World 2: Floresta Amazônica (Unit 3: 17 consonants & syllable families) ===
        SkillId[] allVowels = [S("L.A"), S("L.E"), S("L.I"), S("L.O"), S("L.U")];

        var consonantSpecs = new (string Letter, ReadingLevel LetterLevel, ReadingLevel FamilyLevel, SkillId[] Prereqs)[]
        {
            ("F", ReadingLevel.Silabico, ReadingLevel.SilabicoAlfabetico, allVowels),
            ("V", ReadingLevel.Silabico, ReadingLevel.SilabicoAlfabetico, allVowels),
            ("M", ReadingLevel.Silabico, ReadingLevel.SilabicoAlfabetico, allVowels),
            ("N", ReadingLevel.Silabico, ReadingLevel.SilabicoAlfabetico, [S("S.F"), S("S.M")]),
            ("L", ReadingLevel.Silabico, ReadingLevel.SilabicoAlfabetico, [S("S.F"), S("S.M")]),
            ("S", ReadingLevel.Silabico, ReadingLevel.SilabicoAlfabetico, [S("S.F"), S("S.M")]),
            ("J", ReadingLevel.SilabicoAlfabetico, ReadingLevel.SilabicoAlfabetico, [S("S.L"), S("S.S")]),
            ("Z", ReadingLevel.SilabicoAlfabetico, ReadingLevel.SilabicoAlfabetico, [S("S.L"), S("S.S")]),
            ("P", ReadingLevel.SilabicoAlfabetico, ReadingLevel.SilabicoAlfabetico, [S("S.M"), S("S.S")]),
            ("B", ReadingLevel.SilabicoAlfabetico, ReadingLevel.SilabicoAlfabetico, [S("S.M"), S("S.S")]),
            ("T", ReadingLevel.SilabicoAlfabetico, ReadingLevel.SilabicoAlfabetico, [S("S.P"), S("S.B")]),
            ("D", ReadingLevel.SilabicoAlfabetico, ReadingLevel.SilabicoAlfabetico, [S("S.P"), S("S.B")]),
            ("C", ReadingLevel.SilabicoAlfabetico, ReadingLevel.SilabicoAlfabetico, [S("S.T"), S("S.D")]),
            ("G", ReadingLevel.SilabicoAlfabetico, ReadingLevel.SilabicoAlfabetico, [S("S.T"), S("S.D")]),
            ("R", ReadingLevel.Alfabetico, ReadingLevel.Alfabetico, [S("S.C"), S("S.G")]),
            ("X", ReadingLevel.Alfabetico, ReadingLevel.Alfabetico, [S("S.C"), S("S.G")]),
            ("H", ReadingLevel.Alfabetico, ReadingLevel.Alfabetico, [S("S.C"), S("S.G")]),
        };

        HashSet<string> mirrorConsonants = ["B", "D", "P", "N", "M"];

        foreach (var (letter, letterLevel, familyLevel, prereqs) in consonantSpecs)
        {
            var letterSkill = SkillId.Letter(letter);
            var familySkill = SkillId.SyllableFamily(letter);
            IReadOnlyList<ExerciseType> letterExercises = mirrorConsonants.Contains(letter)
                ? [ExerciseType.LetterSound, ExerciseType.LetterTrace, ExerciseType.MirrorLetters]
                : [ExerciseType.LetterSound, ExerciseType.LetterTrace];

            list.Add(new SkillDefinition(
                letterSkill,
                $"Letra {letter}",
                2,
                letterLevel,
                prereqs,
                letterExercises));

            var familyLabel = string.Join('-', Lexicon.SyllableFamilies[letter]);
            list.Add(new SkillDefinition(
                familySkill,
                $"Família {familyLabel}",
                2,
                familyLevel,
                [letterSkill],
                [ExerciseType.SyllableHunt, ExerciseType.PhonemeBlend, ExerciseType.SyllableCloze]));
        }

        // === World 3: Arraial Junino (Unit 4: simple words & dyslexia discrimination) ===
        list.AddRange(
        [
            new SkillDefinition(
                S("W.CVCV"), "Palavras simples (2 sílabas)", 3, ReadingLevel.Alfabetico,
                [S("S.M"), S("S.B"), S("S.P"), S("S.S")],
                [ExerciseType.WordBuild, ExerciseType.WordListen, ExerciseType.WordRead, ExerciseType.SyllableCloze, ExerciseType.MemoryMatch, ExerciseType.WordLadder]),
            new SkillDefinition(
                S("W.CVCVCV"), "Palavras de 3 sílabas", 3, ReadingLevel.Alfabetico,
                [S("W.CVCV")],
                [ExerciseType.WordBuild, ExerciseType.WordListen, ExerciseType.WordRead, ExerciseType.SyllableCloze, ExerciseType.MemoryMatch]),
            new SkillDefinition(
                S("D.ESPELHADAS"), "Letras espelhadas (B/D/P/Q)", 3, ReadingLevel.Alfabetico,
                [S("L.B"), S("L.D"), S("L.P")],
                [ExerciseType.MirrorLetters, ExerciseType.WordLadder]),
            new SkillDefinition(
                S("D.SURDAS_SONORAS"), "Sons parecidos (P/B, F/V, T/D)", 3, ReadingLevel.Alfabetico,
                [S("W.CVCV")],
                [ExerciseType.WordListen, ExerciseType.PhonemeBlend, ExerciseType.WordLadder]),

            // === World 4: Rio dos Botos (Unit 5: digraphs & complex syllables) ===
            new SkillDefinition(
                S("G.CH"), "Dígrafo CH", 4, ReadingLevel.Ortografico,
                [S("W.CVCV")],
                [ExerciseType.WordBuild, ExerciseType.WordListen, ExerciseType.WordRead, ExerciseType.SyllableHunt, ExerciseType.SyllableCloze]),
            new SkillDefinition(
                S("G.LH"), "Dígrafo LH", 4, ReadingLevel.Ortografico,
                [S("W.CVCV")],
                [ExerciseType.WordBuild, ExerciseType.WordListen, ExerciseType.WordRead, ExerciseType.SyllableHunt, ExerciseType.SyllableCloze]),
            new SkillDefinition(
                S("G.NH"), "Dígrafo NH", 4, ReadingLevel.Ortografico,
                [S("W.CVCV")],
                [ExerciseType.WordBuild, ExerciseType.WordListen, ExerciseType.WordRead, ExerciseType.SyllableHunt, ExerciseType.MemoryMatch]),
            new SkillDefinition(
                S("G.RR"), "Dígrafo RR", 4, ReadingLevel.Ortografico,
                [S("G.CH")],
                [ExerciseType.WordBuild, ExerciseType.WordListen, ExerciseType.WordRead, ExerciseType.SyllableHunt, ExerciseType.SyllableCloze]),
            new SkillDefinition(
                S("G.SS"), "Dígrafo SS", 4, ReadingLevel.Ortografico,
                [S("G.CH")],
                [ExerciseType.WordBuild, ExerciseType.WordListen, ExerciseType.SyllableHunt, ExerciseType.SyllableCloze]),
            new SkillDefinition(
                S("G.QU_GU"), "Sílabas QU e GU", 4, ReadingLevel.Ortografico,
                [S("G.LH")],
                [ExerciseType.WordBuild, ExerciseType.WordListen, ExerciseType.WordRead, ExerciseType.SyllableHunt, ExerciseType.MemoryMatch]),
            new SkillDefinition(
                S("C.NASAL"), "Sílabas nasais (AN, EN, ÃO)", 4, ReadingLevel.Ortografico,
                [S("W.CVCVCV")],
                [ExerciseType.WordBuild, ExerciseType.WordListen, ExerciseType.WordRead, ExerciseType.SyllableHunt, ExerciseType.PhonemeBlend]),
            new SkillDefinition(
                S("C.CVC"), "Sílabas com R, S e L no final", 4, ReadingLevel.Ortografico,
                [S("C.NASAL")],
                [ExerciseType.WordBuild, ExerciseType.WordListen, ExerciseType.WordRead, ExerciseType.SyllableHunt, ExerciseType.SyllableCloze]),
            new SkillDefinition(
                S("C.CCV"), "Encontros consonantais (BR, PR, FL)", 4, ReadingLevel.Ortografico,
                [S("C.CVC")],
                [ExerciseType.WordBuild, ExerciseType.WordListen, ExerciseType.WordRead, ExerciseType.SyllableHunt, ExerciseType.MemoryMatch]),

            // === World 5: Sítio do Folclore (Unit 6: sentences & comprehension) ===
            new SkillDefinition(
                S("F.FRASE_SIMPLES"), "Frases simples", 5, ReadingLevel.Fluente,
                [S("W.CVCVCV")],
                [ExerciseType.SentenceRead, ExerciseType.SentenceBuild, ExerciseType.RiddleRead]),
            new SkillDefinition(
                S("F.COMPREENSAO"), "Compreensão de frases", 5, ReadingLevel.Fluente,
                [S("F.FRASE_SIMPLES")],
                [ExerciseType.SentenceRead, ExerciseType.SentenceBuild, ExerciseType.RiddleRead]),
        ]);

        return list;
    }

    public static SkillDefinition Get(SkillId id) =>
        TryGet(id.Value) ?? throw new KeyNotFoundException($"Unknown curriculum skill: {id}");

    public static SkillDefinition? TryGet(string skillId) =>
        Map.TryGetValue(skillId, out var def) ? def : null;

    public static IReadOnlyList<SkillDefinition> ForWorld(int worldId) =>
        All.Where(s => s.WorldId == worldId).ToList();

    public static bool ArePrerequisitesMet(SkillId skillId, Dictionary<string, SkillState> states)
    {
        var def = TryGet(skillId.Value);
        if (def is null)
            return false;

        foreach (var prereq in def.Prerequisites)
        {
            if (!states.TryGetValue(prereq.Value, out var state) || !state.Mastered)
                return false;
        }

        return true;
    }

    public static Dictionary<string, SkillState> InitialSkills()
    {
        var dict = new Dictionary<string, SkillState>(All.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var skill in All)
        {
            dict[skill.Id.Value] = new SkillState
            {
                SkillId = skill.Id.Value,
                PKnown = KnowledgeTracer.InitialPKnown,
                Difficulty = 1,
            };
        }

        return dict;
    }

    public static void EnsureAllSkills(ChildProfile profile)
    {
        foreach (var skill in All)
        {
            profile.Skills.TryAdd(skill.Id.Value, new SkillState
            {
                SkillId = skill.Id.Value,
                PKnown = KnowledgeTracer.InitialPKnown,
                Difficulty = 1,
            });
        }
    }
}
