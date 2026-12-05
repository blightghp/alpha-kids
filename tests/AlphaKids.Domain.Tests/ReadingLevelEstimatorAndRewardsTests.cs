using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using LiteracyCurriculum = AlphaKids.Domain.Curriculum.Curriculum;

namespace AlphaKids.Domain.Tests;

public sealed class ReadingLevelEstimatorAndRewardsTests
{
    [Fact]
    public void Estimate_ProgressesSmoothlyFrom0To5AsUnitsAreMastered()
    {
        var profile = new ChildProfile { Skills = LiteracyCurriculum.InitialSkills() };
        Assert.Equal(ReadingLevel.PreSilabico, ReadingLevelEstimator.Estimate(profile));

        // Master World 1 -> Silábico (1)
        MasterWorld(profile, 1);
        Assert.Equal(ReadingLevel.Silabico, ReadingLevelEstimator.Estimate(profile));

        // Master half of World 2 (first 6 consonants' letters + syllable families) -> Silábico-alfabético (2)
        foreach (var skill in WorldCatalog.Get(2).Skills.Take(12))
            MarkMastered(profile, skill);
        Assert.Equal(ReadingLevel.SilabicoAlfabetico, ReadingLevelEstimator.Estimate(profile));

        // Master World 2 -> Alfabético (3)
        MasterWorld(profile, 2);
        Assert.Equal(ReadingLevel.Alfabetico, ReadingLevelEstimator.Estimate(profile));

        // Master World 3 + half of World 4 -> Alfabético-ortográfico (4)
        MasterWorld(profile, 3);
        foreach (var skill in WorldCatalog.Get(4).Skills.Take(4))
            MarkMastered(profile, skill);
        Assert.Equal(ReadingLevel.Ortografico, ReadingLevelEstimator.Estimate(profile));

        // Master World 5 -> Leitor fluente (5)
        MasterWorld(profile, 5);
        Assert.Equal(ReadingLevel.Fluente, ReadingLevelEstimator.Estimate(profile));
    }

    [Fact]
    public void Estimate_NeverDemotesBelowExistingLevel()
    {
        var profile = new ChildProfile
        {
            Level = ReadingLevel.Alfabetico,
            Skills = LiteracyCurriculum.InitialSkills(),
        };

        Assert.Equal(ReadingLevel.Alfabetico, ReadingLevelEstimator.Estimate(profile));
    }

    [Fact]
    public void ComputeUnlockedWorlds_World1AlwaysUnlocked()
    {
        var profile = new ChildProfile
        {
            UnlockedWorlds = [],
            Skills = LiteracyCurriculum.InitialSkills(),
        };

        var unlocked = ReadingLevelEstimator.ComputeUnlockedWorlds(profile);

        Assert.Equal([1], unlocked);
    }

    [Fact]
    public void ComputeUnlockedWorlds_UnlocksNextWorldAt80PercentPreviousWorldMastery()
    {
        var profile = new ChildProfile
        {
            Level = ReadingLevel.Alfabetico,
            UnlockedWorlds = [1, 2, 3],
            Skills = LiteracyCurriculum.InitialSkills(),
        };
        MasterWorld(profile, 1);
        MasterWorld(profile, 2);

        // World 3 has 4 skills; mastering 3 (75%) is below 80%, mastering 4 (100%) unlocks World 4
        var world3Skills = WorldCatalog.Get(3).Skills;
        MarkMastered(profile, world3Skills[0]);
        MarkMastered(profile, world3Skills[1]);
        MarkMastered(profile, world3Skills[2]);
        Assert.DoesNotContain(4, ReadingLevelEstimator.ComputeUnlockedWorlds(profile));

        MarkMastered(profile, world3Skills[3]);
        Assert.Contains(4, ReadingLevelEstimator.ComputeUnlockedWorlds(profile));
    }

    [Fact]
    public void ComputeUnlockedWorlds_NeverRelocksAlreadyUnlockedWorld()
    {
        var profile = new ChildProfile
        {
            Level = ReadingLevel.PreSilabico,
            UnlockedWorlds = [1, 2],
            Skills = LiteracyCurriculum.InitialSkills(),
        };

        var unlocked = ReadingLevelEstimator.ComputeUnlockedWorlds(profile);

        Assert.Contains(1, unlocked);
        Assert.Contains(2, unlocked);
    }

