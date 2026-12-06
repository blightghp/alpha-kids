namespace AlphaKids.Domain.Adaptive;

/// <summary>Empathetic autonomous tutoring action selected by <see cref="UtilityTutorBrain"/> for Lalá.</summary>
public enum TutorAction
{
    /// <summary>Stay warmly supportive in the background without interrupting flow.</summary>
    QuietFlowSupport = 0,

    /// <summary>Activate glowing visual hint and point physically toward target via 2-Bone IK.</summary>
    PointWithIkHint = 1,

    /// <summary>Automatically highlight alternating syllable colors to relieve visual crowding/fatigue.</summary>
    EnableSyllableColors = 2,

    /// <summary>Replay the spoken phonics cue slowly and clearly for auditory hesitation.</summary>
    ReplaySlowAudioCue = 3,

    /// <summary>Calm rapid impulsive taps with a gentle "Sem pressa! Ouça com atenção!" cue.</summary>
    SlowDownAndFocus = 4,

    /// <summary>Warmly suggest resting eyes / taking a short healthy break.</summary>
    SuggestGentleBreak = 5,

    /// <summary>Celebrate confident mastery streak and signal readiness to advance.</summary>
    CelebrateAndChallenge = 6,
}

/// <summary>Live session context evaluated by <see cref="UtilityTutorBrain"/> in O(1) with zero heap allocations.</summary>
public readonly record struct TutorWorldContext(
    CognitiveState CognitiveState,
    int ErrorsOnCurrentItem,
    float SecondsOnCurrentItem,
    bool HintAlreadyActive,
    bool SyllableColorsAlreadyOn,
    int ConsecutiveFirstTryCorrect,
    float SessionMinutes,
    bool IsReadingExercise);

/// <summary>Result of one Utility AI evaluation pass.</summary>
public readonly record struct TutorDecision(
    TutorAction Action,
    float UtilityScore,
    string? GentleBannerPtBr,
    bool ShouldActivateSyllableColors,
    bool ShouldTriggerIkHint,
    bool ShouldReplayAudio);

/// <summary>
/// Continuous Utility AI (IAUS — Mark &amp; Lewis, GDC 2015; MATH_AND_SYSTEMS_SPEC §6.1, ADR-0010):
/// evaluates normalized response curves with multiplicative compensation and anti-oscillation hysteresis
/// (<c>b_hyst = 0.08</c>) in &lt; 0.01 ms CPU and <b>0 bytes/frame GC</b>.
/// </summary>
public sealed class UtilityTutorBrain
{
    public const float HysteresisBonus = 0.08f;

    private TutorAction _previousAction = TutorAction.QuietFlowSupport;

    public TutorAction LastAction => _previousAction;

    public void Reset() => _previousAction = TutorAction.QuietFlowSupport;

