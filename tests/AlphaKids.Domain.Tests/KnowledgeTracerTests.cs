using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Domain.Tests;

public sealed class KnowledgeTracerTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Update_IncreasesPKnownOnFirstTryCorrect()
    {
        var state = new SkillState { SkillId = "L.A", PKnown = KnowledgeTracer.InitialPKnown };

        KnowledgeTracer.Update(state, firstTryCorrect: true, optionCount: 4, Now);

        Assert.True(state.PKnown > KnowledgeTracer.InitialPKnown);
        Assert.Equal(1, state.Attempts);
        Assert.Equal(1, state.FirstTryCorrect);
    }

    [Fact]
    public void Update_DecreasesPKnownOnError()
    {
        var state = new SkillState { SkillId = "L.A", PKnown = 0.50 };

        KnowledgeTracer.Update(state, firstTryCorrect: false, optionCount: 4, Now);

        Assert.True(state.PKnown < 0.50);
        Assert.Equal(1, state.Attempts);
        Assert.Equal(0, state.FirstTryCorrect);
    }

    [Fact]
    public void Update_ReachesMasteryAfterConsistentSuccess()
    {
        var state = new SkillState { SkillId = "L.M", PKnown = KnowledgeTracer.InitialPKnown };
        bool mastered = false;

        for (int i = 0; i < 6 && !mastered; i++)
            mastered = KnowledgeTracer.Update(state, firstTryCorrect: true, optionCount: 4, Now.AddMinutes(i));

        Assert.True(mastered);
        Assert.True(state.Mastered);
        Assert.NotNull(state.MasteredAt);
        Assert.True(state.PKnown >= KnowledgeTracer.MasteryThreshold);
        Assert.True(state.Attempts >= KnowledgeTracer.MinAttemptsForMastery);
    }

    [Fact]
    public void Update_DoesNotMasterBeforeMinAttempts()
    {
        var state = new SkillState { SkillId = "L.M", PKnown = 0.90 };

        bool m1 = KnowledgeTracer.Update(state, firstTryCorrect: true, optionCount: 4, Now);
        bool m2 = KnowledgeTracer.Update(state, firstTryCorrect: true, optionCount: 4, Now);

        Assert.False(m1);
        Assert.False(m2);
        Assert.False(state.Mastered);

        bool m3 = KnowledgeTracer.Update(state, firstTryCorrect: true, optionCount: 4, Now);
        Assert.True(m3);
        Assert.True(state.Mastered);
    }

    [Fact]
    public void Update_StaysWithinUnitIntervalAcrossExtremeSequences()
    {
        var state = new SkillState { SkillId = "S.B", PKnown = KnowledgeTracer.InitialPKnown };

        for (int i = 0; i < 30; i++)
        {
            KnowledgeTracer.Update(state, firstTryCorrect: true, optionCount: 5, Now);
            Assert.InRange(state.PKnown, 0.0, 1.0);
        }

        for (int i = 0; i < 30; i++)
        {
            KnowledgeTracer.Update(state, firstTryCorrect: false, optionCount: 2, Now);
            Assert.InRange(state.PKnown, 0.0, 1.0);
        }
    }

    [Fact]
    public void Update_OnceMastered_StaysMastered_AndFlagsMaintenanceReviewOnRepeatedErrors()
    {
        var state = new SkillState { SkillId = "W.CVCV", PKnown = 0.96, Attempts = 5, Mastered = true, MasteredAt = Now };

        KnowledgeTracer.Update(state, firstTryCorrect: false, optionCount: 4, Now.AddDays(1));
        KnowledgeTracer.Update(state, firstTryCorrect: false, optionCount: 4, Now.AddDays(1));

        Assert.True(state.Mastered);
        Assert.True(KnowledgeTracer.NeedsMaintenanceReview(state));
    }

    [Fact]
    public void Update_CapsRecentHistoryAtTen()
    {
        var state = new SkillState { SkillId = "L.S", PKnown = KnowledgeTracer.InitialPKnown };

        for (int i = 0; i < 15; i++)
            KnowledgeTracer.Update(state, firstTryCorrect: i % 2 == 0, optionCount: 3, Now);

        Assert.Equal(KnowledgeTracer.MaxRecent, state.Recent.Count);
    }
}
