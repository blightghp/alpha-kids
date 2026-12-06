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
/// </summary>
public static class ExerciseGenerator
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

    // =========================================================================
    // 1. LetterSound — Balões da Lalá
    // =========================================================================
    private static Exercise GenerateLetterSound(SkillId skill, int difficulty, IDomainRandom rng, string? focusItem)
    {
        string targetLetter = ResolveLetterTarget(skill, rng, focusItem);
        var cue = Lexicon.GetLetterCue(targetLetter);

        int optionCount = difficulty switch
        {
            1 or 2 => 3,
            3 or 4 => 4,
            _ => 5,
        };

        var chosen = new List<string> { targetLetter };
        var usedMirrorGroups = new HashSet<int>();
        if (difficulty <= 2)
        {
            int targetGroup = GetMirrorGroupIndex(targetLetter);
            if (targetGroup >= 0)
                usedMirrorGroups.Add(targetGroup);
        }

        var candidates = Lexicon.LetterCues
            .Select(c => c.Letter)
            .Where(l => !string.Equals(l, targetLetter, StringComparison.OrdinalIgnoreCase))
            .ToList();

        // At difficulty >= 4, prioritize confusable letters first for richer discrimination.
        if (difficulty >= 4 && VisualConfusables.TryGetValue(targetLetter, out var confusables))
        {
            var confusableCandidates = confusables
                .Where(c => Lexicon.TryGetLetterCue(c) is not null && !string.Equals(c, targetLetter, StringComparison.OrdinalIgnoreCase))
                .ToList();
            Shuffle(confusableCandidates, rng);
            Shuffle(candidates, rng);
            candidates = confusableCandidates.Concat(candidates).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        else
        {
            Shuffle(candidates, rng);
        }

        foreach (var candidate in candidates)
        {
            if (chosen.Count >= optionCount)
                break;

            if (difficulty <= 2)
            {
                int group = GetMirrorGroupIndex(candidate);
                if (group >= 0 && !usedMirrorGroups.Add(group))
                    continue;
            }

            chosen.Add(candidate);
        }

        Shuffle(chosen, rng);

        var options = chosen
            .Select((letter, idx) => new ExerciseOption(
                $"o{idx + 1}",
                letter,
                string.Equals(letter, targetLetter, StringComparison.OrdinalIgnoreCase),
                Lexicon.LetterSpeech(letter)))
            .ToList();

        return new Exercise
        {
            Id = NextGuid(rng),
            Type = ExerciseType.LetterSound,
            Skill = skill,
            Difficulty = difficulty,
            Instruction = "Estoure o balão com a letra deste som:",
            PromptSpeech = cue.SpokenCue,
            ImageKey = difficulty <= 3 ? cue.ImageKey : null,
            Options = options,
            Focus = targetLetter,
        };
    }

    // =========================================================================
    // 2. SyllableHunt — Pomar do Cajueiro
    // =========================================================================
    private static Exercise GenerateSyllableHunt(SkillId skill, int difficulty, IDomainRandom rng, string? focusItem)
    {
        IReadOnlyList<string> familyPool;
        if (skill.Category == "S" && Lexicon.SyllableFamilies.TryGetValue(skill.Key, out var cvFamily))
            familyPool = cvFamily;
        else if (Lexicon.ComplexSyllables.TryGetValue(skill.Value, out var complexFamily))
            familyPool = complexFamily;
        else
            familyPool = AllSimpleSyllables;

        string targetSyllable = !string.IsNullOrWhiteSpace(focusItem)
            && familyPool.Contains(focusItem.Trim(), StringComparer.OrdinalIgnoreCase)
            ? focusItem.Trim().ToUpperInvariant()
            : familyPool[rng.Next(0, familyPool.Count)];

        int optionCount = difficulty switch
        {
            1 => 3,
            2 or 3 => 4,
            4 => 5,
            _ => 6,
        };

        var chosen = new List<string> { targetSyllable };
        var sameFamily = familyPool
            .Where(s => !string.Equals(s, targetSyllable, StringComparison.OrdinalIgnoreCase))
            .ToList();
        Shuffle(sameFamily, rng);

        // Include siblings from the same family first; at difficulty >= 4 leave room for confusable cross-family syllables.
        int maxSameFamily = difficulty >= 4
            ? Math.Min(sameFamily.Count, Math.Max(1, optionCount - 2))
            : Math.Min(sameFamily.Count, optionCount - 1);
        foreach (var syl in sameFamily.Take(maxSameFamily))
        {
            if (chosen.Count >= optionCount)
                break;
            chosen.Add(syl);
        }

        if (chosen.Count < optionCount)
        {
            var extraPool = Lexicon.ComplexSyllables.ContainsKey(skill.Value)
                ? Lexicon.ComplexSyllables.Values.SelectMany(v => v).Distinct().ToList()
                : AllSimpleSyllables.ToList();

            Shuffle(extraPool, rng);

            int targetMirror = targetSyllable.Length > 0 ? GetMirrorGroupIndex(targetSyllable[0].ToString()) : -1;

            foreach (var syl in extraPool)
            {
                if (chosen.Count >= optionCount)
                    break;
                if (chosen.Contains(syl, StringComparer.OrdinalIgnoreCase))
                    continue;
                if (difficulty <= 2 && targetMirror >= 0 && syl.Length > 0
                    && GetMirrorGroupIndex(syl[0].ToString()) == targetMirror
                    && syl[0] != targetSyllable[0])
                {
                    continue;
                }

                chosen.Add(syl);
            }
        }

        Shuffle(chosen, rng);

        var options = chosen
            .Select((syl, idx) => new ExerciseOption(
                $"o{idx + 1}",
                syl,
                string.Equals(syl, targetSyllable, StringComparison.OrdinalIgnoreCase),
                syl.ToLowerInvariant()))
            .ToList();

        return new Exercise
        {
            Id = NextGuid(rng),
            Type = ExerciseType.SyllableHunt,
            Skill = skill,
            Difficulty = difficulty,
            Instruction = "Colha a fruta com a sílaba:",
            PromptSpeech = targetSyllable.ToLowerInvariant(),
            Options = options,
            Focus = targetSyllable,
        };
    }

    // =========================================================================
    // 3. WordBuild — Trem das Sílabas
    // =========================================================================
    private static Exercise GenerateWordBuild(SkillId skill, int difficulty, IDomainRandom rng, string? focusItem)
    {
        var candidates = WordsForSkill(skill)
            .Where(w => w.Syllables.Count is >= 2 and <= 4)
            .ToList();

        if (candidates.Count == 0)
            candidates = Lexicon.Words.Where(w => w.Syllables.Count is >= 2 and <= 4).ToList();

        WordEntry target = PickWord(candidates, rng, focusItem, preferPictured: difficulty <= 3);

        int maxDistractors = Math.Max(1, 6 - target.Syllables.Count);
        int desiredDistractors = difficulty switch
        {
            1 or 2 => 1,
            3 or 4 => 2,
            _ => 3,
        };
        int distractorCount = Math.Clamp(desiredDistractors, 1, Math.Min(3, maxDistractors));

        var targetSet = new HashSet<string>(target.Syllables, StringComparer.OrdinalIgnoreCase);
        var distractorPool = AllLexiconSyllables
            .Where(s => !targetSet.Contains(s))
            .ToList();
        Shuffle(distractorPool, rng);

        var tiles = new List<(string Text, bool IsCorrect)>();
        foreach (var syl in target.Syllables)
            tiles.Add((syl, true));

        foreach (var dist in distractorPool.Take(distractorCount))
            tiles.Add((dist, false));

        Shuffle(tiles, rng);

        // Ensure shuffled order is not accidentally identical to target for single-distractor easy words when possible.
        var options = tiles
            .Select((t, idx) => new ExerciseOption(
                $"o{idx + 1}",
                t.Text,
                t.IsCorrect,
                t.Text.ToLowerInvariant()))
            .ToList();

        return new Exercise
        {
            Id = NextGuid(rng),
            Type = ExerciseType.WordBuild,
            Skill = skill,
            Difficulty = difficulty,
            Instruction = "Monte a palavra nos vagões do trem:",
            PromptText = target.Word,
            PromptSyllables = target.Syllables,
            PromptSpeech = target.Word.ToLowerInvariant(),
            ImageKey = target.ImageKey,
            Options = options,
            TargetSequence = target.Syllables,
            ShowSyllableColors = difficulty <= 3,
            Focus = target.Word,
        };
    }

    // =========================================================================
    // 4. Rhyme — Sapo da Lagoa (both PA.RIMA and PA.SOM_INICIAL)
    // =========================================================================
    private static Exercise GenerateRhyme(SkillId skill, int difficulty, IDomainRandom rng, string? focusItem)
    {
        if (string.Equals(skill.Value, "PA.SOM_INICIAL", StringComparison.OrdinalIgnoreCase))
            return GenerateInitialSoundRhyme(skill, difficulty, rng, focusItem);

        int optionCount = difficulty <= 2 ? 3 : 4;

        var rhymeGroups = Lexicon.Words
            .Where(w => !string.IsNullOrWhiteSpace(w.RhymeGroup))
            .GroupBy(w => w.RhymeGroup!, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() >= 2)
            .ToList();

        WordEntry? reference = null;
        if (!string.IsNullOrWhiteSpace(focusItem))
        {
            var focused = Lexicon.FindWord(focusItem);
            if (focused is { RhymeGroup: not null }
                && rhymeGroups.Any(g => string.Equals(g.Key, focused.RhymeGroup, StringComparison.OrdinalIgnoreCase)))
            {
                reference = focused;
            }
        }

        if (reference is null)
        {
            var chosenGroup = rhymeGroups[rng.Next(0, rhymeGroups.Count)].ToList();
            reference = PickWord(chosenGroup, rng, null, preferPictured: true);
        }

        var mates = Lexicon.Words
            .Where(w => string.Equals(w.RhymeGroup, reference.RhymeGroup, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(w.Word, reference.Word, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var correct = PickWord(mates, rng, null, preferPictured: true);

        string refSuffix = reference.Word.Length >= 2 ? reference.Word[^2..] : reference.Word;
        var distractorPool = Lexicon.Words
            .Where(w => !string.Equals(w.RhymeGroup, reference.RhymeGroup, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(w.Word, reference.Word, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(w.Word, correct.Word, StringComparison.OrdinalIgnoreCase)
                && !w.Word.EndsWith(refSuffix, StringComparison.OrdinalIgnoreCase))
            .ToList();

        Shuffle(distractorPool, rng);

        var chosen = new List<WordEntry> { correct };
        foreach (var d in distractorPool)
        {
            if (chosen.Count >= optionCount)
                break;
            chosen.Add(d);
        }

        Shuffle(chosen, rng);

        var options = chosen
            .Select((w, idx) => new ExerciseOption(
                $"o{idx + 1}",
                w.Word,
                string.Equals(w.Word, correct.Word, StringComparison.OrdinalIgnoreCase),
                w.Word.ToLowerInvariant(),
                w.ImageKey))
            .ToList();

        return new Exercise
        {
            Id = NextGuid(rng),
            Type = ExerciseType.Rhyme,
            Skill = skill,
            Difficulty = difficulty,
            Instruction = "Qual palavra rima com:",
            PromptText = reference.Word,
            PromptSpeech = reference.Word.ToLowerInvariant(),
            ImageKey = reference.ImageKey,
            Options = options,
            Focus = reference.Word,
        };
    }

    private static Exercise GenerateInitialSoundRhyme(SkillId skill, int difficulty, IDomainRandom rng, string? focusItem)
    {
        int optionCount = difficulty <= 2 ? 3 : 4;

        var soundGroups = Lexicon.Words
            .Select(w => (Word: w, Sound: InitialSoundKey(w.Word)))
            .Where(x => x.Sound is not null)
            .GroupBy(x => x.Sound!, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() >= 2)
            .ToList();

        WordEntry? reference = null;
        string? refSound = null;

        if (!string.IsNullOrWhiteSpace(focusItem))
        {
            var focused = Lexicon.FindWord(focusItem);
            if (focused is not null)
            {
                var s = InitialSoundKey(focused.Word);
                if (s is not null && soundGroups.Any(g => g.Key == s))
                {
                    reference = focused;
                    refSound = s;
                }
            }
        }

        if (reference is null || refSound is null)
        {
            var chosenGroup = soundGroups[rng.Next(0, soundGroups.Count)];
            refSound = chosenGroup.Key;
            var groupWords = chosenGroup.Select(x => x.Word).ToList();
            reference = PickWord(groupWords, rng, null, preferPictured: true);
        }

        var mates = Lexicon.Words
            .Where(w => InitialSoundKey(w.Word) == refSound
                && !string.Equals(w.Word, reference.Word, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var correct = PickWord(mates, rng, null, preferPictured: true);

        var distractorPool = Lexicon.Words
            .Where(w =>
            {
                var s = InitialSoundKey(w.Word);
                return s is not null && s != refSound;
            })
            .ToList();
        Shuffle(distractorPool, rng);

        var chosen = new List<WordEntry> { correct };
        foreach (var d in distractorPool)
        {
            if (chosen.Count >= optionCount)
                break;
            chosen.Add(d);
        }

        Shuffle(chosen, rng);

        var options = chosen
            .Select((w, idx) => new ExerciseOption(
                $"o{idx + 1}",
                w.Word,
                string.Equals(w.Word, correct.Word, StringComparison.OrdinalIgnoreCase),
                w.Word.ToLowerInvariant(),
                w.ImageKey))
            .ToList();

        return new Exercise
        {
            Id = NextGuid(rng),
            Type = ExerciseType.Rhyme,
            Skill = skill,
            Difficulty = difficulty,
            Instruction = "Qual palavra começa com o mesmo som de:",
            PromptText = reference.Word,
            PromptSpeech = reference.Word.ToLowerInvariant(),
            ImageKey = reference.ImageKey,
            Options = options,
            Focus = reference.Word,
        };
    }

    // =========================================================================
    // 5. SyllableCount — Tambor do Boi-Bumbá
    // =========================================================================
    private static Exercise GenerateSyllableCount(SkillId skill, int difficulty, IDomainRandom rng, string? focusItem)
    {
        var (minSyl, maxSyl) = difficulty switch
        {
            1 => (2, 3),
            2 => (1, 3),
            3 or 4 => (1, 4),
            _ => (1, 5),
        };

        var pool = Lexicon.Words
            .Where(w => w.Syllables.Count >= minSyl && w.Syllables.Count <= maxSyl)
            .ToList();

        WordEntry target = PickWord(pool, rng, focusItem, preferPictured: difficulty <= 3);
        int count = target.Syllables.Count;
        int upper = count >= 5 ? 5 : 4;

        var options = Enumerable.Range(1, upper)
            .Select((n, idx) => new ExerciseOption(
                $"o{idx + 1}",
                n.ToString(),
                n == count,
                n.ToString()))
            .ToList();

        return new Exercise
        {
            Id = NextGuid(rng),
            Type = ExerciseType.SyllableCount,
            Skill = skill,
            Difficulty = difficulty,
            Instruction = "Bata o tambor uma vez para cada sílaba:",
            PromptText = target.Word,
            PromptSpeech = target.Word.ToLowerInvariant(),
            PromptSyllables = target.Syllables,
            ImageKey = target.ImageKey,
            TargetSequence = target.Syllables,
            ShowSyllableColors = true,
            Options = options,
            Focus = target.Word,
        };
    }

    // =========================================================================
    // 6. MirrorLetters — Lagoa Espelhada
    // =========================================================================
    private static Exercise GenerateMirrorLetters(SkillId skill, int difficulty, IDomainRandom rng, string? focusItem)
    {
        string target;
        if (!string.IsNullOrWhiteSpace(focusItem) && focusItem.Trim().Length == 1 && char.IsLetter(focusItem.Trim()[0]))
            target = focusItem.Trim().ToUpperInvariant();
        else if (skill.Category == "L" && skill.Key.Length == 1)
            target = skill.Key.ToUpperInvariant();
        else
            target = MirrorTargetsWeighted[rng.Next(0, MirrorTargetsWeighted.Length)];

        int gridSize = difficulty switch
        {
            1 or 2 => 8,
            3 or 4 => 12,
            _ => 16,
        };

        int correctCount = difficulty switch
        {
            1 => rng.Next(2, 4),
            2 => 3,
            3 => rng.Next(3, 5),
            4 => 4,
            _ => rng.Next(4, 6),
        };
        correctCount = Math.Clamp(correctCount, 2, 5);

        string[] confusables = VisualConfusables.TryGetValue(target, out var mapped)
            ? mapped.Where(c => !string.Equals(c, target, StringComparison.OrdinalIgnoreCase)).ToArray()
            : ["B", "D", "P", "Q"];

        string[] easyExtras = new[] { "A", "S", "L", "T", "O" }
            .Where(c => !string.Equals(c, target, StringComparison.OrdinalIgnoreCase) && !confusables.Contains(c))
            .ToArray();

        var cells = new List<string>(gridSize);
        for (int i = 0; i < correctCount; i++)
            cells.Add(target);

        while (cells.Count < gridSize)
        {
            bool useEasy = difficulty == 1 && easyExtras.Length > 0 && rng.NextDouble() < 0.45;
            string distractor = useEasy
                ? easyExtras[rng.Next(0, easyExtras.Length)]
                : confusables[rng.Next(0, confusables.Length)];
            cells.Add(distractor);
        }

        Shuffle(cells, rng);

        var options = cells
            .Select((letter, idx) => new ExerciseOption(
                $"o{idx + 1}",
                letter,
                string.Equals(letter, target, StringComparison.OrdinalIgnoreCase),
                Lexicon.LetterSpeech(letter)))
            .ToList();

        var cue = Lexicon.TryGetLetterCue(target);
        string promptSpeech = cue is not null
            ? $"letra {Lexicon.LetterSpeech(target)}, de {cue.KeyWord.ToLowerInvariant()}"
            : $"letra {Lexicon.LetterSpeech(target)}";

        return new Exercise
        {
            Id = NextGuid(rng),
            Type = ExerciseType.MirrorLetters,
            Skill = skill,
            Difficulty = difficulty,
            Instruction = "Encontre todas as conchas com a letra:",
            PromptText = target,
            PromptSpeech = promptSpeech,
            Options = options,
            Focus = target,
        };
    }

    // =========================================================================
    // 7. WordListen — Pescaria Junina
    // =========================================================================
    private static Exercise GenerateWordListen(SkillId skill, int difficulty, IDomainRandom rng, string? focusItem)
    {
        int optionCount = difficulty switch
        {
            1 or 2 => 3,
            3 or 4 => 4,
            _ => 5,
        };

        if (string.Equals(skill.Value, "D.SURDAS_SONORAS", StringComparison.OrdinalIgnoreCase))
            return GenerateMinimalPairListen(skill, difficulty, optionCount, rng, focusItem);

        var skillWords = WordsForSkill(skill);
        var target = PickWord(skillWords, rng, focusItem, preferPictured: false);

        var distractorPool = skillWords
            .Where(w => !string.Equals(w.Word, target.Word, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (distractorPool.Count < optionCount - 1)
        {
            var extra = Lexicon.Words
                .Where(w => !string.Equals(w.Word, target.Word, StringComparison.OrdinalIgnoreCase)
                    && !distractorPool.Any(d => string.Equals(d.Word, w.Word, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            Shuffle(extra, rng);
            distractorPool.AddRange(extra);
        }
        else
        {
            Shuffle(distractorPool, rng);
        }

        // At higher difficulty, favor distractors that share the same initial letter or syllable count.
        if (difficulty >= 4)
        {
            distractorPool = distractorPool
                .OrderByDescending(w => w.Word[0] == target.Word[0] ? 2 : 0)
                .ThenByDescending(w => w.Syllables.Count == target.Syllables.Count ? 1 : 0)
                .ToList();
        }

        var chosen = new List<WordEntry> { target };
        foreach (var d in distractorPool)
        {
            if (chosen.Count >= optionCount)
                break;
            chosen.Add(d);
        }

        Shuffle(chosen, rng);

        var options = chosen
            .Select((w, idx) => new ExerciseOption(
                $"o{idx + 1}",
                w.Word,
                string.Equals(w.Word, target.Word, StringComparison.OrdinalIgnoreCase),
                w.Word.ToLowerInvariant()))
            .ToList();

        return new Exercise
        {
            Id = NextGuid(rng),
            Type = ExerciseType.WordListen,
            Skill = skill,
            Difficulty = difficulty,
            Instruction = "Ouça e pesque o peixe com a palavra:",
            PromptSpeech = target.Word.ToLowerInvariant(),
            PromptSyllables = target.Syllables,
            ShowSyllableColors = difficulty <= 3,
            Options = options,
            Focus = target.Word,
        };
    }

    private static Exercise GenerateMinimalPairListen(
        SkillId skill,
        int difficulty,
        int optionCount,
        IDomainRandom rng,
        string? focusItem)
    {
        MinimalPair pair;
        bool useVoicelessAsTarget;

        if (!string.IsNullOrWhiteSpace(focusItem))
        {
            var match = Lexicon.MinimalPairs.FirstOrDefault(p =>
                string.Equals(p.Voiceless, focusItem.Trim(), StringComparison.OrdinalIgnoreCase)
                || string.Equals(p.Voiced, focusItem.Trim(), StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                pair = match;
                useVoicelessAsTarget = string.Equals(pair.Voiceless, focusItem.Trim(), StringComparison.OrdinalIgnoreCase);
            }
            else
            {
                pair = Lexicon.MinimalPairs[rng.Next(0, Lexicon.MinimalPairs.Count)];
                useVoicelessAsTarget = rng.Next(0, 2) == 0;
            }
        }
        else
        {
            pair = Lexicon.MinimalPairs[rng.Next(0, Lexicon.MinimalPairs.Count)];
            useVoicelessAsTarget = rng.Next(0, 2) == 0;
        }

        string targetWord = useVoicelessAsTarget ? pair.Voiceless : pair.Voiced;
        string contrastWord = useVoicelessAsTarget ? pair.Voiced : pair.Voiceless;

        var target = Lexicon.FindWord(targetWord)!;
        var contrast = Lexicon.FindWord(contrastWord)!;

        var chosen = new List<WordEntry> { target, contrast };

        var extras = Lexicon.Words
            .Where(w => !string.Equals(w.Word, target.Word, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(w.Word, contrast.Word, StringComparison.OrdinalIgnoreCase)
                && Math.Abs(w.Word.Length - target.Word.Length) <= 2)
            .ToList();
        Shuffle(extras, rng);

        foreach (var w in extras)
        {
            if (chosen.Count >= optionCount)
                break;
            chosen.Add(w);
        }

        Shuffle(chosen, rng);

        var options = chosen
            .Select((w, idx) => new ExerciseOption(
                $"o{idx + 1}",
                w.Word,
                string.Equals(w.Word, target.Word, StringComparison.OrdinalIgnoreCase),
                w.Word.ToLowerInvariant()))
            .ToList();

        return new Exercise
        {
            Id = NextGuid(rng),
            Type = ExerciseType.WordListen,
            Skill = skill,
            Difficulty = difficulty,
            Instruction = "Ouça com atenção e pesque a palavra certa:",
            PromptSpeech = target.Word.ToLowerInvariant(),
            PromptSyllables = target.Syllables,
            ShowSyllableColors = difficulty <= 3,
            Options = options,
            Focus = target.Word,
        };
    }

    // =========================================================================
    // 8. WordRead — Livro Mágico (word → picture)
    // =========================================================================
    private static Exercise GenerateWordRead(SkillId skill, int difficulty, IDomainRandom rng, string? focusItem)
    {
        int optionCount = difficulty <= 2 ? 3 : 4;

        var skillPictured = WordsForSkill(skill)
            .Where(w => w.ImageKey is not null)
            .ToList();

        if (skillPictured.Count == 0)
            skillPictured = Lexicon.PicturedWords().ToList();

        WordEntry target = PickWord(skillPictured, rng, focusItem, preferPictured: true);

        var distractorPool = Lexicon.PicturedWords()
            .Where(w => !string.Equals(w.Word, target.Word, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(w.ImageKey, target.ImageKey, StringComparison.OrdinalIgnoreCase))
            .ToList();
        Shuffle(distractorPool, rng);

        if (difficulty >= 4)
        {
            distractorPool = distractorPool
                .OrderByDescending(w => w.Word[0] == target.Word[0] ? 1 : 0)
                .ToList();
        }

        var chosen = new List<WordEntry> { target };
        foreach (var d in distractorPool)
        {
            if (chosen.Count >= optionCount)
                break;
            chosen.Add(d);
        }

        Shuffle(chosen, rng);

        var options = chosen
            .Select((w, idx) => new ExerciseOption(
                $"o{idx + 1}",
                w.Word,
                string.Equals(w.Word, target.Word, StringComparison.OrdinalIgnoreCase),
                w.Word.ToLowerInvariant(),
                w.ImageKey))
            .ToList();

        return new Exercise
        {
            Id = NextGuid(rng),
            Type = ExerciseType.WordRead,
            Skill = skill,
            Difficulty = difficulty,
            Instruction = "Leia a palavra e toque na figura certa:",
            PromptText = target.Word,
            PromptSyllables = target.Syllables,
            PromptSpeech = target.Word.ToLowerInvariant(),
            ShowSyllableColors = difficulty <= 3,
            Options = options,
            Focus = target.Word,
        };
    }

    // =========================================================================
    // 9. SentenceRead — Livro Mágico (sentence + comprehension)
    // =========================================================================
    private static Exercise GenerateSentenceRead(SkillId skill, int difficulty, IDomainRandom rng, string? focusItem)
    {
        IReadOnlyList<SentenceEntry> pool = skill.Value switch
        {
            "F.FRASE_SIMPLES" => SentenceBank.Simple,
            "F.COMPREENSAO" => SentenceBank.Comprehension,
            _ => SentenceBank.All,
        };

        SentenceEntry? entry = null;
        if (!string.IsNullOrWhiteSpace(focusItem))
        {
            entry = pool.FirstOrDefault(s =>
                string.Equals(s.CorrectAnswer, focusItem.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        entry ??= pool[rng.Next(0, pool.Count)];

        int distractorCount = difficulty <= 2 ? 2 : Math.Min(3, entry.Distractors.Count);
        var distractors = entry.Distractors.ToList();
        Shuffle(distractors, rng);

        var rawOptions = new List<(string Text, string? ImageKey, bool IsCorrect)>
        {
            (entry.CorrectAnswer, entry.CorrectImageKey, true),
        };

        foreach (var (text, imageKey) in distractors.Take(distractorCount))
            rawOptions.Add((text, imageKey, false));

        Shuffle(rawOptions, rng);

        var presentation = ExercisePresentationProfile.Resolve(skill, difficulty);
        var options = rawOptions
            .Select((o, idx) => new ExerciseOption(
                $"o{idx + 1}",
                o.Text,
                o.IsCorrect,
                o.Text.ToLowerInvariant(),
                presentation.FadeSentenceOptionPictures ? null : o.ImageKey))
            .ToList();

        return new Exercise
        {
            Id = NextGuid(rng),
            Type = ExerciseType.SentenceRead,
            Skill = skill,
            Difficulty = difficulty,
            Instruction = "Leia a frase e responda:",
            PromptText = entry.Sentence,
            Question = entry.Question,
            PromptSpeech = entry.Sentence.ToLowerInvariant(),
            ShowSyllableColors = presentation.ShowSyllableColors,
            Presentation = presentation,
            Options = options,
            Focus = entry.CorrectAnswer,
        };
    }

    // =========================================================================
    // 10. LetterTrace — Areia Mágica
    // =========================================================================
    private static Exercise GenerateLetterTrace(SkillId skill, int difficulty, IDomainRandom rng, string? focusItem)
    {
        string letter = ResolveLetterTarget(skill, rng, focusItem);
        var cue = Lexicon.GetLetterCue(letter);

        return new Exercise
        {
            Id = NextGuid(rng),
            Type = ExerciseType.LetterTrace,
            Skill = skill,
            Difficulty = difficulty,
            Instruction = "Desenhe a letra na areia seguindo os pontinhos:",
            PromptText = letter,
            PromptSpeech = cue.SpokenCue,
            ImageKey = cue.ImageKey,
            TargetSequence = [letter],
            Options = [],
            Focus = letter,
        };
    }

    // =========================================================================
    // 11. PhonemeBlend — Fábrica de Sons da Capivara (Stage 5)
    // =========================================================================
    private static Exercise GeneratePhonemeBlend(SkillId skill, int difficulty, IDomainRandom rng, string? focusItem)
    {
        var skillPictured = WordsForSkill(skill)
            .Where(w => w.ImageKey is not null && w.Word.Length is >= 3 and <= 8)
            .ToList();
        if (skillPictured.Count == 0)
            skillPictured = Lexicon.PicturedWords().Where(w => w.Word.Length is >= 3 and <= 8).ToList();

        var target = PickWord(skillPictured, rng, focusItem, preferPictured: true);
        var chunks = SplitIntoBlendChunks(target, difficulty);
        int optionCount = difficulty <= 2 ? 3 : 4;

        var distractors = Lexicon.PicturedWords()
            .Where(w => !string.Equals(w.Word, target.Word, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(w.ImageKey, target.ImageKey, StringComparison.OrdinalIgnoreCase))
            .ToList();
        Shuffle(distractors, rng);
        if (difficulty >= 4)
            distractors = distractors.OrderByDescending(w => w.Word[0] == target.Word[0] ? 1 : 0).ToList();

        var chosen = new List<WordEntry> { target };
        foreach (var d in distractors)
        {
            if (chosen.Count >= optionCount) break;
            chosen.Add(d);
        }

        Shuffle(chosen, rng);

        var options = chosen
            .Select((w, idx) => new ExerciseOption(
                $"o{idx + 1}",
                w.Word,
                string.Equals(w.Word, target.Word, StringComparison.OrdinalIgnoreCase),
                w.Word.ToLowerInvariant(),
                w.ImageKey))
            .ToList();

        var spokenChunks = string.Join("... ", chunks.Select(c => c.Length == 1 ? Lexicon.LetterSpeech(c) : c.ToLowerInvariant()));
        return new Exercise
        {
            Id = NextGuid(rng),
            Type = ExerciseType.PhonemeBlend,
            Skill = skill,
            Difficulty = difficulty,
            Instruction = "Junte os sons da fábrica e descubra a palavra:",
            PromptText = target.Word,
            PromptSyllables = target.Syllables,
            PromptSpeech = spokenChunks,
            TargetSequence = chunks,
            ShowSyllableColors = true,
            Options = options,
            Focus = target.Word,
        };
    }

    // =========================================================================
    // 12. SyllableCloze — Ponte das Sílabas (Stage 5)
    // =========================================================================
    private static Exercise GenerateSyllableCloze(SkillId skill, int difficulty, IDomainRandom rng, string? focusItem)
    {
        var candidates = WordsForSkill(skill)
            .Where(w => w.Syllables.Count is >= 2 and <= 4)
            .ToList();
        if (candidates.Count == 0)
            candidates = Lexicon.Words.Where(w => w.Syllables.Count is >= 2 and <= 4 && w.ImageKey is not null).ToList();

        var target = PickWord(candidates, rng, focusItem, preferPictured: true);
        int missingIdx = difficulty <= 2
            ? target.Syllables.Count - 1 // easier: final syllable
            : rng.Next(0, target.Syllables.Count);
        string missingSyl = target.Syllables[missingIdx];

        int optionCount = difficulty <= 2 ? 3 : 4;
        var chosen = new List<string> { missingSyl };

        // Prioritize same-consonant family siblings at higher difficulty for sharper decoding
        var pool = AllLexiconSyllables
            .Where(s => !string.Equals(s, missingSyl, StringComparison.OrdinalIgnoreCase))
            .ToList();
        Shuffle(pool, rng);
        if (difficulty >= 3 && missingSyl.Length > 0)
            pool = pool.OrderByDescending(s => s.Length > 0 && s[0] == missingSyl[0] ? 1 : 0).ToList();

        foreach (var d in pool)
        {
            if (chosen.Count >= optionCount) break;
            if (!chosen.Contains(d, StringComparer.OrdinalIgnoreCase))
                chosen.Add(d);
        }

        Shuffle(chosen, rng);

        var maskedParts = target.Syllables
            .Select((s, idx) => idx == missingIdx ? "___" : s)
            .ToArray();

        var options = chosen
            .Select((syl, idx) => new ExerciseOption(
                $"o{idx + 1}",
                syl,
                string.Equals(syl, missingSyl, StringComparison.OrdinalIgnoreCase),
                syl.ToLowerInvariant()))
            .ToList();

        return new Exercise
        {
            Id = NextGuid(rng),
            Type = ExerciseType.SyllableCloze,
            Skill = skill,
            Difficulty = difficulty,
            Instruction = "Qual sílaba completa a ponte da palavra?",
            PromptText = string.Join(" - ", maskedParts),
            PromptSyllables = target.Syllables,
            PromptSpeech = target.Word.ToLowerInvariant(),
            ImageKey = target.ImageKey,
            TargetSequence = [missingSyl, missingIdx.ToString()],
            ShowSyllableColors = true,
            Options = options,
            Focus = target.Word,
        };
    }

    // =========================================================================
    // 13. MemoryMatch — Memória da Floresta (Stage 5)
    // =========================================================================
    private static Exercise GenerateMemoryMatch(SkillId skill, int difficulty, IDomainRandom rng, string? focusItem)
    {
        int pairCount = difficulty <= 2 ? 3 : 4;

        var pictured = WordsForSkill(skill)
            .Where(w => w.ImageKey is not null)
            .ToList();
        var allPictured = Lexicon.PicturedWords().ToList();
        Shuffle(pictured, rng);
        Shuffle(allPictured, rng);

        var chosen = new List<WordEntry>();
        if (!string.IsNullOrWhiteSpace(focusItem))
        {
            var focused = allPictured.FirstOrDefault(w => string.Equals(w.Word, focusItem.Trim(), StringComparison.OrdinalIgnoreCase));
            if (focused is not null)
                chosen.Add(focused);
        }

        foreach (var w in pictured.Concat(allPictured))
        {
            if (chosen.Count >= pairCount) break;
            if (chosen.Any(c => string.Equals(c.Word, w.Word, StringComparison.OrdinalIgnoreCase)
                || string.Equals(c.ImageKey, w.ImageKey, StringComparison.OrdinalIgnoreCase)))
                continue;
            chosen.Add(w);
        }

        var cards = new List<(string Text, string Speech, string? ImageKey)>(pairCount * 2);
        foreach (var w in chosen)
        {
            cards.Add((w.Word, w.Word.ToLowerInvariant(), null));          // Written word card
            cards.Add((w.Word, w.Word.ToLowerInvariant(), w.ImageKey));    // Illustrated picture card
        }

        Shuffle(cards, rng);

        var options = cards
            .Select((c, idx) => new ExerciseOption(
                $"o{idx + 1}",
                c.Text,
                IsCorrect: true,
                c.Speech,
                c.ImageKey))
            .ToList();

        return new Exercise
        {
            Id = NextGuid(rng),
            Type = ExerciseType.MemoryMatch,
            Skill = skill,
            Difficulty = difficulty,
            Instruction = "Encontre os pares: junte cada palavra com sua figura!",
            PromptText = chosen[0].Word,
            PromptSyllables = chosen[0].Syllables,
            PromptSpeech = "Vire duas cartas para encontrar cada palavra e sua figura!",
            TargetSequence = chosen.Select(w => w.Word).ToList(),
            ShowSyllableColors = difficulty <= 3,
            Options = options,
            Focus = chosen[0].Word,
        };
    }

    // =========================================================================
    // 14. RiddleRead — Adivinha do Saci (Stage 5)
    // =========================================================================
    private static Exercise GenerateRiddleRead(SkillId skill, int difficulty, IDomainRandom rng, string? focusItem)
    {
        RiddleEntry? entry = null;
        if (!string.IsNullOrWhiteSpace(focusItem))
        {
            entry = RiddleAndLadderBank.Riddles.FirstOrDefault(r =>
                string.Equals(r.Answer, focusItem.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        entry ??= RiddleAndLadderBank.Riddles[rng.Next(0, RiddleAndLadderBank.Riddles.Count)];

        int distractorCount = difficulty <= 2 ? 2 : Math.Min(3, entry.Distractors.Count);
        var distractors = entry.Distractors.ToList();
        Shuffle(distractors, rng);

        var rawOptions = new List<(string Text, string ImageKey, bool IsCorrect)>
        {
            (entry.Answer, entry.ImageKey, true),
        };
        foreach (var (word, img) in distractors.Take(distractorCount))
            rawOptions.Add((word, img, false));

        Shuffle(rawOptions, rng);

        var options = rawOptions
            .Select((o, idx) => new ExerciseOption(
                $"o{idx + 1}",
                o.Text,
                o.IsCorrect,
                o.Text.ToLowerInvariant(),
                o.ImageKey))
            .ToList();

        var spokenRiddle = $"{entry.RiddleText.Replace("\n", " ")} {entry.Question}".ToLowerInvariant();
        return new Exercise
        {
            Id = NextGuid(rng),
            Type = ExerciseType.RiddleRead,
            Skill = skill,
            Difficulty = difficulty,
            Instruction = "Leia a adivinha do Saci e descubra a resposta:",
            PromptText = entry.RiddleText,
            Question = entry.Question,
            PromptSpeech = spokenRiddle,
            ShowSyllableColors = difficulty <= 2,
            Options = options,
            Focus = entry.Answer,
        };
    }

    // =========================================================================
    // 15. SentenceBuild — Trem das Frases (Stage 5)
    // =========================================================================
    private static Exercise GenerateSentenceBuild(SkillId skill, int difficulty, IDomainRandom rng, string? focusItem)
    {
        var pool = difficulty <= 2 ? SentenceBank.Simple : SentenceBank.All;
        SentenceEntry? entry = null;
        if (!string.IsNullOrWhiteSpace(focusItem))
        {
            entry = pool.FirstOrDefault(s =>
                string.Equals(s.CorrectAnswer, focusItem.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        entry ??= pool[rng.Next(0, pool.Count)];
        var tokens = entry.Sentence
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        var tiles = tokens.Select(t => (Text: t, IsCorrect: true)).ToList();

        // Add 1 gentle extra distractor word at difficulty >= 4
        if (difficulty >= 4 && entry.Distractors.Count > 0)
        {
            var extraWord = entry.Distractors[rng.Next(0, entry.Distractors.Count)].Text;
            if (!tokens.Any(t => t.TrimEnd('.', '?', '!').Equals(extraWord, StringComparison.OrdinalIgnoreCase)))
                tiles.Add((extraWord, false));
        }

        Shuffle(tiles, rng);
        // Ensure at least one swap if shuffled sequence accidentally matched target order
        if (tiles.Count >= 2 && tiles.Take(tokens.Count).Select(t => t.Text).SequenceEqual(tokens, StringComparer.Ordinal))
            (tiles[0], tiles[1]) = (tiles[1], tiles[0]);

        var options = tiles
            .Select((t, idx) => new ExerciseOption(
                $"o{idx + 1}",
                t.Text,
                t.IsCorrect,
                t.Text.TrimEnd('.', '?', '!').ToLowerInvariant()))
            .ToList();

        return new Exercise
        {
            Id = NextGuid(rng),
            Type = ExerciseType.SentenceBuild,
            Skill = skill,
            Difficulty = difficulty,
            Instruction = "Coloque as palavras em ordem para formar a frase:",
            PromptText = entry.Sentence,
            PromptSpeech = entry.Sentence.ToLowerInvariant(),
            ImageKey = entry.CorrectImageKey,
            TargetSequence = tokens,
            Options = options,
            Focus = entry.CorrectAnswer,
        };
    }

    // =========================================================================
    // 16. WordLadder — Escada Mágica (Stage 5)
    // =========================================================================
    private static Exercise GenerateWordLadder(SkillId skill, int difficulty, IDomainRandom rng, string? focusItem)
    {
        var pool = RiddleAndLadderBank.Ladders.ToList();
        if (string.Equals(skill.Value, "D.SURDAS_SONORAS", StringComparison.OrdinalIgnoreCase))
        {
            var voicing = pool.Where(p => p.PatternTag == "voicing").ToList();
            if (voicing.Count > 0) pool = voicing;
        }
        else if (string.Equals(skill.Value, "D.ESPELHADAS", StringComparison.OrdinalIgnoreCase))
        {
            var mirror = pool.Where(p => p.PatternTag == "mirror").ToList();
            if (mirror.Count > 0) pool = mirror;
        }

        WordLadderPair? pair = null;
        if (!string.IsNullOrWhiteSpace(focusItem))
        {
            pair = pool.FirstOrDefault(p =>
                string.Equals(p.TargetWord, focusItem.Trim(), StringComparison.OrdinalIgnoreCase)
                || string.Equals(p.StartWord, focusItem.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        pair ??= pool[rng.Next(0, pool.Count)];

        int optionCount = difficulty switch
        {
            1 or 2 => 3,
            3 or 4 => 4,
            _ => 5,
        };

        string targetLetter = pair.TargetChar.ToString().ToUpperInvariant();
        string startLetter = pair.StartWord[pair.DiffIndex].ToString().ToUpperInvariant();
        var chosen = new List<string> { targetLetter };

        var distractorLetters = new List<string>();
        if (VisualConfusables.TryGetValue(targetLetter, out var conf))
            distractorLetters.AddRange(conf);
        distractorLetters.AddRange(["A", "E", "O", "B", "D", "P", "G", "C", "F", "V", "M", "S", "T", "R", "L"]);

        var cleanDistractors = distractorLetters
            .Where(l => !string.Equals(l, targetLetter, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(l, startLetter, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (difficulty <= 2)
            Shuffle(cleanDistractors, rng);

        foreach (var d in cleanDistractors)
        {
            if (chosen.Count >= optionCount) break;
            chosen.Add(d);
        }

        Shuffle(chosen, rng);

        var options = chosen
            .Select((l, idx) => new ExerciseOption(
                $"o{idx + 1}",
                l,
                string.Equals(l, targetLetter, StringComparison.OrdinalIgnoreCase),
                Lexicon.LetterSpeech(l)))
            .ToList();

        var targetEntry = Lexicon.FindWord(pair.TargetWord);
        return new Exercise
        {
            Id = NextGuid(rng),
            Type = ExerciseType.WordLadder,
            Skill = skill,
            Difficulty = difficulty,
            Instruction = $"Troque uma letra de {pair.StartWord} para formar {pair.TargetWord}:",
            PromptText = pair.StartWord,
            Question = pair.TargetWord,
            PromptSyllables = targetEntry?.Syllables ?? [],
            PromptSpeech = $"Qual letra muda em {pair.StartWord.ToLowerInvariant()} para formar {pair.TargetWord.ToLowerInvariant()}?",
            ImageKey = pair.TargetImageKey ?? pair.StartImageKey,
            TargetSequence = [pair.StartWord, pair.TargetWord, pair.DiffIndex.ToString(), targetLetter],
            ShowSyllableColors = difficulty <= 3,
            Options = options,
            Focus = pair.TargetWord,
        };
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
    // Helpers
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