    /// <summary>Evaluates all 7 candidate Lalá tutoring actions and selects the highest-utility action (zero allocations).</summary>
    public TutorDecision Evaluate(in TutorWorldContext ctx)
    {
        var secs = float.IsFinite(ctx.SecondsOnCurrentItem) ? Math.Clamp(ctx.SecondsOnCurrentItem, 0f, 120f) : 0f;
        var mins = float.IsFinite(ctx.SessionMinutes) ? Math.Clamp(ctx.SessionMinutes, 0f, 60f) : 0f;
        var errs = Math.Clamp(ctx.ErrorsOnCurrentItem, 0, 5);
        var streak = Math.Clamp(ctx.ConsecutiveFirstTryCorrect, 0, 12);

        // 1. QuietFlowSupport — default preferred action when child is calmly in flow
        var uQuiet = Score(
            TutorAction.QuietFlowSupport,
            ctx.CognitiveState == CognitiveState.IdealFlow ? 0.92f : 0.42f,
            errs == 0 ? 0.88f : 0.30f,
            InverseLinear(secs, 6f, 22f));

        // 2. PointWithIkHint — gently point with 2-Bone IK when stalled or after error and hint isn't active yet
        var uIkHint = ctx.HintAlreadyActive
            ? 0f
            : Score(
                TutorAction.PointWithIkHint,
                MathF.Max(Linear(errs, 0.5f, 2.0f), Linear(secs, 11f, 22f)),
                ctx.CognitiveState is CognitiveState.VisualFatigue or CognitiveState.AuditoryHesitation ? 0.95f : 0.68f,
                0.85f);

        // 3. EnableSyllableColors — relieve visual fatigue/mirror crowding automatically on reading tasks
        var uSylColors = ctx.SyllableColorsAlreadyOn
            ? 0f
            : Score(
                TutorAction.EnableSyllableColors,
                ctx.CognitiveState == CognitiveState.VisualFatigue ? 0.98f : 0.25f,
                ctx.IsReadingExercise ? 0.96f : 0.35f,
                MathF.Max(0.55f, Linear(errs, 0f, 2f)));

        // 4. ReplaySlowAudioCue — help auditory hesitation after calm pause or voicing error
        var uReplay = Score(
            TutorAction.ReplaySlowAudioCue,
            ctx.CognitiveState == CognitiveState.AuditoryHesitation ? 0.96f : 0.22f,
            MathF.Max(Linear(secs, 8f, 18f), Linear(errs, 0.5f, 2f)),
            0.84f);

        // 5. SlowDownAndFocus — calm rapid impulsive clicking without ever scolding
        var uSlowDown = Score(
            TutorAction.SlowDownAndFocus,
            ctx.CognitiveState == CognitiveState.ImpulsiveGuessing ? 0.98f : 0.14f,
            errs >= 1 ? 0.94f : 0.42f,
            InverseLinear(secs, 0.5f, 5.0f));

        // 6. SuggestGentleBreak — healthy dyslexia eye-rest reminder when sustained fatigue is detected
        var uBreak = Score(
            TutorAction.SuggestGentleBreak,
            ctx.CognitiveState == CognitiveState.NeedsGentleBreak ? 0.98f : 0.12f,
            MathF.Max(Linear(mins, 7f, 14f), Linear(errs, 1.5f, 3f)),
            0.88f);

        // 7. CelebrateAndChallenge — praise high momentum when child is soaring!
        var uCelebrate = Score(
            TutorAction.CelebrateAndChallenge,
            ctx.CognitiveState == CognitiveState.ReadyToAdvance ? 0.96f : 0.20f,
            Linear(streak, 2f, 5f),
            errs == 0 ? 0.92f : 0.10f);

        var bestAction = TutorAction.QuietFlowSupport;
        var bestScore = uQuiet;

        PickBest(TutorAction.PointWithIkHint, uIkHint, ref bestAction, ref bestScore);
        PickBest(TutorAction.EnableSyllableColors, uSylColors, ref bestAction, ref bestScore);
        PickBest(TutorAction.ReplaySlowAudioCue, uReplay, ref bestAction, ref bestScore);
        PickBest(TutorAction.SlowDownAndFocus, uSlowDown, ref bestAction, ref bestScore);
        PickBest(TutorAction.SuggestGentleBreak, uBreak, ref bestAction, ref bestScore);
        PickBest(TutorAction.CelebrateAndChallenge, uCelebrate, ref bestAction, ref bestScore);

        _previousAction = bestAction;
        return BuildDecision(bestAction, bestScore);
    }

    /// <summary>IAUS multiplicative compensation + hysteresis (MATH_AND_SYSTEMS_SPEC §6.1).</summary>
    public static float CompensatedUtility(float c1, float c2, float c3, bool applyHysteresis)
    {
        var x1 = Math.Clamp(float.IsFinite(c1) ? c1 : 0f, 0f, 1f);
        var x2 = Math.Clamp(float.IsFinite(c2) ? c2 : 0f, 0f, 1f);
        var x3 = Math.Clamp(float.IsFinite(c3) ? c3 : 0f, 0f, 1f);

        var p = x1 * x2 * x3;
        const float modFactor = 1f - (1f / 3f); // 1 - 1/k for k = 3 considerations
        var makeup = (1f - p) * modFactor;
        var compensated = p + (makeup * p);
        return compensated + (applyHysteresis ? HysteresisBonus : 0f);
    }

    private float Score(TutorAction action, float c1, float c2, float c3) =>
        CompensatedUtility(c1, c2, c3, action == _previousAction);

    private static void PickBest(TutorAction candidate, float score, ref TutorAction bestAction, ref float bestScore)
    {
        if (score > bestScore)
        {
            bestScore = score;
            bestAction = candidate;
        }
    }

    private static float Linear(float value, float min, float max) =>
        max <= min ? 0f : Math.Clamp((value - min) / (max - min), 0f, 1f);

    private static float InverseLinear(float value, float min, float max) =>
        1f - Linear(value, min, max);

    private static TutorDecision BuildDecision(TutorAction action, float score) => action switch
    {
        TutorAction.PointWithIkHint => new(action, score, "Olha onde minha asa está apontando!", false, true, false),
        TutorAction.EnableSyllableColors => new(action, score, "Acendi as cores das sílabas para ajudar!", true, false, false),
        TutorAction.ReplaySlowAudioCue => new(action, score, "Vamos ouvir o som bem devagarinho!", false, false, true),
        TutorAction.SlowDownAndFocus => new(action, score, "Sem pressa! Ouça e olhe com calma!", false, false, true),
        TutorAction.SuggestGentleBreak => new(action, score, "Você está indo bem! Respire fundo um segundinho!", false, false, false),
        TutorAction.CelebrateAndChallenge => new(action, score, "Uau! Que ritmo incrível na leitura!", false, false, false),
        _ => new(TutorAction.QuietFlowSupport, score, null, false, false, false),
    };
}
