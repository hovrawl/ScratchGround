namespace ScratchGround;

/// <summary>
/// A dock's size and margins. Width and height are fractions of the target area (normally a monitor's
/// work area); margins are in logical units. <see cref="WindowMargin"/> is the transparent space around
/// the visible dock that the window keeps for its shadow.
/// </summary>
public readonly record struct DockPreset(
    double WidthFraction,
    double HeightFraction,
    double BottomMargin,
    double WindowMargin)
{
    /// <summary>The "Large" preset: two thirds of the area's width.</summary>
    public const double LargeWidthFraction = 2.0 / 3.0;

    /// <summary>The "Large" preset: two fifths of the area's height.</summary>
    public const double LargeHeightFraction = 2.0 / 5.0;
}

/// <summary>Pure geometry for dock presets. No native calls.</summary>
public static class DockPlacement
{
    /// <summary>
    /// A dock centered horizontally along the bottom of <paramref name="area"/>, lifted off the bottom
    /// edge by the preset's margin. The result reuses <see cref="BarLayout"/>: the visible rectangle and
    /// the window rectangle (the visible one plus the shadow margin).
    /// </summary>
    public static BarLayout Bottom(PixelRect area, uint dpi, DockPreset preset)
    {
        int width = (int)Math.Round(area.Width * preset.WidthFraction, MidpointRounding.AwayFromZero);
        int height = (int)Math.Round(area.Height * preset.HeightFraction, MidpointRounding.AwayFromZero);
        int bottomMargin = Placement.ToPhysical(preset.BottomMargin, dpi);
        int windowMargin = Placement.ToPhysical(preset.WindowMargin, dpi);

        var visual = new PixelRect(
            area.X + (area.Width - width) / 2,
            area.Bottom - bottomMargin - height,
            width,
            height);

        return new BarLayout(visual, visual.Inflate(windowMargin));
    }
}

/// <summary>
/// When the dock is shown, as a pure state machine driven by a toggle (the global hotkey). It uses the
/// same states as the bar. A toggle during a dismissal recovers the dock; a toggle during a summon is
/// remembered (toggling twice cancels it) and applied when the summon finishes.
/// </summary>
public enum DockCommand
{
    /// <summary>Create the dock on the monitor the caller chooses and animate it in.</summary>
    Summon,

    /// <summary>Animate the dock out and then remove it.</summary>
    BeginDismiss,

    /// <summary>The dismissal was interrupted: glide the dock back to rest from where it is.</summary>
    Recover
}

public sealed class DockVisibilityModel
{
    private static readonly DockCommand[] None = [];

    private bool dismissWhenSummoned;

    public BarState State { get; private set; } = BarState.Hidden;

    public IReadOnlyList<DockCommand> Toggle()
    {
        switch (State)
        {
            case BarState.Hidden:
                State = BarState.Summoning;
                dismissWhenSummoned = false;
                return [DockCommand.Summon];

            case BarState.Visible:
                State = BarState.Dismissing;
                return [DockCommand.BeginDismiss];

            case BarState.Dismissing:
                State = BarState.Summoning;
                dismissWhenSummoned = false;
                return [DockCommand.Recover];

            default:
                dismissWhenSummoned = !dismissWhenSummoned;
                return None;
        }
    }

    /// <summary>
    /// Something other than the toggle asks for the dock to go away (Escape, or losing activation). Unlike
    /// <see cref="Toggle"/> it is idempotent: it never summons or recovers, and repeating it changes nothing.
    /// During a summon it is applied when the summon finishes.
    /// </summary>
    public IReadOnlyList<DockCommand> DismissRequested()
    {
        switch (State)
        {
            case BarState.Visible:
                State = BarState.Dismissing;
                return [DockCommand.BeginDismiss];

            case BarState.Summoning:
                dismissWhenSummoned = true;
                return None;

            default:
                return None;
        }
    }

    /// <summary>The summon, recovery, or dismissal animation ended (after a dismissal the dock was removed).</summary>
    public IReadOnlyList<DockCommand> TransitionFinished()
    {
        switch (State)
        {
            case BarState.Summoning:
                State = BarState.Visible;

                if (dismissWhenSummoned)
                {
                    dismissWhenSummoned = false;
                    State = BarState.Dismissing;
                    return [DockCommand.BeginDismiss];
                }

                return None;

            case BarState.Dismissing:
                State = BarState.Hidden;
                return None;

            default:
                return None;
        }
    }
}
