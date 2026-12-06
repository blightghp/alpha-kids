using AlphaKids.Domain.Progress;

namespace AlphaKids.Domain.Adaptive;

/// <summary>
/// Hybrid Educational Elo / Item Response Theory (3PL Logistic) Continuous Calibrator
/// (Pelánek, Computers &amp; Education 2016; MATH_AND_SYSTEMS_SPEC §6.2, ADR-0008 / ADR-0010).
/// Works alongside <see cref="KnowledgeTracer"/> (BKT) in O(1) with zero heap allocations to target
/// the child's Zone of Proximal Development (<c>P ∈ [0.72, 0.85]</c>).
/// </summary>
public static class EloIrtCalibrator
{
    public const double MinTheta = -3.0;
    public const double MaxTheta = 3.0;
    public const double DefaultUncertaintyU = 0.85;
    public const double DefaultDecayW = 0.06;
    public const double ItemLearningRateKb = 0.12;
    public const double DefaultDiscriminationA = 1.25;

    /// <summary>
    /// Computes 3PL logistic probability of a first-try correct response:
    /// <c>P(correct | θ, b, a, c) = c + (1 - c) / (1 + exp(-a * (θ - b)))</c>.
    /// </summary>
    public static double PredictSuccessProbability(
        double childTheta,
        double itemDifficultyB,
        int optionCount = 4,
        double discriminationA = DefaultDiscriminationA)
    {
        var theta = double.IsFinite(childTheta) ? Math.Clamp(childTheta, MinTheta, MaxTheta) : 0.0;
        var b = double.IsFinite(itemDifficultyB) ? Math.Clamp(itemDifficultyB, MinTheta, MaxTheta) : 0.0;
        var a = double.IsFinite(discriminationA) ? Math.Clamp(discriminationA, 0.4, 2.5) : DefaultDiscriminationA;
        var c = optionCount >= 2 ? Math.Clamp(1.0 / optionCount, 0.08, 0.45) : 0.15;

        var z = Math.Clamp(-a * (theta - b), -18.0, 18.0);
        var logistic = 1.0 / (1.0 + Math.Exp(z));
        return Math.Clamp(c + ((1.0 - c) * logistic), 0.01, 0.99);
    }

    /// <summary>
    /// Updates both <see cref="ChildProfile.ChildTheta"/> and <see cref="SkillState.EloDifficulty"/> in O(1)
    /// from one observed exercise outcome. Returns the predicted success probability prior to the update.
    /// </summary>
    public static double Update(
        ChildProfile profile,
        SkillState skillState,
        bool firstTryCorrect,
        int optionCount)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(skillState);

        var theta = double.IsFinite(profile.ChildTheta) ? Math.Clamp(profile.ChildTheta, MinTheta, MaxTheta) : 0.0;
        var itemB = double.IsFinite(skillState.EloDifficulty) ? Math.Clamp(skillState.EloDifficulty, MinTheta, MaxTheta) : 0.0;

        var predicted = PredictSuccessProbability(theta, itemB, optionCount);
        var observed = firstTryCorrect ? 1.0 : 0.0;
        var residual = observed - predicted;

        var totalAttempts = Math.Max(0, profile.RecentAnswers.Count + skillState.Attempts);
        var kChild = DefaultUncertaintyU / (1.0 + (DefaultDecayW * totalAttempts));

        profile.ChildTheta = Math.Clamp(theta + (kChild * residual), MinTheta, MaxTheta);
        skillState.EloDifficulty = Math.Clamp(itemB - (ItemLearningRateKb * residual), MinTheta, MaxTheta);
        return predicted;
    }

    /// <summary>
    /// Recommends an integer exercise difficulty (<c>1..5</c>) keeping expected success probability inside the
    /// sweet-spot Zone of Proximal Development (<c>0.72..0.85</c>).
    /// </summary>
    public static int RecommendZpdDifficulty(double childTheta, double skillItemB, int currentDifficulty)
    {
        var baseDiff = Math.Clamp(currentDifficulty, 1, 5);
        var gap = (double.IsFinite(childTheta) ? childTheta : 0.0) - (double.IsFinite(skillItemB) ? skillItemB : 0.0);

        if (gap >= 1.15) return Math.Min(5, baseDiff + 1);
        if (gap <= -0.95) return Math.Max(1, baseDiff - 1);
        return baseDiff;
    }

    /// <summary>Maps continuous <c>θ ∈ [-3, 3]</c> to a warm educator-friendly Brazilian Portuguese label.</summary>
    public static string FormatThetaBand(double childTheta)
    {
        var t = double.IsFinite(childTheta) ? childTheta : 0.0;
        return t switch
        {
            < -0.8 => "Em consolidação inicial",
            < 0.35 => "Zona de crescimento equilibrada (ZDP)",
            < 1.25 => "Ritmo confiante e consistente",
            _ => "Alta fluência e autonomia",
        };
    }
}
