using AlphaKids.Domain.Common;
using AlphaKids.Domain.Curriculum;

namespace AlphaKids.Domain.Exercises;

/// <summary>Pure domain RNG abstraction so exercise generation is 100 % deterministic and testable.</summary>
public interface IDomainRandom
{
    /// <summary>Returns an integer in [<paramref name="minInclusive"/>, <paramref name="maxExclusive"/>).</summary>
    int Next(int minInclusive, int maxExclusive);

    /// <summary>Returns a double in [0, 1).</summary>
    double NextDouble();
}

/// <summary>Simple seeded <see cref="IDomainRandom"/> backed by <see cref="Random"/>.</summary>
public sealed class SeededDomainRandom(int seed) : IDomainRandom
{
    private readonly Random _random = new(seed);

    public int Next(int minInclusive, int maxExclusive) => _random.Next(minInclusive, maxExclusive);

    public double NextDouble() => _random.NextDouble();
}

/// <summary>
/// Generates valid, dyslexia-friendly <see cref="Exercise"/> instances for every curriculum skill
/// and every <see cref="ExerciseType"/> at difficulty 1..5.
/// Modularized in Stage P-06 across PhonologyAndLetters, ListeningAndReading, and FluencyAndSynthesis partials.
/// </summary>
public static partial class ExerciseGenerator
{
    private static readonly string[][] MirrorGroups =
    [
        ["B", "D", "P", "Q"],
        ["N", "U"],
        ["M", "W"],
    ];

    private static readonly string[] MirrorTargetsWeighted =
    [
        "B", "D", "P", "Q", "B", "D", "P", "Q", "N", "U", "M", "W",
    ];

    private static readonly Dictionary<string, string[]> VisualConfusables = new(StringComparer.OrdinalIgnoreCase)
    {
        ["B"] = ["D", "P", "Q", "R"],
        ["D"] = ["B", "P", "Q", "O"],
        ["P"] = ["Q", "B", "D", "R"],
        ["Q"] = ["P", "D", "B", "O"],
        ["N"] = ["U", "M", "H", "V"],
        ["U"] = ["N", "V", "O", "C"],
        ["M"] = ["W", "N", "H", "V"],
        ["W"] = ["M", "V", "N", "U"],
        ["O"] = ["Q", "C", "D", "G"],
        ["C"] = ["G", "O", "Q", "E"],
        ["G"] = ["C", "O", "Q", "S"],
        ["E"] = ["F", "B", "L", "C"],
        ["F"] = ["E", "T", "P", "L"],
        ["I"] = ["L", "T", "J", "H"],
        ["A"] = ["V", "M", "N", "H"],
        ["S"] = ["Z", "C", "G", "B"],
        ["Z"] = ["S", "N", "X", "L"],
        ["T"] = ["I", "F", "L", "J"],
        ["V"] = ["U", "W", "A", "N"],
        ["L"] = ["I", "T", "E", "F"],
        ["J"] = ["I", "L", "G", "U"],
        ["R"] = ["P", "B", "F", "K"],
        ["X"] = ["Z", "V", "N", "M"],
        ["H"] = ["N", "M", "A", "E"],
    };

    private static readonly string[] AllSimpleSyllables =
        Lexicon.SyllableFamilies.Values.SelectMany(f => f).Distinct().ToArray();

    private static readonly string[] AllLexiconSyllables =
        Lexicon.Words.SelectMany(w => w.Syllables).Distinct().ToArray();

