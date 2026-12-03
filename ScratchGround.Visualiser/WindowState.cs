using ScratchGround;

namespace ScratchGround.Visualiser;

internal sealed class WindowState(ScreenPixelRect initialBounds, uint initialDpi)
{
    private ScreenPixelRect restoredBounds = initialBounds;
    private uint restoredDpi = initialDpi;
    private ScreenPixelRect currentBounds = initialBounds;
    private uint currentDpi = initialDpi;

    public ScreenPixelRect CurrentBounds => currentBounds;

    public bool IsMaximized { get; private set; }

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
