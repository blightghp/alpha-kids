using AlphaKids.Domain.Common;
using AlphaKids.Domain.Curriculum;

namespace AlphaKids.Domain.Exercises;

public static partial class ExerciseGenerator
{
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
}
