using AlphaKids.Domain.Progress;

namespace AlphaKids.Domain.Adaptive;

/// <summary>
/// Zone of Proximal Development (ZPD) difficulty controller keeping rolling accuracy in the 70–85 % band.
/// </summary>
public static class DifficultyController
{
    public const int MinDifficulty = 1;
    public const int MaxDifficulty = 5;
    public const int MinWindow = 3;
    public const int MaxWindow = 5;
    public const double StepUpThreshold = 0.85;
    public const double StepDownThreshold = 0.65;

    /// <summary>
    /// Evaluates <see cref="SkillState.Recent"/> and steps <see cref="SkillState.Difficulty"/>
    /// up (&gt; 85 %) or down (&lt; 65 %) within [1, 5]. Clears the recent burst when difficulty
    /// changes so the child is evaluated fresh at the new level without double-bumping.
    /// </summary>
    public static int Adjust(SkillState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        int current = Math.Clamp(state.Difficulty, MinDifficulty, MaxDifficulty);
        state.Difficulty = current;

        if (state.Recent.Count < MinWindow)
            return current;

        int windowSize = Math.Min(state.Recent.Count, MaxWindow);
        int start = state.Recent.Count - windowSize;
        int correct = 0;
        for (int i = start; i < state.Recent.Count; i++)
        {
            if (state.Recent[i])
                correct++;
        }

        double accuracy = (double)correct / windowSize;
        int next = current;

        if (accuracy > StepUpThreshold)
            next = Math.Min(MaxDifficulty, current + 1);
        else if (accuracy < StepDownThreshold)
            next = Math.Max(MinDifficulty, current - 1);

        if (next != current)
        {
            state.Difficulty = next;
            state.Recent.Clear();
        }

        return state.Difficulty;
    }
}
