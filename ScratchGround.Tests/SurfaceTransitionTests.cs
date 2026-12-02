using ScratchGround;

namespace ScratchGround.Tests;

public class SurfaceTransitionTests
{
    [Fact]
    public void StartsVisibleAndCanInteractOnlyAtVisibleRest()
    {
        var transition = new SurfaceTransition();

        Assert.False(transition.IsRunning);
        Assert.True(transition.TargetVisible);
        Assert.True(transition.IsVisible);
        Assert.True(transition.CanInteract);
        Assert.Equal(Presentation.Rest, transition.CurrentPresentation);

        transition.SetVisible(false, 0);

        Assert.True(transition.IsRunning);
        Assert.False(transition.TargetVisible);
        Assert.False(transition.IsVisible);
        Assert.False(transition.CanInteract);
        Assert.Equal(Presentation.Rest, transition.CurrentPresentation);

        Assert.True(transition.Advance(SurfaceTransition.DurationSeconds / 2));
        Assert.False(transition.CanInteract);
        Assert.InRange(transition.CurrentPresentation.Opacity, 0, 1);

        Assert.False(transition.Advance(SurfaceTransition.DurationSeconds));
        Assert.Equal(new Presentation(0, 24, .94f, .94f, 0), transition.CurrentPresentation);
        Assert.False(transition.IsVisible);
        Assert.False(transition.CanInteract);
    }

    [Fact]
    public void SummonRestoresInteractionOnlyAfterTheVisibleEndpoint()
    {
        var transition = new SurfaceTransition(initiallyVisible: false);

        Assert.Equal(new Presentation(0, 24, .94f, .94f, 0), transition.CurrentPresentation);
        Assert.False(transition.CanInteract);

        transition.SetVisible(true, 1);

        Assert.True(transition.IsRunning);
        Assert.False(transition.CanInteract);
        Assert.True(transition.Advance(1 + SurfaceTransition.DurationSeconds / 2));
        Assert.False(transition.CanInteract);
        Assert.False(transition.Advance(1 + SurfaceTransition.DurationSeconds));
        Assert.Equal(Presentation.Rest, transition.CurrentPresentation);
        Assert.True(transition.IsVisible);
        Assert.True(transition.CanInteract);
    }

    [Fact]
    public void ReversalStartsAtTheCurrentPresentationWithoutAJump()
    {
        var transition = new SurfaceTransition();
        transition.SetVisible(false, 0);
        transition.Advance(.1);
        Presentation beforeReversal = transition.CurrentPresentation;

        transition.SetVisible(true, .1);

        Assert.Equal(beforeReversal, transition.CurrentPresentation);
        Assert.True(transition.IsRunning);
        Assert.False(transition.CanInteract);
        Assert.True(transition.Advance(.2));
        Assert.True(transition.CurrentPresentation.Opacity > beforeReversal.Opacity);
        Assert.False(transition.CanInteract);
        Assert.False(transition.Advance(.1 + SurfaceTransition.DurationSeconds));
        Assert.Equal(Presentation.Rest, transition.CurrentPresentation);
        Assert.True(transition.CanInteract);
    }

    [Fact]
    public void RapidTogglesRetargetFromTheCurrentSampleAndSameRequestDoesNotRestart()
    {
        var transition = new SurfaceTransition();
        transition.Toggle(0);
        transition.Advance(.1);
        Presentation beforeToggle = transition.CurrentPresentation;

        transition.Toggle(.1);

        Assert.Equal(beforeToggle, transition.CurrentPresentation);
        Assert.True(transition.TargetVisible);
        Assert.True(transition.IsRunning);
        transition.SetVisible(true, .15);
        Assert.True(transition.IsRunning);
        Assert.True(transition.Advance(.15));
        Assert.False(transition.Advance(.1 + SurfaceTransition.DurationSeconds));
        Assert.True(transition.IsVisible);

        transition.SetVisible(true, 1);

        Assert.False(transition.IsRunning);
        Assert.True(transition.CanInteract);
    }

    [Fact]
    public void AddMotionIsIndependentOfTheSurfaceTransition()
    {
        var surface = new SurfaceTransition();
        var add = new ElementTranslation();
        surface.SetVisible(false, 0);
        add.Retarget(48, 0);

        Assert.True(surface.Advance(.1));
        Assert.Equal(0, add.Value);
        Assert.True(add.Advance(.1));
        float addValue = add.Value;

        Assert.True(surface.Advance(.2));
        Assert.Equal(addValue, add.Value);
        Assert.True(add.IsRunning);
        Assert.False(surface.CanInteract);
    }

    [Fact]
    public void DelayedSamplesReachExactEndpointAndBackwardsActiveTimeIsRejected()
    {
        var transition = new SurfaceTransition();
        transition.SetVisible(false, 2);
        Assert.True(transition.Advance(2.1));

        Assert.Throws<ArgumentOutOfRangeException>(() => { transition.Advance(2.05); });
        Assert.Throws<ArgumentOutOfRangeException>(() => { transition.SetVisible(true, 2.05); });

        Assert.False(transition.Advance(2 + SurfaceTransition.DurationSeconds + 1));
        Assert.Equal(new Presentation(0, 24, .94f, .94f, 0), transition.CurrentPresentation);
        Assert.False(transition.CanInteract);
    }

    [Fact]
    public void InvalidElapsedTimeIsRejected()
    {
        var transition = new SurfaceTransition();

        Assert.Throws<ArgumentOutOfRangeException>(() => { transition.Toggle(-1); });
        Assert.Throws<ArgumentOutOfRangeException>(() => { transition.SetVisible(false, double.NaN); });
        Assert.Throws<ArgumentOutOfRangeException>(() => { transition.Advance(double.PositiveInfinity); });
    }
}