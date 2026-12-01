namespace ScratchGround;

public enum BarState
{
    Hidden,
    Summoning,
    Visible,
    Dismissing
}

public enum BarCommandKind
{
    /// <summary>Create the bar on <see cref="BarCommand.Monitor"/> and animate it in.</summary>
    Summon,

    /// <summary>Animate the bar out and then remove it.</summary>
    BeginDismiss,

    /// <summary>The dismissal was interrupted on the same monitor: glide the bar back to rest from where it is.</summary>
    Recover,

    /// <summary>Remove the bar immediately, without an animation.</summary>
    DiscardBar,

    /// <summary>Start (or restart) the one-shot dismiss delay timer.</summary>
    ArmDismissTimer,

    /// <summary>Stop the dismiss delay timer.</summary>
    CancelDismissTimer
}

public readonly record struct BarCommand(BarCommandKind Kind, int Monitor = -1);

/// <summary>
/// When the bar is summoned and dismissed, as a pure state machine. Native code reports events
/// (the cursor entering or leaving a monitor's top-edge hot zone or the bar, the delay timer
/// elapsing, an animation finishing) and carries out the commands returned. There is one bar. It
/// appears on the monitor whose hot zone is hovered, and is dismissed after a delay once the cursor
/// is over neither the hot zone nor the bar. No polling is involved: every event is a window message.
/// A dismissal can be interrupted: hovering the same monitor again recovers the bar, and hovering
/// another monitor discards it and summons it there. A summon is not interrupted.
/// </summary>
public sealed class BarVisibilityModel
{
    private static readonly BarCommand[] None = [];

    private int hotMonitor = -1;
    private bool overBar;

    public BarState State { get; private set; } = BarState.Hidden;

    /// <summary>The monitor the bar is on. Meaningful unless <see cref="State"/> is Hidden.</summary>
    public int BarMonitor { get; private set; } = -1;

    public IReadOnlyList<BarCommand> HotZoneEntered(int monitor)
    {
        hotMonitor = monitor;

        switch (State)
        {
            case BarState.Hidden:
                State = BarState.Summoning;
                BarMonitor = monitor;
                return [new BarCommand(BarCommandKind.Summon, monitor)];

            case BarState.Visible when monitor != BarMonitor:
                // The cursor went to another monitor's edge: remove the bar; when that finishes it is
                // summoned there, because the cursor is still in that hot zone.
                State = BarState.Dismissing;
                return [new BarCommand(BarCommandKind.CancelDismissTimer), new BarCommand(BarCommandKind.BeginDismiss)];

            case BarState.Visible:
                return [new BarCommand(BarCommandKind.CancelDismissTimer)];

            case BarState.Dismissing when monitor == BarMonitor:
                // Interrupt the dismissal: glide back to rest. Finishing counts as a finished summon.
                State = BarState.Summoning;
                return [new BarCommand(BarCommandKind.Recover)];

            case BarState.Dismissing:
                // Interrupt the dismissal on a different monitor: drop the old bar and summon there.
                State = BarState.Summoning;
                overBar = false;
                BarMonitor = monitor;
                return [new BarCommand(BarCommandKind.DiscardBar), new BarCommand(BarCommandKind.Summon, monitor)];

            default:
                // A summon is not interrupted; if the cursor is on another monitor when it finishes,
                // the bar is moved then. See TransitionFinished.
                return None;
        }
    }

    public IReadOnlyList<BarCommand> HotZoneLeft(int monitor)
    {
        if (hotMonitor == monitor)
        {
            hotMonitor = -1;
        }

        return Reevaluate();
    }

    public IReadOnlyList<BarCommand> BarEntered()
    {
        overBar = true;
        return State == BarState.Visible ? [new BarCommand(BarCommandKind.CancelDismissTimer)] : None;
    }

    public IReadOnlyList<BarCommand> BarLeft()
    {
        overBar = false;
        return Reevaluate();
    }

    public IReadOnlyList<BarCommand> DismissTimerElapsed()
    {
        if (State == BarState.Visible && !overBar && hotMonitor == -1)
        {
            State = BarState.Dismissing;
            return [new BarCommand(BarCommandKind.BeginDismiss)];
        }

        return None;
    }

    /// <summary>The summon or dismiss animation ended (and, after a dismiss, the bar was removed).</summary>
    public IReadOnlyList<BarCommand> TransitionFinished()
    {
        switch (State)
        {
            case BarState.Summoning:
                State = BarState.Visible;

                if (hotMonitor != -1 && hotMonitor != BarMonitor)
                {
                    // The cursor moved to another monitor's edge during the summon: move the bar there.
                    State = BarState.Dismissing;
                    return [new BarCommand(BarCommandKind.BeginDismiss)];
                }

                return Reevaluate();

            case BarState.Dismissing:
                // The bar is gone, so the cursor cannot be over it any more.
                overBar = false;
                BarMonitor = -1;

                if (hotMonitor != -1)
                {
                    State = BarState.Summoning;
                    BarMonitor = hotMonitor;
                    return [new BarCommand(BarCommandKind.Summon, hotMonitor)];
                }

                State = BarState.Hidden;
                return None;

            default:
                return None;
        }
    }

    /// <summary>The bar is idle with the cursor away from it: start the delay before dismissing.</summary>
    private IReadOnlyList<BarCommand> Reevaluate()
    {
        return State == BarState.Visible && !overBar && hotMonitor == -1
            ? [new BarCommand(BarCommandKind.ArmDismissTimer)]
            : None;
    }
}
