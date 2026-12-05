using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Domain.Tests;

public sealed class DifficultyControllerTests
{
    [Fact]
    public void Adjust_DoesNotChangeBeforeMinWindow()
    {
        var state = new SkillState { Difficulty = 2, Recent = [true, true] };

        int result = DifficultyController.Adjust(state);

        Assert.Equal(2, result);
        Assert.Equal(2, state.Difficulty);
    }

    [Fact]
    public void Adjust_StepsUpAbove85Percent()
    {
        var state = new SkillState { Difficulty = 2, Recent = [true, true, true] };

        int result = DifficultyController.Adjust(state);

        Assert.Equal(3, result);
        Assert.Equal(3, state.Difficulty);
    }

    [Fact]
    public void Adjust_StepsDownBelow65Percent()
    {
        var state = new SkillState { Difficulty = 3, Recent = [false, true, false] };

        int result = DifficultyController.Adjust(state);

        Assert.Equal(2, result);
        Assert.Equal(2, state.Difficulty);
    }

    [Fact]
    public void Adjust_StaysStableInsideZpd70To85Percent()
    {
        // 3 out of 4 = 75% (inside 70–85% ZPD)
        var state = new SkillState { Difficulty = 3, Recent = [true, false, true, true] };

        int result = DifficultyController.Adjust(state);

        Assert.Equal(3, result);
        Assert.Equal(4, state.Recent.Count);
    }

    [Fact]
    public void Adjust_ClampsBetween1And5()
    {
        var high = new SkillState { Difficulty = 5, Recent = [true, true, true, true] };
        Assert.Equal(5, DifficultyController.Adjust(high));

        var low = new SkillState { Difficulty = 1, Recent = [false, false, false] };
        Assert.Equal(1, DifficultyController.Adjust(low));
    }

    [Fact]
    public void Adjust_ResetsBurstOnChangeToAvoidDoubleBumping()
    {
        var state = new SkillState { Difficulty = 1, Recent = [true, true, true] };

        Assert.Equal(2, DifficultyController.Adjust(state));
        state.Recent.Add(true);
        Assert.Equal(2, DifficultyController.Adjust(state));
    }
}
