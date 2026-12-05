using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Domain.Tests;

public sealed class LeitnerSchedulerTests
{
    [Fact]
    public void Record_NewCardStartsAtBox1WithInterval1()
    {
        var profile = new ChildProfile { SessionsCompleted = 3 };

        var card = LeitnerScheduler.Record(profile, "S.B", "BA", firstTryCorrect: true);

        Assert.Equal(1, card.Box);
        Assert.Equal(4, card.DueSession);
        Assert.Equal(1, card.TimesSeen);
    }

    [Fact]
    public void Record_PromotesBoxes1Through5WithIntervals1_2_4_8_16()
    {
        var profile = new ChildProfile { SessionsCompleted = 0 };
        int[] expectedIntervals = [1, 2, 4, 8, 16];

        for (int expectedBox = 1; expectedBox <= 5; expectedBox++)
        {
            var card = LeitnerScheduler.Record(profile, "L.M", "M", firstTryCorrect: true);
            Assert.Equal(expectedBox, card.Box);
            Assert.Equal(profile.SessionsCompleted + expectedIntervals[expectedBox - 1], card.DueSession);
            profile.SessionsCompleted = card.DueSession;
        }
    }

    [Fact]
    public void Record_ClampsAtBox5()
    {
        var profile = new ChildProfile { SessionsCompleted = 10 };

        ReviewCard card = null!;
        for (int i = 0; i < 8; i++)
            card = LeitnerScheduler.Record(profile, "W.CVCV", "BOLA", firstTryCorrect: true);

        Assert.Equal(5, card.Box);
        Assert.Equal(26, card.DueSession);
    }

    [Fact]
    public void Record_ResetsToBox1OnError()
    {
        var profile = new ChildProfile { SessionsCompleted = 2 };
        LeitnerScheduler.Record(profile, "L.A", "A", firstTryCorrect: true);
        LeitnerScheduler.Record(profile, "L.A", "A", firstTryCorrect: true);
        var promoted = LeitnerScheduler.Record(profile, "L.A", "A", firstTryCorrect: true);
        Assert.Equal(3, promoted.Box);

        profile.SessionsCompleted = 5;
        var reset = LeitnerScheduler.Record(profile, "L.A", "A", firstTryCorrect: false);

        Assert.Equal(1, reset.Box);
        Assert.Equal(6, reset.DueSession);
    }

    [Fact]
    public void GetDueCards_ReturnsOnlyDueCardsOrderedByBoxThenDueSession()
    {
        var profile = new ChildProfile { SessionsCompleted = 5 };
        profile.ReviewCards["L.A:A"] = new ReviewCard { Item = "A", SkillId = "L.A", Box = 3, DueSession = 4 };
        profile.ReviewCards["L.E:E"] = new ReviewCard { Item = "E", SkillId = "L.E", Box = 1, DueSession = 5 };
        profile.ReviewCards["L.I:I"] = new ReviewCard { Item = "I", SkillId = "L.I", Box = 1, DueSession = 2 };
        profile.ReviewCards["L.O:O"] = new ReviewCard { Item = "O", SkillId = "L.O", Box = 2, DueSession = 8 };

        var due = LeitnerScheduler.GetDueCards(profile);

        Assert.Equal(["I", "E", "A"], due.Select(c => c.Item).ToList());
    }

    [Fact]
    public void GetDueCards_FiltersByWorldId()
    {
        var profile = new ChildProfile { SessionsCompleted = 10 };
        profile.ReviewCards["L.A:A"] = new ReviewCard { Item = "A", SkillId = "L.A", Box = 1, DueSession = 2 };
        profile.ReviewCards["S.B:BA"] = new ReviewCard { Item = "BA", SkillId = "S.B", Box = 1, DueSession = 2 };
        profile.ReviewCards["W.CVCV:BOLA"] = new ReviewCard { Item = "BOLA", SkillId = "W.CVCV", Box = 1, DueSession = 2 };

        var world1Due = LeitnerScheduler.GetDueCards(profile, worldId: 1);
        var world2Due = LeitnerScheduler.GetDueCards(profile, worldId: 2);

        Assert.Equal("A", Assert.Single(world1Due).Item);
        Assert.Equal("BA", Assert.Single(world2Due).Item);
    }
}
