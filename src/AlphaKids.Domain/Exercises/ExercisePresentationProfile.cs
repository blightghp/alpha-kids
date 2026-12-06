using AlphaKids.Domain.Common;

namespace AlphaKids.Domain.Exercises;

/// <summary>
/// Gradual picture scaffolding withdrawal tiers for developing independent decoding (Stage P-05 / A-12):
/// <list type="bullet">
///   <item><see cref="FullSupport"/>: picture cues + syllable coloring active (early decoding / difficulties 1–2).</item>
///   <item><see cref="HintOnly"/>: transitional support — text leads while hints remain immediately available (difficulties 3–4).</item>
///   <item><see cref="AutonomousText"/>: clean text-first reading without distracting option pictures on advanced comprehension (difficulty 5).</item>
/// </list>
/// </summary>
public enum PictureScaffoldingMode
{
    FullSupport = 0,
    HintOnly = 1,
    AutonomousText = 2,
}

/// <summary>Immutable presentation configuration resolved from curriculum skill and difficulty.</summary>
public readonly record struct ExercisePresentationProfile(
    PictureScaffoldingMode PictureMode,
    bool ShowSyllableColors,
    bool FadeSentenceOptionPictures)
{
    public static ExercisePresentationProfile Default => new(PictureScaffoldingMode.FullSupport, true, false);

    /// <summary>Resolves the dyslexia-safe scaffolding level for a given <paramref name="skill"/> and <paramref name="difficulty"/> (1..5).</summary>
    public static ExercisePresentationProfile Resolve(SkillId skill, int difficulty)
    {
        var d = Math.Clamp(difficulty, 1, 5);
        var isAdvancedFluency = skill.Category is "F" or "G" or "C";

        if (d <= 2)
            return new ExercisePresentationProfile(PictureScaffoldingMode.FullSupport, ShowSyllableColors: true, FadeSentenceOptionPictures: false);

        if (d <= 4)
            return new ExercisePresentationProfile(
                PictureScaffoldingMode.HintOnly,
                ShowSyllableColors: d <= 3,
                FadeSentenceOptionPictures: isAdvancedFluency && d == 4);

        return new ExercisePresentationProfile(
            PictureScaffoldingMode.AutonomousText,
            ShowSyllableColors: false,
            FadeSentenceOptionPictures: true);
    }
}
