using AlphaKids.Domain.Common;
using AlphaKids.Domain.Curriculum;

namespace AlphaKids.Domain.Exercises;

public static partial class ExerciseGenerator
{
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
}
