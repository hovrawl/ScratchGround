namespace ScratchGround;

public enum WindowsUiInputKind
{
    PointerMoved,
    PointerLeft,
    PointerDown,
    PointerUp,
    PointerCaptureLost,
    KeyDown,
    KeyUp,
    Character,
    PointerWheel,
    CaretBlink,
    FocusLost
}

public enum WindowsUiKey
{
    Tab,
    Space,
    Enter,
    Left,
    Right,
    Up,
    Down,
    Escape,
    A,
    B,
    F,
    G,
    K,
    L,
    O,
    P,
    R,
    T,
    W,
    C,
    X,
    V,
    Y,
    Z,
    Home,
    End,
    PageUp,
    PageDown,
    Backspace,
    Delete,
    F5,
    OemPlus,
    OemMinus,
    D0,
    D1,
    D2,
    D3,
    D4,
    D5,
    D6,
    D7,
    D8,
    D9
}

public enum WindowsUiPointerButton
{
    Primary,
    Secondary,
    Middle
}

/// <summary>Input delivered by the managed window host, using signed client pixels and a presented frame.</summary>
public readonly record struct WindowsUiInputEvent(
    WindowsUiInputKind Kind,
    ElementFrame? PresentedFrame,
    string? ElementPath,
    WindowsUiKey? Key,
    int ClientX,
    int ClientY,
    uint Dpi,
    double TimeSeconds,
    bool IsRepeat = false,
    bool Shift = false,
    bool Control = false,
    bool Alt = false,
    char Character = '\0',
    int WheelDelta = 0,
    bool HorizontalWheel = false,
    WindowsUiPointerButton Button = WindowsUiPointerButton.Primary);

/// <summary>Application-owned input, frame advancement, and presentation policy for a managed host.</summary>
public sealed record WindowsUiHostCallbacks
{
    /// <summary>Runs once after native and rendering initialization, before message pumping begins.</summary>
    public Action? Started { get; init; }

    /// <summary>Receives native input on the UI thread; return true when the visible frame changed.</summary>
    public Func<WindowsUiInputEvent, bool>? Input { get; init; }

    /// <summary>Reports whether application-owned animation currently needs frames.</summary>
    public Func<bool>? HasActiveAnimations { get; init; }

    /// <summary>Reports whether an application-owned text editor currently needs a caret blink.</summary>
    public Func<bool>? HasFocusedTextEditor { get; init; }

    /// <summary>Advances application-owned animation state at monotonic elapsed seconds.</summary>
    public Action<double>? AdvanceAnimations { get; init; }

    /// <summary>Advances application-owned animation state with monotonic elapsed and frame delta seconds.</summary>
    public Action<double, double>? AdvanceAnimationFrame { get; init; }

    /// <summary>Transforms an arranged frame for drawing and hit-testing.</summary>
    public Func<ElementFrame, ElementFrame>? PresentFrame { get; init; }

    /// <summary>Supplies the retained surface's composition presentation.</summary>
    public Func<WindowsUiSurfacePresentation>? PresentSurface { get; init; }

    /// <summary>Supplies one pending surface animation after input or a global hotkey changes its policy.</summary>
    public Func<double, WindowsUiSurfaceAnimation?>? SurfaceAnimationRequested { get; init; }

    /// <summary>Finalizes application-owned surface state after native composition playback completes.</summary>
    public Action<double>? SurfaceAnimationCompleted { get; init; }

    /// <summary>Receives a registered global hotkey on the owning UI thread, including while the window is hidden.</summary>
    public Func<double, bool>? GlobalHotKeyPressed { get; init; }
}