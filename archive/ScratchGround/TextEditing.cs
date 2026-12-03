namespace ScratchGround;

public enum DockFocusState
{
    /// <summary>The dock has the keyboard: dock-level keys apply.</summary>
    Dock,

    /// <summary>A text field has the keyboard and takes keys before the dock does.</summary>
    Field
}

public enum DockFocusCommand
{
    /// <summary>Show the caret solid and (re)start its blink timer.</summary>
    StartCaretBlink,

    /// <summary>Stop the blink timer and hide the caret.</summary>
    StopCaretBlink,

    /// <summary>Dismiss the dock.</summary>
    Dismiss
}

/// <summary>
/// Who gets the keyboard while the dock is summoned, as a pure state machine. The dock is activated, so it
/// has focus; focusing a text field supersedes that, and Escape must leave the field before dock-level keys
/// (and Escape dismissing the dock) apply again. Losing activation, for example by clicking another window,
/// dismisses the dock.
/// </summary>
public sealed class DockFocusModel
{
    private static readonly DockFocusCommand[] None = [];

    public DockFocusState State { get; private set; } = DockFocusState.Dock;

    /// <summary>A press inside the field: focus it (or, if it already has focus, restart the caret blink).</summary>
    public IReadOnlyList<DockFocusCommand> FieldPressed()
    {
        State = DockFocusState.Field;
        return [DockFocusCommand.StartCaretBlink];
    }

    /// <summary>A press elsewhere in the dock: a focused field loses focus.</summary>
    public IReadOnlyList<DockFocusCommand> OutsideFieldPressed()
    {
        if (State != DockFocusState.Field)
        {
            return None;
        }

        State = DockFocusState.Dock;
        return [DockFocusCommand.StopCaretBlink];
    }

    /// <summary>Escape: leaves a focused field first; at dock level it dismisses the dock.</summary>
    public IReadOnlyList<DockFocusCommand> EscapePressed()
    {
        if (State == DockFocusState.Field)
        {
            State = DockFocusState.Dock;
            return [DockFocusCommand.StopCaretBlink];
        }

        return [DockFocusCommand.Dismiss];
    }

    /// <summary>The dock lost activation (another window was activated): stop the caret and dismiss.</summary>
    public IReadOnlyList<DockFocusCommand> Deactivated()
    {
        if (State == DockFocusState.Field)
        {
            State = DockFocusState.Dock;
            return [DockFocusCommand.StopCaretBlink, DockFocusCommand.Dismiss];
        }

        return [DockFocusCommand.Dismiss];
    }

    public void Reset()
    {
        State = DockFocusState.Dock;
    }
}