namespace ScratchGround;

/// <summary>
/// An app that tests and tools can read: the canvas or window class an app derives from. Pass it to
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
}
