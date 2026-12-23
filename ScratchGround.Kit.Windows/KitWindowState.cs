namespace ScratchGround.Kit;

/// <summary>Which edges of a window a resize drags, from <see cref="KitWindowState.HitTestResizeEdge"/>.</summary>
[Flags]
public enum KitResizeEdge
{
    /// <summary>No edge: the point is inside the window.</summary>
    None = 0,

    /// <summary>The left edge.</summary>
    Left = 1 << 0,

    /// <summary>The right edge.</summary>
    Right = 1 << 1,

    /// <summary>The top edge.</summary>
    Top = 1 << 2,

    /// <summary>The bottom edge.</summary>
    Bottom = 1 << 3,

    /// <summary>The top left corner.</summary>
    TopLeft = Top | Left,

    /// <summary>The top right corner.</summary>
    TopRight = Top | Right,

    /// <summary>The bottom left corner.</summary>
    BottomLeft = Bottom | Left,

    /// <summary>The bottom right corner.</summary>
    BottomRight = Bottom | Right,
}

/// <summary>
/// Where a borderless window is and whether it is maximised, for apps that move, maximise and resize their own
/// windows. ScratchGround leaves placement to the app, so this is the app's state, kept in one place.
/// </summary>
/// <remarks>
/// Pass the host's <c>SetBounds</c> as <c>setBounds</c>: the state changes only after the call returns, so a call that
/// throws leaves it as it was. Moving and resizing do nothing while the window is maximised.
/// </remarks>
/// <param name="initialBounds">Where the window starts, in screen pixels.</param>
/// <param name="initialDpi">The DPI of the monitor it starts on.</param>
public sealed class KitWindowState(ScreenPixelRect initialBounds, uint initialDpi)
{
    private ScreenPixelRect restoredBounds = initialBounds;
    private uint restoredDpi = initialDpi;
    private ScreenPixelRect currentBounds = initialBounds;
    private uint currentDpi = initialDpi;

    /// <summary>Where the window is now, in screen pixels.</summary>
    public ScreenPixelRect CurrentBounds => currentBounds;

    /// <summary>The DPI of the monitor the window is on now.</summary>
    public uint CurrentDpi => currentDpi;

    /// <summary>Where the window goes back to when it is restored.</summary>
    public ScreenPixelRect RestoredBounds => restoredBounds;

    /// <summary>True while the window fills its monitor's work area.</summary>
    public bool IsMaximized { get; private set; }

    /// <summary>Moves the window by a number of screen pixels, as a title-bar drag does; returns true when it
    /// moved.</summary>
    public bool MoveByPixels(int deltaX, int deltaY, Action<ScreenPixelRect, uint> setBounds)
    {
        ArgumentNullException.ThrowIfNull(setBounds);
        if (IsMaximized || (deltaX == 0 && deltaY == 0))
        {
            return false;
        }

        ScreenPixelRect moved = currentBounds with
        {
            X = checked(currentBounds.X + deltaX),
            Y = checked(currentBounds.Y + deltaY),
        };
        return SetRestoredBounds(moved, currentDpi, setBounds);
    }

    /// <summary>Puts the window at new bounds while it isn't maximised, as a resize does; returns true when it
    /// changed. A <paramref name="dpi"/> of 0 keeps the current one.</summary>
    public bool SetRestoredBounds(ScreenPixelRect bounds, uint dpi, Action<ScreenPixelRect, uint> setBounds)
    {
        ArgumentNullException.ThrowIfNull(setBounds);
        if (IsMaximized)
        {
            return false;
        }

        uint effectiveDpi = dpi > 0 ? dpi : currentDpi;
        if (bounds == currentBounds && effectiveDpi == currentDpi)
        {
            return false;
        }

        setBounds(bounds, effectiveDpi);
        currentBounds = bounds;
        currentDpi = effectiveDpi;
        restoredBounds = bounds;
        restoredDpi = effectiveDpi;
        return true;
    }

    /// <summary>Maximises the window to <paramref name="monitor"/>'s work area, or restores it if it is maximised, as
    /// a double-click on the title bar does.</summary>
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

    /// <summary>The edge or corner a point near the window's border would resize, or none. Corners take the point
    /// when it is near two edges.</summary>
    /// <param name="clientX">The point's x in client pixels.</param>
    /// <param name="clientY">The point's y in client pixels.</param>
    /// <param name="clientWidth">The window's client width in pixels.</param>
    /// <param name="clientHeight">The window's client height in pixels.</param>
    /// <param name="borderPixels">How wide the resize border is, in pixels; kept below a third of the window.</param>
    public static KitResizeEdge HitTestResizeEdge(int clientX, int clientY, int clientWidth, int clientHeight, int borderPixels)
    {
        if (borderPixels <= 0 || clientWidth <= 0 || clientHeight <= 0 ||
            clientX < 0 || clientY < 0 || clientX >= clientWidth || clientY >= clientHeight)
        {
            return KitResizeEdge.None;
        }

        int border = Math.Min(borderPixels, Math.Min(clientWidth, clientHeight) / 3);
        if (border <= 0)
        {
            return KitResizeEdge.None;
        }

        KitResizeEdge edge = KitResizeEdge.None;
        if (clientX < border)
        {
            edge |= KitResizeEdge.Left;
        }
        else if (clientX >= clientWidth - border)
        {
            edge |= KitResizeEdge.Right;
        }

        if (clientY < border)
        {
            edge |= KitResizeEdge.Top;
        }
        else if (clientY >= clientHeight - border)
        {
            edge |= KitResizeEdge.Bottom;
        }

        return edge;
    }

    /// <summary>The cursor that shows an edge can be dragged, or null for none.</summary>
    public static UiCursor? CursorFor(KitResizeEdge edge) => edge switch
    {
        KitResizeEdge.Left or KitResizeEdge.Right => UiCursor.ResizeHorizontal,
        KitResizeEdge.Top or KitResizeEdge.Bottom => UiCursor.ResizeVertical,
        KitResizeEdge.TopLeft or KitResizeEdge.BottomRight => UiCursor.ResizeNwSe,
        KitResizeEdge.TopRight or KitResizeEdge.BottomLeft => UiCursor.ResizeNeSw,
        _ => null,
    };

    /// <summary>The bounds after dragging <paramref name="edge"/> by a distance from where the drag started, kept at
    /// least the minimum size with the opposite edges fixed.</summary>
    public static ScreenPixelRect ResizedBounds(ScreenPixelRect start, KitResizeEdge edge, int deltaX, int deltaY,
        int minWidth, int minHeight)
    {
        int minW = Math.Max(1, minWidth);
        int minH = Math.Max(1, minHeight);
        int left = start.X;
        int top = start.Y;
        int right = checked(start.X + start.Width);
        int bottom = checked(start.Y + start.Height);

        if ((edge & KitResizeEdge.Left) != 0)
        {
            left = Math.Min(checked(left + deltaX), right - minW);
        }

        if ((edge & KitResizeEdge.Right) != 0)
        {
            right = Math.Max(checked(right + deltaX), left + minW);
        }

        if ((edge & KitResizeEdge.Top) != 0)
        {
            top = Math.Min(checked(top + deltaY), bottom - minH);
        }

        if ((edge & KitResizeEdge.Bottom) != 0)
        {
            bottom = Math.Max(checked(bottom + deltaY), top + minH);
        }

        return new ScreenPixelRect(left, top, right - left, bottom - top);
    }
}
