using ScratchGround;

namespace ScratchGround.Tests;

public class BoundsTransitionTests
{
    [Fact]
    public void ConfigurableDurationAndEasingReachExactEndpoint()
    {
        var transition = new BoundsTransition(new(1, 2, 10, 20), 2, progress => progress * progress);
        DrawRect target = new(9, 10, 18, 28);
        transition.Retarget(target, 5);

        Assert.Equal(new DrawRect(1, 2, 10, 20), transition.Value);
        Assert.True(transition.Advance(6));
        Assert.Equal(new DrawRect(3, 4, 12, 22), transition.Value);
        Assert.False(transition.Advance(7));
        Assert.Equal(target, transition.Value);
        Assert.Equal(target, transition.Target);
        Assert.False(transition.IsRunning);
    }

    [Fact]
    public void RetargetingPreservesCurrentBoundsAndContinuesFromTheSample()
    {
        var transition = new BoundsTransition(new(0, 0, 10, 10), 1, progress => progress);
        transition.Retarget(new(10, 20, 20, 30), 0);
        Assert.True(transition.Advance(.25));
        DrawRect sampled = new(2.5f, 5, 12.5f, 15);
        Assert.Equal(sampled, transition.Value);

        transition.Retarget(new(20, 40, 30, 50), .25);

        Assert.Equal(sampled, transition.Value);
        Assert.True(transition.Advance(.5));
        Assert.Equal(new DrawRect(6.875f, 13.75f, 16.875f, 23.75f), transition.Value);
    }

    [Fact]
    public void UnchangedAxisKeepsItsOriginalDeadlineWhenOtherAxisRetargets()
    {
        var transition = new BoundsTransition(new(0, 0, 1, 1), 1, progress => progress);
        transition.Retarget(new(10, 10, 1, 1), 0);
        Assert.True(transition.Advance(.25));

        transition.Retarget(new(10, 20, 1, 1), .25);
        Assert.True(transition.Advance(1));

        Assert.Equal(10, transition.Value.X);
        Assert.Equal(15.625f, transition.Value.Y);
        Assert.True(transition.IsRunning);
    }

    [Fact]
    public void IndependentInstancesUseTheirOwnTiming()
    {
        var first = new BoundsTransition(new(0, 0, 1, 1), 1, progress => progress);
        var second = new BoundsTransition(new(5, 10, 2, 2), 2, progress => progress);
        first.Retarget(new(10, 20, 3, 3), 0);
        second.Retarget(new(15, 30, 4, 4), 0);

        Assert.True(first.Advance(.5));
        Assert.True(second.Advance(.5));
        Assert.Equal(new DrawRect(5, 10, 2, 2), first.Value);
        Assert.Equal(new DrawRect(7.5f, 15, 2.5f, 2.5f), second.Value);
        Assert.False(first.Advance(1));
        Assert.True(second.IsRunning);
    }

    [Fact]
    public void SnapIsImmediateAndIdempotent()
    {
        var transition = new BoundsTransition(new(0, 0, 10, 10), 1, Easing.OutCubic);
        Assert.False(transition.Snap(new(0, 0, 10, 10)));
        transition.Retarget(new(10, 20, 30, 40), 0);
        Assert.True(transition.Advance(.2));

        DrawRect snapped = new(-5, 6, 0, 12);
        Assert.True(transition.Snap(snapped));
        Assert.Equal(snapped, transition.Value);
        Assert.Equal(snapped, transition.Target);
        Assert.False(transition.IsRunning);
        Assert.False(transition.Snap(snapped));
    }

    [Fact]
    public void ZeroSizesAreValidAndEasingOvershootCannotProduceNegativeSizes()
    {
        var transition = new BoundsTransition(new(0, 0, 10, 0), 1,
            progress => progress < .75f ? 2 : 1.5f);
        transition.Retarget(new(0, 0, 0, 10), 0);

        Assert.True(transition.Advance(.5));
        Assert.Equal(new DrawRect(0, 0, 0, 20), transition.Value);
        Assert.True(transition.Advance(.75));
        Assert.Equal(new DrawRect(0, 0, 0, 15), transition.Value);
    }

    [Fact]
    public void InvalidRectanglesAreRejectedBeforeMutatingTransitionState()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BoundsTransition(new(float.NaN, 0, 1, 1), 1, Easing.OutCubic));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BoundsTransition(new(0, 0, -1, 1), 1, Easing.OutCubic));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BoundsTransition(new(0, 0, 1, float.PositiveInfinity), 1, Easing.OutCubic));

        var transition = new BoundsTransition(new(0, 0, 10, 10), 1, progress => progress);
        transition.Retarget(new(10, 20, 30, 40), 0);
        Assert.True(transition.Advance(.25));
        DrawRect sampled = transition.Value;
        DrawRect target = transition.Target;

        Assert.Throws<ArgumentOutOfRangeException>(() => transition.Retarget(new(50, 60, -1, 80), .5));
        Assert.Throws<ArgumentOutOfRangeException>(() => transition.Snap(new(50, 60, 70, float.NaN)));
        Assert.Equal(sampled, transition.Value);
        Assert.Equal(target, transition.Target);
        Assert.True(transition.IsRunning);
    }

    [Fact]
    public void InvalidConfigurationAndTimeAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BoundsTransition(new(0, 0, 1, 1), 0, Easing.OutCubic));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BoundsTransition(new(0, 0, 1, 1), double.NaN, Easing.OutCubic));
        Assert.Throws<ArgumentNullException>(() => new BoundsTransition(new(0, 0, 1, 1), 1, null!));

        var transition = new BoundsTransition(new(0, 0, 1, 1), 1, Easing.OutCubic);
        Assert.Throws<ArgumentOutOfRangeException>(() => transition.Retarget(new(1, 1, 1, 1), double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => transition.Retarget(new(1, 1, 1, 1), -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => transition.Advance(double.PositiveInfinity));
    }

    [Fact]
    public void BackwardsSamplesAndNonFiniteEasingAreRejected()
    {
        var transition = new BoundsTransition(new(0, 0, 1, 1), 1, progress => progress);
        transition.Retarget(new(10, 20, 30, 40), 2);
        Assert.True(transition.Advance(2.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => transition.Advance(2.4));
        Assert.Throws<ArgumentOutOfRangeException>(() => transition.Retarget(new(0, 0, 1, 1), 2.4));

        var invalidEasing = new BoundsTransition(new(0, 0, 1, 1), 1, _ => float.NaN);
        invalidEasing.Retarget(new(10, 20, 30, 40), 0);
        Assert.Throws<InvalidOperationException>(() => invalidEasing.Advance(.5));
    }
}
