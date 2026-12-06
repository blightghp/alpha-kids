using AlphaKids.Domain.Common;
using AlphaKids.Domain.Curriculum;

namespace AlphaKids.Domain.Exercises;

public static partial class ExerciseGenerator
{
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
}
