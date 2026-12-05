using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Domain.Tests;

public sealed class PlacementEngineTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Placement_StartsAtTier1Vowels()
    {
        var engine = new PlacementEngine(new SeededDomainRandom(1));

        Assert.Equal(1, engine.CurrentTier);
        Assert.False(engine.IsComplete);
        Assert.NotNull(engine.Current);
        Assert.Equal("L", engine.Current.Skill.Category);
    }

    [Fact]
    public void Placement_AllWrongChild_PlacesAtPreSilabico()
    {
        var engine = new PlacementEngine(new SeededDomainRandom(2));

        while (!engine.IsComplete)
        {
            var ex = engine.Current!;
            engine.Submit(new ExerciseResult(ex, Errors: 3, RevealedAnswer: true, HintUsed: true, ["X"], TimeSpan.FromSeconds(5)));
        }

        Assert.InRange(engine.Answered, PlacementEngine.MinItems, PlacementEngine.MaxItems);
        var profile = new ChildProfile();
        var placed = engine.Finalize(profile, Now);

        Assert.Equal(ReadingLevel.PreSilabico, placed);
        Assert.Equal(ReadingLevel.PreSilabico, profile.Level);
        Assert.Equal(ReadingLevel.PreSilabico, profile.PlacementLevel);
        Assert.True(profile.PlacementCompleted);
        Assert.Equal([1], profile.UnlockedWorlds);
    }

    [Fact]
    public void Placement_AllRightChild_PlacesAtFluente()
    {
        var engine = new PlacementEngine(new SeededDomainRandom(3));

        while (!engine.IsComplete)
        {
            var ex = engine.Current!;
            engine.Submit(new ExerciseResult(ex, Errors: 0, RevealedAnswer: false, HintUsed: false, [], TimeSpan.FromSeconds(2)));
        }

        Assert.InRange(engine.Answered, PlacementEngine.MinItems, PlacementEngine.MaxItems);
        var profile = new ChildProfile();
        var placed = engine.Finalize(profile, Now);

        Assert.Equal(ReadingLevel.Fluente, placed);
        Assert.Equal([1, 2, 3, 4, 5], profile.UnlockedWorlds);
    }

    [Fact]
    public void Placement_MidLevelChild_StopsAtIntermediateLevel()
    {
        var engine = new PlacementEngine(new SeededDomainRandom(4));

        // Child knows up to Tier 2 (vowels + consonants/syllables), struggles on Tier 3+
        while (!engine.IsComplete)
        {
            var ex = engine.Current!;
            bool correct = engine.CurrentTier <= 2;
            engine.Submit(new ExerciseResult(
                ex,
                Errors: correct ? 0 : 2,
                RevealedAnswer: !correct,
                HintUsed: !correct,
                WrongResponses: correct ? [] : ["Z"],
                TimeSpan.FromSeconds(3)));
        }

        Assert.InRange(engine.Answered, PlacementEngine.MinItems, PlacementEngine.MaxItems);
        var profile = new ChildProfile();
        var placed = engine.Finalize(profile, Now);

        Assert.Equal(ReadingLevel.SilabicoAlfabetico, placed);
    }

    [Fact]
    public void Placement_EarlyCompletion_UsesEvidenceGatheredSoFar()
    {
        var engine = new PlacementEngine(new SeededDomainRandom(5));

        // Child passes Tier 1 (2 right) and 1 item of Tier 2, then stops early
        for (int i = 0; i < 3; i++)
        {
            var ex = engine.Current!;
            engine.Submit(new ExerciseResult(ex, 0, false, false, [], TimeSpan.FromSeconds(2)));
        }

        Assert.False(engine.IsComplete);
        var profile = new ChildProfile();
        var placed = engine.Finalize(profile, Now);

        Assert.True(engine.IsComplete);
        Assert.Null(engine.Current);
        Assert.InRange((int)placed, (int)ReadingLevel.Silabico, (int)ReadingLevel.SilabicoAlfabetico);
        Assert.True(profile.PlacementCompleted);
    }

    [Fact]
    public void Placement_Finalize_SeedsPriorsAndUnlocksWorldsAppropriately()
    {
        var engine = new PlacementEngine(new SeededDomainRandom(6));

        // Child succeeds on Tiers 1..3, fails Tier 4+
        while (!engine.IsComplete)
        {
            var ex = engine.Current!;
            bool correct = engine.CurrentTier <= 3;
            engine.Submit(new ExerciseResult(ex, correct ? 0 : 2, !correct, !correct, [], TimeSpan.FromSeconds(2)));
        }

        var profile = new ChildProfile();
        var placed = engine.Finalize(profile, Now);

        Assert.Equal(ReadingLevel.Alfabetico, placed);
        Assert.Contains(1, profile.UnlockedWorlds);
        Assert.Contains(2, profile.UnlockedWorlds);
        Assert.Contains(3, profile.UnlockedWorlds);
        Assert.DoesNotContain(4, profile.UnlockedWorlds);

        // Below placed level -> mastered & PKnown >= 0.95
        Assert.True(profile.Skills["L.A"].Mastered);
        Assert.True(profile.Skills["L.A"].PKnown >= KnowledgeTracer.MasteryThreshold);
        // At placed level -> seeded to 0.55
        Assert.Equal(0.55, profile.Skills["W.CVCV"].PKnown);
        Assert.False(profile.Skills["W.CVCV"].Mastered);
        // Above placed level -> initial prior 0.15
        Assert.Equal(KnowledgeTracer.InitialPKnown, profile.Skills["G.CH"].PKnown);
    }

    [Fact]
    public void Placement_AlwaysStopsWithin8To14ItemsAcrossPatterns()
    {
        for (int maxKnownTier = 0; maxKnownTier <= 5; maxKnownTier++)
        {
            var engine = new PlacementEngine(new SeededDomainRandom(100 + maxKnownTier));
            while (!engine.IsComplete)
            {
                var ex = engine.Current!;
                bool correct = engine.CurrentTier <= maxKnownTier;
                engine.Submit(new ExerciseResult(ex, correct ? 0 : 2, !correct, !correct, [], TimeSpan.FromSeconds(2)));
            }

            Assert.InRange(engine.Answered, PlacementEngine.MinItems, PlacementEngine.MaxItems);
            Assert.Null(engine.Current);
        }
    }
}
