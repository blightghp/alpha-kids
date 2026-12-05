using AlphaKids.Domain.Progress;

namespace AlphaKids.Domain.Adaptive;

/// <summary>
/// Four-parameter Bayesian Knowledge Tracing (BKT) engine per curriculum skill.
/// </summary>
public static class KnowledgeTracer
{
    public const double InitialPKnown = 0.15;
    public const double MasteryThreshold = 0.95;
    public const int MinAttemptsForMastery = 3;
    public const double PTransit = 0.20;
    public const double PSlip = 0.10;
    public const double PGuessDefault = 0.25;
    public const double ReviewDropThreshold = 0.70;
    public const int MaxRecent = 10;

    /// <summary>
    /// Updates <paramref name="state"/> from one exercise observation.
    /// Returns <see langword="true"/> if the skill crossed into mastery on this update.
    /// </summary>
    public static bool Update(SkillState state, bool firstTryCorrect, int optionCount, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(state);

        double pKnown = Math.Clamp(state.PKnown, 0.001, 0.999);
        double pGuess = optionCount >= 2
            ? Math.Clamp(1.0 / optionCount, 0.10, 0.50)
            : PGuessDefault;

        double pNext;
        if (firstTryCorrect)
        {
            double numerator = pKnown * (1.0 - PSlip);
            double denominator = numerator + ((1.0 - pKnown) * pGuess);
            double posterior = denominator > 0 ? numerator / denominator : pKnown;
            pNext = posterior + ((1.0 - posterior) * PTransit);
        }
        else
        {
            double numerator = pKnown * PSlip;
            double denominator = numerator + ((1.0 - pKnown) * (1.0 - pGuess));
            pNext = denominator > 0 ? numerator / denominator : pKnown;
        }

        state.PKnown = Math.Clamp(pNext, 0.0, 1.0);
        state.Attempts++;
        if (firstTryCorrect)
            state.FirstTryCorrect++;

        state.Recent.Add(firstTryCorrect);
        while (state.Recent.Count > MaxRecent)
            state.Recent.RemoveAt(0);

        bool newlyMastered = false;
        if (!state.Mastered && state.PKnown >= MasteryThreshold && state.Attempts >= MinAttemptsForMastery)
        {
            state.Mastered = true;
            state.MasteredAt = now;
            newlyMastered = true;
        }

        return newlyMastered;
    }

    /// <summary>True when a previously mastered skill has experienced repeated errors and needs review.</summary>
    public static bool NeedsMaintenanceReview(SkillState state) =>
        state.Mastered && state.PKnown < ReviewDropThreshold;
}
