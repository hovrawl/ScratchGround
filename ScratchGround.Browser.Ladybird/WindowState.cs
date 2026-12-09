using ScratchGround;

namespace ScratchGround.Browser.Ladybird;

internal sealed class WindowState(ScreenPixelRect initialBounds, uint initialDpi)
{
    private ScreenPixelRect restoredBounds = initialBounds;
    private uint restoredDpi = initialDpi;
    private ScreenPixelRect currentBounds = initialBounds;
    private uint currentDpi = initialDpi;

    public ScreenPixelRect CurrentBounds => currentBounds;

    public uint CurrentDpi => currentDpi;

    public bool IsMaximized { get; private set; }

    public bool MoveByPixels(int deltaX, int deltaY, Action<ScreenPixelRect, uint> setBounds)
    {
        ArgumentNullException.ThrowIfNull(setBounds);
        if (IsMaximized || (deltaX == 0 && deltaY == 0))
        {
            return false;
        }

        var moved = currentBounds with
        {
            X = checked(currentBounds.X + deltaX),
            Y = checked(currentBounds.Y + deltaY)
        };
        setBounds(moved, currentDpi);
        currentBounds = moved;
        restoredBounds = moved;
        return true;
    }

    public void ToggleMaximize(WindowsMonitorInfo monitor, Action<ScreenPixelRect, uint> setBounds)
    {
        ArgumentNullException.ThrowIfNull(setBounds);
        if (IsMaximized)
        {
            setBounds(restoredBounds, restoredDpi);
            currentBounds = restoredBounds;
            currentDpi = restoredDpi;
            IsMaximized = false;
            return;
        }

        setBounds(monitor.WorkArea, monitor.Dpi);
        restoredBounds = currentBounds;
        restoredDpi = currentDpi;
        currentBounds = monitor.WorkArea;
        currentDpi = monitor.Dpi;
        IsMaximized = true;
    }
}
