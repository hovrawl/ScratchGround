namespace ScratchGround;

/// <summary>
/// A bar's size and margins, in logical units. <see cref="WindowMargin"/> is the transparent
/// space around the visible bar that the window keeps for its shadow.
/// </summary>
public readonly record struct BarPreset(
    double Height,
    double SidePadding,
    double TopMargin,
    double WindowMargin);

/// <summary>
/// Where a bar is. <see cref="Visual"/> is the visible bar; <see cref="Window"/> is the window
/// rectangle, which is the visible bar plus the shadow margin on every side. Both are in
/// physical pixels on the virtual desktop and may have negative coordinates.
/// </summary>
public readonly record struct BarLayout(PixelRect Visual, PixelRect Window)
{
    /// <summary>The visible bar's position inside the window, in window client pixels.</summary>
    public PixelRect VisualInWindow => new(
        Visual.X - Window.X,
        Visual.Y - Window.Y,
        Visual.Width,
        Visual.Height);
}

/// <summary>Pure geometry for bar presets. No native calls.</summary>
public static class BarPlacement
{
    /// <summary>
    /// A bar along the top edge of <paramref name="area"/> (normally a monitor's work area),
    /// inset from the left and right edges and from the top.
    /// </summary>
    public static BarLayout Top(PixelRect area, uint dpi, BarPreset preset)
    {
        int padding = Placement.ToPhysical(preset.SidePadding, dpi);
        int topMargin = Placement.ToPhysical(preset.TopMargin, dpi);
        int height = Placement.ToPhysical(preset.Height, dpi);
        int windowMargin = Placement.ToPhysical(preset.WindowMargin, dpi);

        var visual = new PixelRect(
            area.X + padding,
            area.Y + topMargin,
            Math.Max(0, area.Width - 2 * padding),
            height);

        return new BarLayout(visual, visual.Inflate(windowMargin));
    }

    /// <summary>
    /// A thin strip along the top edge of a monitor's full bounds (not its work area). Hovering it
    /// summons the bar.
    /// </summary>
    public static PixelRect TopEdgeZone(PixelRect monitorBounds, uint dpi, double thickness)
    {
        int height = Math.Max(1, Placement.ToPhysical(thickness, dpi));
        return new PixelRect(monitorBounds.X, monitorBounds.Y, monitorBounds.Width, height);
    }
}
