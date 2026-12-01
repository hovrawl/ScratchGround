using ScratchGround;

namespace ScratchGround.Tests;

public class BarVisibilityTests
{
    private static readonly BarCommand ArmTimer = new(BarCommandKind.ArmDismissTimer);
    private static readonly BarCommand CancelTimer = new(BarCommandKind.CancelDismissTimer);
    private static readonly BarCommand BeginDismiss = new(BarCommandKind.BeginDismiss);

    private static BarCommand Summon(int monitor) => new(BarCommandKind.Summon, monitor);

    /// <summary>A model brought to Visible on the given monitor with the cursor away.</summary>
    private static BarVisibilityModel VisibleOn(int monitor)
    {
        var model = new BarVisibilityModel();
        model.HotZoneEntered(monitor);
        model.TransitionFinished();
        model.HotZoneLeft(monitor);
        Assert.Equal(BarState.Visible, model.State);
        return model;
    }

    [Fact]
    public void StartsHidden()
    {
        Assert.Equal(BarState.Hidden, new BarVisibilityModel().State);
    }

    [Fact]
    public void EnteringAHotZoneSummonsTheBarOnThatMonitor()
    {
        var model = new BarVisibilityModel();

        Assert.Equal([Summon(1)], model.HotZoneEntered(1));
        Assert.Equal(BarState.Summoning, model.State);
        Assert.Equal(1, model.BarMonitor);
    }

    [Fact]
    public void FinishingTheSummonWithTheCursorStillInTheHotZoneDoesNotArmTheTimer()
    {
        var model = new BarVisibilityModel();
        model.HotZoneEntered(0);

        Assert.Empty(model.TransitionFinished());
        Assert.Equal(BarState.Visible, model.State);
    }

    [Fact]
    public void FinishingTheSummonWithTheCursorAlreadyAwayArmsTheTimer()
    {
        var model = new BarVisibilityModel();
        model.HotZoneEntered(0);
        model.HotZoneLeft(0);

        Assert.Equal([ArmTimer], model.TransitionFinished());
    }

    [Fact]
    public void LeavingTheHotZoneOfAVisibleBarArmsTheTimer()
    {
        var model = new BarVisibilityModel();
        model.HotZoneEntered(0);
        model.TransitionFinished();

        Assert.Equal([ArmTimer], model.HotZoneLeft(0));
    }

    [Fact]
    public void MovingFromTheHotZoneOntoTheBarCancelsTheTimer()
    {
        var model = new BarVisibilityModel();
        model.HotZoneEntered(0);
        model.TransitionFinished();
        model.HotZoneLeft(0); // arms the timer

        Assert.Equal([CancelTimer], model.BarEntered());
        Assert.Empty(model.DismissTimerElapsed()); // a stale timer does nothing while over the bar
        Assert.Equal(BarState.Visible, model.State);
    }

    [Fact]
    public void LeavingTheBarArmsTheTimerAndTheTimerDismisses()
    {
        BarVisibilityModel model = VisibleOn(0);
        model.BarEntered();

        Assert.Equal([ArmTimer], model.BarLeft());
        Assert.Equal([BeginDismiss], model.DismissTimerElapsed());
        Assert.Equal(BarState.Dismissing, model.State);
    }

    [Fact]
    public void TheTimerDoesNothingWhileTheCursorIsOverTheHotZone()
    {
        BarVisibilityModel model = VisibleOn(0);
        model.HotZoneEntered(0);

        Assert.Empty(model.DismissTimerElapsed());
        Assert.Equal(BarState.Visible, model.State);
    }

    [Fact]
    public void ReenteringTheSameHotZoneCancelsAPendingDismissal()
    {
        BarVisibilityModel model = VisibleOn(0);

        Assert.Equal([CancelTimer], model.HotZoneEntered(0));
        Assert.Equal(BarState.Visible, model.State);
    }

    [Fact]
    public void FinishingADismissalHidesTheBar()
    {
        BarVisibilityModel model = VisibleOn(0);
        model.DismissTimerElapsed();

        Assert.Empty(model.TransitionFinished());
        Assert.Equal(BarState.Hidden, model.State);
        Assert.Equal(-1, model.BarMonitor);
    }

