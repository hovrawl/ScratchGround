using ScratchGround;

namespace ScratchGround.Tests;

public class ScalarTransitionTests
{
    [Fact]
    public void ConfigurableDurationAndEasingReachExactEndpoint()
    {
        var transition = new ScalarTransition(10, 2, Easing.InCubic);
        transition.Retarget(20, 5);

        Assert.Equal(10, transition.Value);
        Assert.True(transition.Advance(6));
        Assert.Equal(11.25f, transition.Value);
        Assert.False(transition.Advance(7));
        Assert.Equal(20, transition.Value);
        Assert.Equal(20, transition.Target);
        Assert.False(transition.IsRunning);
    }

    [Fact]
    public void IndependentTransitionsCanOverlapWithoutQueuingEachOther()
    {
        var first = new ScalarTransition(0, 1, t => t);
        var second = new ScalarTransition(5, 2, t => t);
        first.Retarget(10, 0);
        second.Retarget(15, 0);

        Assert.True(first.Advance(.2));
        Assert.True(second.Advance(.2));
        Assert.Equal(2, first.Value);
        Assert.Equal(6, second.Value);
        Assert.True(first.Advance(.9));
        Assert.False(first.Advance(1));
        Assert.False(second.Advance(2));
        Assert.Equal(10, first.Value);
        Assert.Equal(15, second.Value);
    }

    [Fact]
    public void RapidRetargetsStartFromTheCurrentSample()
    {
        var transition = new ScalarTransition(0, 1, t => t);
        transition.Retarget(10, 0);
        Assert.True(transition.Advance(.2));
        Assert.Equal(2, transition.Value);

        transition.Retarget(0, .2);
        Assert.Equal(2, transition.Value);
        Assert.True(transition.Advance(.3));
        Assert.Equal(1.8f, transition.Value);
        transition.Retarget(10, .3);
        Assert.Equal(1.8f, transition.Value);
        Assert.True(transition.Advance(.4));
        Assert.Equal(2.62f, transition.Value);
    }

    [Fact]
    public void DelayedAndRepeatedSamplesAreStableAndSameTargetDoesNotRestart()
    {
        var transition = new ScalarTransition(0, 1, Easing.OutCubic);
        transition.Retarget(10, 2);

        Assert.True(transition.Advance(2.5));
        float firstSample = transition.Value;
        Assert.True(transition.Advance(2.5));
        Assert.Equal(firstSample, transition.Value);

        transition.Retarget(10, 2.8);
        Assert.True(transition.IsRunning);
        Assert.False(transition.Advance(3));
        Assert.Equal(10, transition.Value);
        Assert.False(transition.Advance(10));
    }

    [Fact]
    public void SnapIsImmediateAndIdempotent()
    {
        var transition = new ScalarTransition(0, 1, Easing.OutCubic);
        Assert.False(transition.Snap(0));
        transition.Retarget(10, 0);
        Assert.True(transition.Advance(.2));

        Assert.True(transition.Snap(4));
        Assert.Equal(4, transition.Value);
        Assert.Equal(4, transition.Target);
        Assert.False(transition.IsRunning);
        Assert.False(transition.Snap(4));
    }

    [Fact]
    public void InvalidConfigurationAndInputsAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ScalarTransition(0, 0, Easing.OutCubic));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ScalarTransition(0, -1, Easing.OutCubic));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ScalarTransition(0, double.NaN, Easing.OutCubic));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ScalarTransition(0, double.PositiveInfinity, Easing.OutCubic));
        Assert.Throws<ArgumentNullException>(() => new ScalarTransition(0, 1, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ScalarTransition(float.NaN, 1, Easing.OutCubic));

        var transition = new ScalarTransition(0, 1, Easing.OutCubic);
        Assert.Throws<ArgumentOutOfRangeException>(() => transition.Retarget(float.PositiveInfinity, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => transition.Retarget(10, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => transition.Retarget(10, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => transition.Advance(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => transition.Snap(float.NegativeInfinity));
    }

    [Fact]
    public void BackwardsTimeWhileRunningIsRejected()
    {
        var transition = new ScalarTransition(0, 1, Easing.OutCubic);
        transition.Retarget(10, 2);
        Assert.True(transition.Advance(2.5));

        Assert.Throws<ArgumentOutOfRangeException>(() => transition.Advance(2.4));
        Assert.Throws<ArgumentOutOfRangeException>(() => transition.Retarget(0, 2.4));
    }
}
