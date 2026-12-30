namespace ScratchGround;

/// <summary>
/// An app that tests and tools can read and use: the canvas or window class an app derives from. Pass it to
/// <c>UiAutomation</c> in the ScratchGround.Automation package. Only ScratchGround's hosts implement it.
/// </summary>
/// <remarks>It costs a host nothing until something attaches.</remarks>
public interface IUiAutomationHost
{
    /// <summary>What to call the app: its canvas's id, or its window's title.</summary>
    internal string AutomationName { get; }

    /// <summary>The frame on screen, or null before the first.</summary>
    internal ElementFrame? PresentedFrame { get; }

    /// <summary>Physical pixels per logical unit.</summary>
    internal float PixelScale { get; }

    /// <summary>Whether the app is asking for animation frames.</summary>
    internal bool IsAnimating { get; }

    /// <summary>Whether a frame is waiting to be drawn.</summary>
    internal bool IsFramePending { get; }

    /// <summary>What the app threw when that stopped it, or null.</summary>
    internal Exception? StoppedBy { get; }

    /// <summary>Calls <paramref name="arranged"/> with each frame as it was laid out, before the app presents it; null
    /// stops.</summary>
    internal void WatchArranged(Action<ElementFrame>? arranged);

    /// <summary>Runs something on the app's own thread, from any thread, once what already waits there is done. The other
    /// members are for that thread.</summary>
    /// <returns>A task that completes when it has run. It never completes if the app ends first.</returns>
    internal Task AutomateAsync(Action action);

    /// <summary>Gives the app input as if a person had made it.</summary>
    /// <exception cref="NotSupportedException">The host has no such input.</exception>
    internal void Automate(in AutomatedInput input);

    /// <summary>Draws the frame on screen again into a picture, as rows of RGBA bytes. Null where the page has the
    /// picture.</summary>
    internal (int Width, int Height, byte[] Rgba)? DrawPicture();
}

/// <summary>One piece of input for <see cref="IUiAutomationHost.Automate"/>. Positions and sizes are in logical units
/// (DIPs).</summary>
internal readonly record struct AutomatedInput(AutomatedInputKind Kind)
{
    /// <summary>The place, or the new width.</summary>
    public float X { get; init; }

    /// <summary>The place, or the new height.</summary>
    public float Y { get; init; }

    public UiPointerKind Pointer { get; init; }
    public int PointerId { get; init; }
    public UiPointerButton Button { get; init; }
    public bool Shift { get; init; }
    public bool Control { get; init; }
    public bool Alt { get; init; }
    public bool Meta { get; init; }
    public UiKey Key { get; init; }
    public bool IsRepeat { get; init; }

    /// <summary>How far the wheel turned, 120 a notch.</summary>
    public int WheelDelta { get; init; }

    public bool IsHorizontal { get; init; }
    public string? Text { get; init; }
    public UiColorScheme ColorScheme { get; init; }
}

internal enum AutomatedInputKind
{
    PointerMove,
    PointerDown,
    PointerUp,
    PointerCancel,
    Wheel,
    KeyDown,
    KeyUp,
    Text,
    Resize,
    ColorScheme
}
