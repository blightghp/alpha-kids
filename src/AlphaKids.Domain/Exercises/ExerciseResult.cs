namespace AlphaKids.Domain.Exercises;

/// <summary>
/// The outcome of one exercise, reported by the minigame and fed to the adaptive engine.
/// </summary>
/// <param name="Exercise">The exercise played.</param>
/// <param name="Errors">Number of wrong attempts before solving (0 = first-try correct).</param>
/// <param name="RevealedAnswer">True when the scaffolding showed the answer (3rd error) — counts as incorrect.</param>
/// <param name="HintUsed">True when a hint was shown (2nd error) or the child pressed the hint button.</param>
/// <param name="WrongResponses">Texts of the wrong options chosen (e.g. "D" when the target was "B"), in order.</param>
/// <param name="Duration">Time from first interaction possibility to finish.</param>
public sealed record ExerciseResult(
    Exercise Exercise,
    int Errors,
    bool RevealedAnswer,
    bool HintUsed,
    IReadOnlyList<string> WrongResponses,
    TimeSpan Duration)
{
    /// <summary>First-try correct without help — the observation used by knowledge tracing.</summary>
    public bool FirstTryCorrect => Errors == 0 && !RevealedAnswer && !HintUsed;

    /// <summary>The child reached the answer on their own (possibly after errors).</summary>
    public bool Solved => !RevealedAnswer;
}
