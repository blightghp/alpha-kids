using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Art;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;

namespace AlphaKids.Domain.Tests;

public sealed class IntakeTriageAndInsightsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 14, 30, 0, TimeSpan.FromHours(-3));

    [Fact]
    public void Evaluate_ZeroStageHighMirrorAndAuditoryRisk_ConfiguresMaximumDyslexiaSupport()
    {
        var answers = new Dictionary<string, string>
        {
            ["q_stage"] = "stage_0",
            ["q_mirror"] = "mirror_high",
            ["q_phonology"] = "phono_high_risk",
            ["q_visual"] = "vis_bastao_cor",
            ["q_attention"] = "att_short",
            ["q_theme"] = "theme_praia",
            ["q_goal"] = "goal_dyslexia",
        };

        var eval = IntakeTriageEngine.Evaluate(answers, childAgeYears: 6, Now);

        Assert.Equal(ReadingLevel.PreSilabico, eval.Profile.EstimatedLevel);
        Assert.Equal(1, eval.Profile.RecommendedStartWorld);
        Assert.Equal(LetterCase.Upper, eval.RecommendedSettings.LetterCase);
        Assert.True(eval.RecommendedSettings.AlwaysShowSyllableColors);
        Assert.Equal(SpeechSpeed.Slow, eval.RecommendedSettings.SpeechSpeed);
        Assert.Equal(6, eval.RecommendedSettings.SessionLength);
        Assert.True(eval.Profile.VisualMirrorRisk >= 80);
        Assert.True(eval.Profile.AuditoryDiscriminationRisk >= 80);
        Assert.Contains(ExerciseType.MirrorLetters, eval.Profile.PrioritizedGames);
        Assert.Contains(ExerciseType.LetterTrace, eval.Profile.PrioritizedGames);
        Assert.Contains(ExerciseType.Rhyme, eval.Profile.PrioritizedGames);
        Assert.NotEmpty(eval.Profile.GuidanceSteps);
    }

    [Fact]
    public void Evaluate_FluentReaderLowRisk_EnablesLowercaseAndAdvancedWorld()
    {
        var answers = new Dictionary<string, string>
        {
            ["q_stage"] = "stage_4",
            ["q_mirror"] = "mirror_low",
            ["q_phonology"] = "phono_strong",
            ["q_visual"] = "vis_minuscula",
            ["q_attention"] = "att_long",
            ["q_theme"] = "theme_folclore",
            ["q_goal"] = "goal_fluency",
        };

        var eval = IntakeTriageEngine.Evaluate(answers, childAgeYears: 9, Now);

        Assert.Equal(ReadingLevel.Fluente, eval.Profile.EstimatedLevel);
        Assert.Equal(5, eval.Profile.RecommendedStartWorld);
        Assert.Equal(LetterCase.Lower, eval.RecommendedSettings.LetterCase);
        Assert.False(eval.RecommendedSettings.AlwaysShowSyllableColors);
        Assert.Equal(10, eval.RecommendedSettings.SessionLength);
        Assert.Equal(WorldTheme.Folclore, eval.Profile.FavoriteTheme);
        Assert.Contains(ExerciseType.SentenceRead, eval.Profile.PrioritizedGames);
    }

    [Fact]
    public void ApplyToProfile_AppliesSettingsPreferencesAndUnlocksRecommendedWorld()
    {
        var profile = new ChildProfile { Name = "Bia" };
        var answers = new Dictionary<string, string>
        {
            ["q_stage"] = "stage_2",
            ["q_mirror"] = "mirror_high",
            ["q_phonology"] = "phono_mid_risk",
            ["q_visual"] = "vis_bastao_cor",
            ["q_attention"] = "att_medium",
            ["q_theme"] = "theme_arraial",
            ["q_goal"] = "goal_syllables",
        };

        var eval = IntakeTriageEngine.Evaluate(answers, 8, Now);
        IntakeTriageEngine.ApplyToProfile(profile, eval, markPlacementDone: true);

        Assert.NotNull(profile.Triage);
        Assert.True(profile.PlacementCompleted);
        Assert.True(profile.Settings.AlwaysShowSyllableColors);
        Assert.NotEmpty(profile.PreferredExerciseTypes);
        Assert.Contains(eval.Profile.RecommendedStartWorld, profile.UnlockedWorlds);
    }

    [Fact]
    public void SessionPlanner_FavorsTriagePreferredExerciseTypes()
    {
        var profile = new ChildProfile { Name = "Caio" };
        Domain.Curriculum.Curriculum.EnsureAllSkills(profile);
        profile.PreferredExerciseTypes = [ExerciseType.LetterTrace];

        // Master World 1 phonological awareness so vowels (which offer LetterSound + LetterTrace) are on frontier
        foreach (var id in new[] { "PA.RIMA", "PA.SILABAS", "PA.SOM_INICIAL" })
            profile.Skills[id].Mastered = true;

        var rng = new SeededDomainRandom(123);
        int traceCount = 0;
        for (int i = 0; i < 40; i++)
        {
            var planned = SessionPlanner.PickNext(profile, 1, [], rng);
            if (planned.PreferredType == ExerciseType.LetterTrace)
                traceCount++;
        }

        Assert.True(traceCount >= 22, $"Expected triage-preferred LetterTrace to be chosen frequently, got {traceCount}/40");
    }

    [Fact]
    public void NeuroLiteracyInsights_HasRichCoverageValidIconsAndNoRestrictedAuthorMentions()
    {
        Assert.True(NeuroLiteracyInsights.All.Count >= 40);
        Assert.Equal(NeuroLiteracyInsights.All.Count, NeuroLiteracyInsights.All.Select(i => i.Id).Distinct().Count());

        // All 6 knowledge categories represented
        foreach (var cat in Enum.GetValues<InsightCategory>())
            Assert.Contains(NeuroLiteracyInsights.All, i => i.Category == cat);

        // Must preserve core scientific & cultural knowledge WITHOUT naming restricted authors or book titles
        string[] forbiddenB64 =
        [
            "UGF1bG8gRnJlaXJl",
            "RnJlaXJl",
            "U3RhbmlzbGFz",
            "RGVoYWVuZQ==",
        ];
        string[] forbiddenTerms = forbiddenB64
            .Select(b => System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(b)))
            .Concat(
            [
                "Os Neurônios da Leitura",
                "Como Aprendemos",
                "Pedagogia da Autonomia",
                "Pedagogia do Oprimido",
                "Pedagogia da Indignação",
                "Importância do Ato de Ler",
            ])
            .ToArray();

        Assert.All(NeuroLiteracyInsights.All, i =>
        {
            Assert.True(ArtKeys.IsWordPicture(i.IconKey), $"Invalid IconKey '{i.IconKey}' on insight '{i.Id}'");
            Assert.False(string.IsNullOrWhiteSpace(i.HookQuestion));
            Assert.False(string.IsNullOrWhiteSpace(i.Body));
            Assert.False(string.IsNullOrWhiteSpace(i.AlphaKidsBridge));

            string combined = $"{i.Id} {i.CategoryBadge} {i.HookQuestion} {i.Body} {i.SourceCitation} {i.AlphaKidsBridge}";
            foreach (var term in forbiddenTerms)
            {
                Assert.DoesNotContain(term, combined, StringComparison.OrdinalIgnoreCase);
            }
        });

        // Core knowledge pillars preserved
        Assert.Contains(NeuroLiteracyInsights.All, i => i.Body.Contains("reciclagem neuronal", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(NeuroLiteracyInsights.All, i => i.Body.Contains("4 pilares", StringComparison.OrdinalIgnoreCase) || i.HookQuestion.Contains("4 Pilares", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(NeuroLiteracyInsights.All, i => i.HookQuestion.Contains("leitura do mundo", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void NeuroLiteracyInsights_PickContextual_RespectsProfileAndAvoidsRepeats()
    {
        var profile = new ChildProfile
        {
            Name = "Nina",
            Triage = new TriageProfile { VisualMirrorRisk = 85 },
        };
        var rng = new Random(7);
        var shown = new HashSet<string>(StringComparer.Ordinal);

        var first = NeuroLiteracyInsights.PickContextual("mirror", profile, rng, shown);
        var second = NeuroLiteracyInsights.PickContextual("mirror", profile, rng, shown);

        Assert.NotEqual(first.Id, second.Id);
        Assert.True(first.ContextTags.Contains("mirror") || first.ContextTags.Contains("dyslexia"));
    }
}
