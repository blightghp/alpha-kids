using AlphaKids.Domain.Common;

namespace AlphaKids.Domain.Exercises;

/// <summary>
/// A single answer option shown by a minigame.
/// </summary>
/// <param name="Id">Unique id inside the exercise (e.g. "o1").</param>
/// <param name="Text">Text drawn on the option (letter, syllable, word, number). Always UPPERCASE in the domain;
/// the game applies the profile letter-case setting when drawing.</param>
/// <param name="IsCorrect">Whether choosing this option is correct.</param>
/// <param name="Speech">Optional text for TTS when the option is hovered/clicked (lowercase pt-BR, e.g. "bola").</param>
/// <param name="ImageKey">Optional picture key (see <see cref="Art.ArtKeys"/>).</param>
public sealed record ExerciseOption(
    string Id,
    string Text,
    bool IsCorrect,
    string? Speech = null,
    string? ImageKey = null);

/// <summary>
/// An exercise produced by the adaptive engine and played by a minigame.
/// <para>Per-type contract (generators MUST respect it; minigames MAY rely on it):</para>
/// <list type="table">
/// <item><term>LetterSound</term><description>PromptSpeech = sound cue ("mmm... macaco"). Options = 2–5 letters, exactly 1 correct. Focus = letter.</description></item>
/// <item><term>SyllableHunt</term><description>PromptSpeech = syllable ("ba"). Options = 2–6 syllables, exactly 1 correct. Focus = syllable.</description></item>
/// <item><term>WordBuild</term><description>PromptSpeech = word. ImageKey optional. TargetSequence = syllables in order. Options = all tiles
/// (each target syllable once + distractors), IsCorrect=true for tiles that belong to the word. Focus = word.</description></item>
/// <item><term>Rhyme</term><description>PromptText/PromptSpeech = reference word. Options = 2–4 words each with Speech (and ImageKey if any), exactly 1 correct.</description></item>
/// <item><term>SyllableCount</term><description>PromptText = word (shown only as hint), PromptSpeech = word, TargetSequence = its syllables,
/// Options = numbers "1".."5" (Text), exactly 1 correct (= TargetSequence.Count).</description></item>
/// <item><term>MirrorLetters</term><description>PromptText = target letter, PromptSpeech = letter name. Options = 8–16 grid cells (letters),
/// 2–5 correct (all cells equal to the target). The exercise is solved when every correct cell was found.</description></item>
/// <item><term>WordListen</term><description>PromptSpeech = word. Options = 2–5 written words (minimal pairs at high difficulty), exactly 1 correct.</description></item>
/// <item><term>WordRead</term><description>PromptText = written word (MUST NOT be spoken except as a hint), PromptSyllables = its syllables,
/// PromptSpeech = word (hint only). Options = 2–4 pictures (ImageKey always set, Text = word), exactly 1 correct.</description></item>
/// <item><term>SentenceRead</term><description>PromptText = sentence (e.g. "O GATO BEBE LEITE."), Question = comprehension question (spoken and shown),
/// PromptSpeech = sentence (hint only). Options = 2–4 words (ImageKey when available), exactly 1 correct.</description></item>
/// <item><term>LetterTrace</term><description>PromptText = letter to trace (A–Z), PromptSpeech = "a de abacaxi". TargetSequence = [letter]. Options empty.</description></item>
/// <item><term>PhonemeBlend</term><description>TargetSequence = phoneme/onset-rime chunks (e.g. ["B","O","LA"]). PromptSpeech = word. Options = 3–4 pictured words (ImageKey always set), 1 correct.</description></item>
/// <item><term>SyllableCloze</term><description>PromptText = masked word ("BA - ___ - NA"), PromptSyllables = syllables, TargetSequence = [missingSyllable, missingIndex]. Options = 3–4 syllables, 1 correct.</description></item>
/// <item><term>MemoryMatch</term><description>TargetSequence = 3–4 target words. Options = 6–8 cards (for each word: 1 text-only card + 1 pictured card, IsCorrect = true).</description></item>
/// <item><term>RiddleRead</term><description>PromptText = rhyming pt-BR riddle, Question = "QUEM SOU EU?" / "O QUE SOU EU?". Options = 3–4 pictured words, 1 correct.</description></item>
/// <item><term>SentenceBuild</term><description>PromptText = full sentence, TargetSequence = ordered word tokens. Options = shuffled word tiles (IsCorrect = true for sentence words + 0–1 distractor).</description></item>
/// <item><term>WordLadder</term><description>PromptText = start word ("PATO"), Question = target word ("GATO"), TargetSequence = [start, target, diffIndex, targetChar]. Options = 3–5 letters, 1 correct.</description></item>
/// </list>
/// </summary>
public sealed record Exercise
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required ExerciseType Type { get; init; }
    public required SkillId Skill { get; init; }

    /// <summary>1 (easiest) … 5 (hardest). Controls distractor count/similarity and visual supports.</summary>
    public int Difficulty { get; init; } = 1;

    /// <summary>Spoken instruction in pt-BR, e.g. "Estoure o balão com a letra que faz este som:".</summary>
    public required string Instruction { get; init; }

    /// <summary>The audio cue (sound, syllable, word…) — replayable with the speaker button. Lowercase pt-BR.</summary>
    public string? PromptSpeech { get; init; }

    /// <summary>The reading target drawn on screen (UPPERCASE), or null.</summary>
    public string? PromptText { get; init; }

    /// <summary>Syllable segmentation of <see cref="PromptText"/> (for colour-coding), empty if not applicable.</summary>
    public IReadOnlyList<string> PromptSyllables { get; init; } = [];

    /// <summary>Comprehension question (SentenceRead only).</summary>
    public string? Question { get; init; }

    /// <summary>Picture for the prompt (WordBuild, etc.).</summary>
    public string? ImageKey { get; init; }

    public IReadOnlyList<ExerciseOption> Options { get; init; } = [];

    /// <summary>Ordered target (WordBuild syllables, SyllableCount syllables, LetterTrace letter).</summary>
    public IReadOnlyList<string> TargetSequence { get; init; } = [];

    /// <summary>When true, the game draws syllables in alternating colours (dyslexia support).</summary>
    public bool ShowSyllableColors { get; init; }

    /// <summary>Resolved visual scaffolding profile controlling gradual withdrawal of picture support (Stage P-05).</summary>
    public ExercisePresentationProfile Presentation { get; init; } = ExercisePresentationProfile.Default;

    /// <summary>The learning item practised (letter "M", syllable "BA", word "BOLA"). Used by spaced repetition and error analysis.</summary>
    public required string Focus { get; init; }

    public IEnumerable<ExerciseOption> CorrectOptions => Options.Where(o => o.IsCorrect);
}