    /// <summary>Generates a deterministic exercise respecting all contracts documented in <see cref="Exercise"/>.</summary>
    public static Exercise Generate(
        SkillId skill,
        ExerciseType? preferredType,
        int difficulty,
        IDomainRandom rng,
        string? focusItem = null)
    {
        ArgumentNullException.ThrowIfNull(rng);

        int clampedDifficulty = Math.Clamp(difficulty, 1, 5);
        var def = Curriculum.Curriculum.TryGet(skill.Value);
        var type = preferredType ?? PickExerciseType(def, rng);

        return type switch
        {
            ExerciseType.LetterSound => GenerateLetterSound(skill, clampedDifficulty, rng, focusItem),
            ExerciseType.SyllableHunt => GenerateSyllableHunt(skill, clampedDifficulty, rng, focusItem),
            ExerciseType.WordBuild => GenerateWordBuild(skill, clampedDifficulty, rng, focusItem),
            ExerciseType.Rhyme => GenerateRhyme(skill, clampedDifficulty, rng, focusItem),
            ExerciseType.SyllableCount => GenerateSyllableCount(skill, clampedDifficulty, rng, focusItem),
            ExerciseType.MirrorLetters => GenerateMirrorLetters(skill, clampedDifficulty, rng, focusItem),
            ExerciseType.WordListen => GenerateWordListen(skill, clampedDifficulty, rng, focusItem),
            ExerciseType.WordRead => GenerateWordRead(skill, clampedDifficulty, rng, focusItem),
            ExerciseType.SentenceRead => GenerateSentenceRead(skill, clampedDifficulty, rng, focusItem),
            ExerciseType.LetterTrace => GenerateLetterTrace(skill, clampedDifficulty, rng, focusItem),
            ExerciseType.PhonemeBlend => GeneratePhonemeBlend(skill, clampedDifficulty, rng, focusItem),
            ExerciseType.SyllableCloze => GenerateSyllableCloze(skill, clampedDifficulty, rng, focusItem),
            ExerciseType.MemoryMatch => GenerateMemoryMatch(skill, clampedDifficulty, rng, focusItem),
            ExerciseType.RiddleRead => GenerateRiddleRead(skill, clampedDifficulty, rng, focusItem),
            ExerciseType.SentenceBuild => GenerateSentenceBuild(skill, clampedDifficulty, rng, focusItem),
            ExerciseType.WordLadder => GenerateWordLadder(skill, clampedDifficulty, rng, focusItem),
            _ => GenerateLetterSound(skill, clampedDifficulty, rng, focusItem),
        };
    }

    private static ExerciseType PickExerciseType(SkillDefinition? def, IDomainRandom rng)
    {
        if (def is { ExerciseTypes.Count: > 0 })
            return def.ExerciseTypes[rng.Next(0, def.ExerciseTypes.Count)];

        return ExerciseType.WordRead;
    }

    private static IReadOnlyList<string> SplitIntoBlendChunks(WordEntry word, int difficulty)
    {
        // At difficulty 1..2: onset + rime / clear syllable chunks (e.g. "B" + "OLA" or "MA" + "CA" + "CO")
        // At difficulty 3..5: onset phoneme + remaining syllables (e.g. "B", "O", "LA")
        if (word.Syllables.Count >= 2)
        {
            var first = word.Syllables[0];
            if (difficulty >= 3 && first.Length >= 2 && !first.StartsWith("CH", StringComparison.Ordinal)
                && !first.StartsWith("NH", StringComparison.Ordinal) && !first.StartsWith("LH", StringComparison.Ordinal)
                && !first.StartsWith("QU", StringComparison.Ordinal) && !first.StartsWith("GU", StringComparison.Ordinal))
            {
                var list = new List<string>(word.Syllables.Count + 1)
                {
                    first[..1],
                    first[1..],
                };
                for (var i = 1; i < word.Syllables.Count; i++)
                    list.Add(word.Syllables[i]);
                return list;
            }

            return word.Syllables;
        }

        // Single-syllable word (e.g. SOL -> S + OL, PÃO -> P + ÃO)
        return word.Word.Length >= 2 ? [word.Word[..1], word.Word[1..]] : [word.Word];
    }

    // =========================================================================
    // Shared Selection & Phonological Helpers
    // =========================================================================
    private static string ResolveLetterTarget(SkillId skill, IDomainRandom rng, string? focusItem)
    {
        if (!string.IsNullOrWhiteSpace(focusItem))
        {
            var trimmed = focusItem.Trim().ToUpperInvariant();
            if (Lexicon.TryGetLetterCue(trimmed) is not null)
                return trimmed;
        }

        if (skill.Category == "L" && Lexicon.TryGetLetterCue(skill.Key) is not null)
            return skill.Key.ToUpperInvariant();

        if (skill.Category == "S" && Lexicon.TryGetLetterCue(skill.Key) is not null)
            return skill.Key.ToUpperInvariant();

        return Lexicon.LetterCues[rng.Next(0, Lexicon.LetterCues.Count)].Letter;
    }