    [Fact]
    public void WorldProgress_UntouchedIsZeroAndFullyMasteredIsOne()
    {
        var profile = new ChildProfile { Skills = LiteracyCurriculum.InitialSkills() };

        Assert.Equal(0.0, ReadingLevelEstimator.WorldProgress(profile, 1));

        MasterWorld(profile, 1);
        Assert.Equal(1.0, ReadingLevelEstimator.WorldProgress(profile, 1));
    }

    [Theory]
    [InlineData(8, 0, 1)]
    [InlineData(8, 4, 1)]
    [InlineData(8, 5, 2)]
    [InlineData(8, 6, 2)]
    [InlineData(8, 7, 3)]
    [InlineData(8, 8, 3)]
    [InlineData(0, 0, 1)]
    public void RewardCalculator_StarsFollowThresholds(int total, int correct, int expectedStars)
    {
        Assert.Equal(expectedStars, RewardCalculator.CalculateStars(total, correct));
    }

    [Fact]
    public void RewardCalculator_AwardStickers_Grants1NormalAnd2OnLevelUpWithoutDuplicates()
    {
        var profile = new ChildProfile();
        var rng = new SeededDomainRandom(77);

        var normal = RewardCalculator.AwardStickers(profile, levelUp: false, rng);
        Assert.Single(normal);
        Assert.Single(profile.Stickers);

        var bonus = RewardCalculator.AwardStickers(profile, levelUp: true, rng);
        Assert.Equal(2, bonus.Count);
        Assert.Equal(3, profile.Stickers.Count);
        Assert.Equal(3, profile.Stickers.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void RewardCalculator_AwardStickers_HandlesAllStickersOwnedGracefully()
    {
        var profile = new ChildProfile
        {
            Stickers = StickerCatalog.All.Select(s => s.Key).ToList(),
        };

        var awarded = RewardCalculator.AwardStickers(profile, levelUp: true, new SeededDomainRandom(1));

        Assert.Empty(awarded);
        Assert.Equal(StickerCatalog.All.Count, profile.Stickers.Count);
    }

    [Fact]
    public void SessionPlanner_InsertsRemediationWhenErrorPatternFlagged()
    {
        var profile = new ChildProfile { Skills = LiteracyCurriculum.InitialSkills() };
        for (int i = 0; i < 4; i++)
        {
            profile.RecentAnswers.Add(new AnswerRecord
            {
                SkillId = "D.ESPELHADAS",
                ExerciseType = nameof(ExerciseType.MirrorLetters),
                Expected = "B",
                Wrong = ["D"],
                FirstTryCorrect = false,
            });
        }

        var plan = SessionPlanner.PickNext(profile, worldId: 1, [], new SeededDomainRandom(1));

        Assert.Equal("remediation", plan.Reason);
        Assert.Equal(new SkillId("D.ESPELHADAS"), plan.Skill);
        Assert.Equal("B", plan.FocusItem);
    }

    [Fact]
    public void SessionPlanner_PicksFrontierOrReviewInRequestedWorld()
    {
        var profile = new ChildProfile
        {
            Skills = LiteracyCurriculum.InitialSkills(),
            SessionsCompleted = 3,
        };
        profile.ReviewCards["L.A:A"] = new ReviewCard { Item = "A", SkillId = "L.A", Box = 1, DueSession = 1 };

        var reasons = new HashSet<string>();
        var rng = new SeededDomainRandom(42);
        for (int i = 0; i < 30; i++)
        {
            var plan = SessionPlanner.PickNext(profile, worldId: 1, [], rng);
            reasons.Add(plan.Reason);
            Assert.Equal(1, LiteracyCurriculum.Get(plan.Skill).WorldId);
        }

        Assert.Contains("review", reasons);
        Assert.Contains("frontier", reasons);
    }

    private static void MarkMastered(ChildProfile profile, SkillId id)
    {
        var st = profile.Skills[id.Value];
        st.PKnown = 0.98;
        st.Attempts = 4;
        st.FirstTryCorrect = 4;
        st.Mastered = true;
    }

    private static void MasterWorld(ChildProfile profile, int worldId)
    {
        foreach (var skill in WorldCatalog.Get(worldId).Skills)
            MarkMastered(profile, skill);
    }
}
