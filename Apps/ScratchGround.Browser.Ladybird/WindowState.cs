using ScratchGround;

namespace ScratchGround.Browser.Ladybird;

[Flags]
public enum WindowResizeEdge
{
    None = 0,
    Left = 1 << 0,
    Right = 1 << 1,
    Top = 1 << 2,
    Bottom = 1 << 3,
    TopLeft = Top | Left,
    TopRight = Top | Right,
    BottomLeft = Bottom | Left,
    BottomRight = Bottom | Right
}

public sealed class WindowState(ScreenPixelRect initialBounds, uint initialDpi)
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
        return SetRestoredBounds(moved, currentDpi, setBounds);
    }

    public bool SetRestoredBounds(ScreenPixelRect newBounds, uint newDpi, Action<ScreenPixelRect, uint> setBounds)
    {
        ArgumentNullException.ThrowIfNull(setBounds);
        if (IsMaximized)
        {
            return false;
        }

        uint effectiveDpi = newDpi > 0 ? newDpi : currentDpi;
        if (newBounds == currentBounds && effectiveDpi == currentDpi)
        {
            return false;
        }

        setBounds(newBounds, effectiveDpi);
        currentBounds = newBounds;
        currentDpi = effectiveDpi;
        restoredBounds = newBounds;
        restoredDpi = effectiveDpi;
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

    public static WindowResizeEdge HitTestResizeEdge(
        int clientX,
        int clientY,
        int clientWidth,
        int clientHeight,
        int borderPixels)
    {
        if (borderPixels <= 0 || clientWidth <= 0 || clientHeight <= 0)
        {
            return WindowResizeEdge.None;
        }

        if (clientX < 0 || clientY < 0 || clientX >= clientWidth || clientY >= clientHeight)
        {
            return WindowResizeEdge.None;
        }

        int effectiveBorder = Math.Min(borderPixels, Math.Min(clientWidth, clientHeight) / 3);
        if (effectiveBorder <= 0)
        {
            return WindowResizeEdge.None;
        }

        WindowResizeEdge edge = WindowResizeEdge.None;
        if (clientX < effectiveBorder)
        {
            edge |= WindowResizeEdge.Left;
        }
        else if (clientX >= clientWidth - effectiveBorder)
        {
            edge |= WindowResizeEdge.Right;
        }

        if (clientY < effectiveBorder)
        {
            edge |= WindowResizeEdge.Top;
        }
        else if (clientY >= clientHeight - effectiveBorder)
        {
            edge |= WindowResizeEdge.Bottom;
        }

        return edge;
    }

    public static UiCursor? CursorForResizeEdge(WindowResizeEdge edge) => edge switch
    {
        WindowResizeEdge.Left or WindowResizeEdge.Right => UiCursor.ResizeHorizontal,
        WindowResizeEdge.Top or WindowResizeEdge.Bottom => UiCursor.ResizeVertical,
        WindowResizeEdge.TopLeft or WindowResizeEdge.BottomRight => UiCursor.ResizeNwSe,
        WindowResizeEdge.TopRight or WindowResizeEdge.BottomLeft => UiCursor.ResizeNeSw,
        _ => null
    };

    public static ScreenPixelRect ComputeResizedBounds(
        ScreenPixelRect startBounds,
        WindowResizeEdge edge,
        int deltaScreenX,
        int deltaScreenY,
        int minWidthPixels,
        int minHeightPixels)
    {
        int minW = Math.Max(1, minWidthPixels);
        int minH = Math.Max(1, minHeightPixels);

        int left = startBounds.X;
        int top = startBounds.Y;
        int right = checked(startBounds.X + startBounds.Width);
        int bottom = checked(startBounds.Y + startBounds.Height);

        if ((edge & WindowResizeEdge.Left) != 0)
        {
            left = Math.Min(checked(left + deltaScreenX), right - minW);
        }

        if ((edge & WindowResizeEdge.Right) != 0)
        {
            right = Math.Max(checked(right + deltaScreenX), left + minW);
        }

        if ((edge & WindowResizeEdge.Top) != 0)
        {
            top = Math.Min(checked(top + deltaScreenY), bottom - minH);
        }

        if ((edge & WindowResizeEdge.Bottom) != 0)
        {
            bottom = Math.Max(checked(bottom + deltaScreenY), top + minH);
        }

        return new ScreenPixelRect(left, top, right - left, bottom - top);
    }
}