    private static IReadOnlyList<WordEntry> WordsForSkill(SkillId skill)
    {
        string? tag = skill.Value switch
        {
            "W.CVCV" => "cvcv",
            "W.CVCVCV" => "cvcvcv",
            "D.SURDAS_SONORAS" => "minimal_pair",
            "G.CH" => "ch",
            "G.LH" => "lh",
            "G.NH" => "nh",
            "G.RR" => "rr",
            "G.SS" => "ss",
            "G.QU_GU" => "qu_gu",
            "C.NASAL" => "nasal",
            "C.CVC" => "cvc",
            "C.CCV" => "ccv",
            _ => null,
        };

        if (tag is not null)
        {
            var tagged = Lexicon.ByTag(tag);
            if (tagged.Count > 0)
                return tagged;
        }

        if (skill.Category is "L" or "S" && skill.Key.Length == 1)
        {
            string letter = skill.Key.ToUpperInvariant();
            var matching = Lexicon.Words
                .Where(w => w.Word.StartsWith(letter, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (matching.Count > 0)
                return matching;
        }

        return Lexicon.ByTag("cvcv");
    }

    private static WordEntry PickWord(
        IReadOnlyList<WordEntry> candidates,
        IDomainRandom rng,
        string? focusItem,
        bool preferPictured)
    {
        if (!string.IsNullOrWhiteSpace(focusItem))
        {
            var focused = candidates.FirstOrDefault(w =>
                string.Equals(w.Word, focusItem.Trim(), StringComparison.OrdinalIgnoreCase));
            if (focused is not null)
                return focused;
        }

        if (preferPictured)
        {
            var pictured = candidates.Where(w => w.ImageKey is not null).ToList();
            if (pictured.Count > 0 && rng.NextDouble() < 0.70)
                return pictured[rng.Next(0, pictured.Count)];
        }

        return candidates[rng.Next(0, candidates.Count)];
    }

    private static int GetMirrorGroupIndex(string letter)
    {
        for (int i = 0; i < MirrorGroups.Length; i++)
        {
            if (MirrorGroups[i].Contains(letter, StringComparer.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }

    private static string? InitialSoundKey(string word)
    {
        if (string.IsNullOrEmpty(word))
            return null;

        string upper = word.ToUpperInvariant();

        if (upper.StartsWith("CH", StringComparison.Ordinal))
            return "SH";
        if (upper.StartsWith("QU", StringComparison.Ordinal))
            return "K";
        if (upper.StartsWith("GU", StringComparison.Ordinal))
            return "G";

        char first = upper[0];
        if (first == 'H')
            return null; // silent H in pt-BR

        if (first == 'C')
        {
            bool soft = upper.Length > 1 && upper[1] is 'E' or 'É' or 'Ê' or 'I' or 'Í';
            return soft ? "S" : "K";
        }

        if (first == 'G')
        {
            bool soft = upper.Length > 1 && upper[1] is 'E' or 'É' or 'Ê' or 'I' or 'Í';
            return soft ? "J" : "G";
        }

        if (first == 'X')
            return "SH";

        return first switch
        {
            'Á' or 'Â' or 'Ã' or 'À' => "A",
            'É' or 'Ê' => "E",
            'Í' => "I",
            'Ó' or 'Ô' or 'Õ' => "O",
            'Ú' => "U",
            _ => first.ToString(),
        };
    }

    private static void Shuffle<T>(IList<T> items, IDomainRandom rng)
    {
        for (int i = items.Count - 1; i > 0; i--)
        {
            int j = rng.Next(0, i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    private static Guid NextGuid(IDomainRandom rng)
    {
        Span<byte> bytes = stackalloc byte[16];
        for (int i = 0; i < 16; i++)
            bytes[i] = (byte)rng.Next(0, 256);
        return new Guid(bytes);
    }
}