    [Fact]
    public void HoveringAnotherMonitorMovesTheBarThere()
    {
        BarVisibilityModel model = VisibleOn(0);

        Assert.Equal([CancelTimer, BeginDismiss], model.HotZoneEntered(1));
        Assert.Equal(BarState.Dismissing, model.State);

        // The cursor is still in monitor 1's hot zone when the dismissal ends.
        Assert.Equal([Summon(1)], model.TransitionFinished());
        Assert.Equal(BarState.Summoning, model.State);
        Assert.Equal(1, model.BarMonitor);
    }

    [Fact]
    public void ReenteringTheSameMonitorDuringADismissalRecoversTheBar()
    {
        BarVisibilityModel model = VisibleOn(0);
        model.DismissTimerElapsed();

        Assert.Equal([new BarCommand(BarCommandKind.Recover)], model.HotZoneEntered(0));
        Assert.Equal(BarState.Summoning, model.State);
        Assert.Equal(0, model.BarMonitor);

        // Finishing the recovery leaves the bar visible, with the cursor still in the hot zone.
        Assert.Empty(model.TransitionFinished());
        Assert.Equal(BarState.Visible, model.State);
    }

    [Fact]
    public void ALeaveAfterARecoveryArmsTheTimerWhenItFinishes()
    {
        BarVisibilityModel model = VisibleOn(0);
        model.DismissTimerElapsed();
        model.HotZoneEntered(0);
        model.HotZoneLeft(0);

        Assert.Equal([ArmTimer], model.TransitionFinished());
        Assert.Equal(BarState.Visible, model.State);
    }

    [Fact]
    public void HoveringAnotherMonitorDuringADismissalDiscardsTheBarAndSummonsThere()
    {
        BarVisibilityModel model = VisibleOn(0);
        model.DismissTimerElapsed();

        Assert.Equal(
            [new BarCommand(BarCommandKind.DiscardBar), Summon(1)],
            model.HotZoneEntered(1));
        Assert.Equal(BarState.Summoning, model.State);
        Assert.Equal(1, model.BarMonitor);
    }

    [Fact]
    public void HoveringAnotherMonitorDuringASummonMovesTheBarWhenItFinishes()
    {
        var model = new BarVisibilityModel();
        model.HotZoneEntered(0);

        Assert.Empty(model.HotZoneEntered(1)); // the summon is not interrupted
        Assert.Equal(0, model.BarMonitor);

        Assert.Equal([BeginDismiss], model.TransitionFinished());
        Assert.Equal(BarState.Dismissing, model.State);

        // The dismissal finishes with the cursor still on monitor 1, so the bar is summoned there.
        Assert.Equal([Summon(1)], model.TransitionFinished());
        Assert.Equal(1, model.BarMonitor);
    }

    [Fact]
    public void LeavingTheOtherMonitorDuringASummonKeepsTheBarWhereItIs()
    {
        var model = new BarVisibilityModel();
        model.HotZoneEntered(0);
        model.HotZoneEntered(1);
        model.HotZoneLeft(1);
        model.HotZoneLeft(0);

        Assert.Equal([ArmTimer], model.TransitionFinished());
        Assert.Equal(BarState.Visible, model.State);
        Assert.Equal(0, model.BarMonitor);
    }

    [Fact]
    public void TheBarForgetsTheCursorWhenItIsRemoved()
    {
        BarVisibilityModel model = VisibleOn(0);
        model.BarEntered();
        model.HotZoneEntered(0); // hot too, so nothing dismisses it yet
        model.HotZoneLeft(0);
        model.BarLeft();
        model.DismissTimerElapsed();
        model.TransitionFinished(); // hidden; no leave event ever arrives for the destroyed bar window

        // A new summon must arm the timer once the cursor is away, not believe it is still over the bar.
        model.HotZoneEntered(0);
        model.TransitionFinished();

        Assert.Equal([ArmTimer], model.HotZoneLeft(0));
    }

    [Fact]
    public void EventsWhileHiddenDoNothing()
    {
        var model = new BarVisibilityModel();

        Assert.Empty(model.HotZoneLeft(0));
        Assert.Empty(model.BarEntered());
        Assert.Empty(model.BarLeft());
        Assert.Empty(model.DismissTimerElapsed());
        Assert.Empty(model.TransitionFinished());
        Assert.Equal(BarState.Hidden, model.State);
    }
}
