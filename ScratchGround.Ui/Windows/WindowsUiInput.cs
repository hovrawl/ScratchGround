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
    FocusLost,

    /// <summary>Files or folders were dropped on the window from Explorer or the desktop. Only sent when
    /// <see cref="WindowsUiHostOptions.AcceptsFileDrops"/> is on. <see cref="WindowsUiInputEvent.Paths"/> holds their
    /// full paths, and the client position and element path say where they landed. Nothing is copied or opened:
    /// what a drop means is up to the app.</summary>
    FilesDropped
}

/// <summary>
/// A key, by where it is on the keyboard, for <see cref="WindowsUiInputKind.KeyDown"/> and
/// <see cref="WindowsUiInputKind.KeyUp"/>. Every key that has one arrives as a key event, letters included; text still
/// arrives separately as <see cref="WindowsUiInputKind.Character"/>, which follows the keyboard layout and dead keys.
/// A Ctrl shortcut is its key only: the control character Windows types after it (Ctrl+S's 0x13) is not delivered.
/// </summary>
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
    D9,

    // Added after D9 so the keys above keep their numbers.

    D,
    E,
    H,
    I,
    J,
    M,
    N,
    Q,
    S,
    U,
    F1,
    F2,
    F3,
    F4,
    F6,
    F7,
    F8,
    F9,
    F10,
    F11,
    F12,
    F13,
    F14,
    F15,
    F16,
    F17,
    F18,
    F19,
    F20,
    F21,
    F22,
    F23,
    F24,
    Insert,

    /// <summary>Shift, Ctrl or Alt pressed or let go on its own (either side); the event's own Shift, Control and Alt
    /// say which are held with any key.</summary>
    Shift,
    Control,
    Alt,

    /// <summary>The punctuation keys, named for what they type on a US layout. Other layouts put other characters
    /// on them, so type text from <see cref="WindowsUiInputKind.Character"/> and keep these for shortcuts.</summary>
    OemSemicolon,
    OemComma,
    OemPeriod,
    OemQuestion,
    OemTilde,
    OemOpenBrackets,
    OemPipe,
    OemCloseBrackets,
    OemQuotes,

    /// <summary>The extra key beside left Shift on ISO keyboards.</summary>
    OemBackslash,
    Multiply,
    Divide,
    Decimal,
    ContextMenu,
    Pause,
    CapsLock,
    NumLock,
    ScrollLock,
    PrintScreen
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
    WindowsUiPointerButton Button = WindowsUiPointerButton.Primary,
    IReadOnlyList<string>? Paths = null);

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

    /// <summary>Supplies the host-owned window chrome (drop shadow and border) for the current frame.</summary>
    public Func<WindowsUiWindowChrome>? PresentChrome { get; init; }

    /// <summary>Supplies one pending surface animation after input or a global hotkey changes its policy.</summary>
    public Func<double, WindowsUiSurfaceAnimation?>? SurfaceAnimationRequested { get; init; }

    /// <summary>Finalizes application-owned surface state after native composition playback completes.</summary>
    public Action<double>? SurfaceAnimationCompleted { get; init; }

    /// <summary>Receives a registered global hotkey on the owning UI thread, including while the window is hidden.</summary>
    public Func<double, bool>? GlobalHotKeyPressed { get; init; }
}