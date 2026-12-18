namespace ScratchGround;

/// <summary>What happened in a <see cref="WindowsUiInputEvent"/>.</summary>
/// <remarks>
/// Pointer kinds carry a client position in physical pixels; the other kinds carry -1, -1. The host does not
/// interpret input beyond activation (a primary click on an element with an
/// <see cref="ElementOptions.Interaction"/>): focus, shortcuts, text editing and scrolling are the app's.
/// </remarks>
public enum WindowsUiInputKind
{
    /// <summary>The pointer moved over the client area, or anywhere while the window holds pointer capture.
    /// <see cref="WindowsUiInputEvent.ElementPath"/> names the interactive element under it, if any.</summary>
    PointerMoved,

    /// <summary>The pointer left the client area. The position is -1, -1 and there is no element path.</summary>
    PointerLeft,

    /// <summary>A mouse button was pressed over the client area; <see cref="WindowsUiInputEvent.Button"/> says which.
    /// A primary press on an interactive element captures the pointer until the button is released.</summary>
    PointerDown,

    /// <summary>A mouse button was released. When a primary press and release land on the same interactive element,
    /// the activation hook (<see cref="WindowsUiWindow.OnActivate"/>) runs right after this event.</summary>
    PointerUp,

    /// <summary>Another window or Windows itself took pointer capture away while a primary press or
    /// <see cref="WindowsUiHost.CapturePointer"/> held it. End any drag in progress. Not sent when capture ends
    /// normally or through <see cref="WindowsUiHost.ReleasePointerCapture"/>.</summary>
    PointerCaptureLost,

    /// <summary>A key was pressed, or repeats while held (<see cref="WindowsUiInputEvent.IsRepeat"/>).
    /// <see cref="WindowsUiInputEvent.Key"/> names it. Alt combinations and F10 also go on to Windows afterwards, so
    /// Alt+F4 still closes the window. Keys with no <see cref="WindowsUiKey"/> (media keys, IME keys) are not
    /// delivered.</summary>
    KeyDown,

    /// <summary>A key was released. <see cref="WindowsUiInputEvent.Key"/> names it.</summary>
    KeyUp,

    /// <summary>
    /// One UTF-16 code unit of typed text in <see cref="WindowsUiInputEvent.Character"/>, after the keyboard layout
    /// and dead keys. A character outside the Basic Multilingual Plane arrives as two events (a surrogate pair).
    /// </summary>
    /// <remarks>
    /// Enter, Tab, Backspace and Escape also arrive here as control characters ('\r', '\t', '\b', '\u001b')
    /// after their <see cref="KeyDown"/>. Ignore characters below U+0020 when you handle those keys as keys, or they
    /// act twice. The control character Windows types after a Ctrl shortcut (Ctrl without Alt) is dropped; Ctrl+Alt
    /// (AltGr) text is delivered.
    /// </remarks>
    Character,

    /// <summary>The mouse wheel turned. <see cref="WindowsUiInputEvent.WheelDelta"/> is in Windows wheel units (120
    /// per notch) and <see cref="WindowsUiInputEvent.HorizontalWheel"/> marks a tilt or horizontal wheel. The position
    /// and element path are where the pointer is.</summary>
    PointerWheel,

    /// <summary>A caret blink tick, about every 530 ms, while the window is visible, accepts input and the app reports
    /// a focused text editor (<see cref="WindowsUiWindow.IsTextEditorFocused"/>). Toggle the caret and return true to
    /// redraw. Pointer, key, character and wheel input restart the interval.</summary>
    CaretBlink,

    /// <summary>The window lost keyboard focus, or its surface stopped accepting input (hidden, or a surface
    /// animation started). Pointer capture and any pending press are already cancelled; clear held-key and drag
    /// state.</summary>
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
/// <remarks>
/// The punctuation keys (the Oem names) are named for what they type on a US layout. Other layouts put other
/// characters on them, so take text from <see cref="WindowsUiInputKind.Character"/> and keep these for shortcuts.
/// Numeric keypad digits, + and - read as the matching main-keyboard keys. A <see cref="WindowsUiHotKey"/> can use
/// any of these keys.
/// </remarks>
public enum WindowsUiKey
{
    /// <summary>The Tab key.</summary>
    Tab,

    /// <summary>The space bar.</summary>
    Space,

    /// <summary>Enter, on the main keyboard or the numeric keypad.</summary>
    Enter,

    /// <summary>The Left arrow key.</summary>
    Left,

    /// <summary>The Right arrow key.</summary>
    Right,

    /// <summary>The Up arrow key.</summary>
    Up,

    /// <summary>The Down arrow key.</summary>
    Down,

    /// <summary>The Esc key.</summary>
    Escape,

    /// <summary>The A key.</summary>
    A,

    /// <summary>The B key.</summary>
    B,

    /// <summary>The F key.</summary>
    F,

    /// <summary>The G key.</summary>
    G,

    /// <summary>The K key.</summary>
    K,

    /// <summary>The L key.</summary>
    L,

    /// <summary>The O key.</summary>
    O,

    /// <summary>The P key.</summary>
    P,

    /// <summary>The R key.</summary>
    R,

    /// <summary>The T key.</summary>
    T,

    /// <summary>The W key.</summary>
    W,

    /// <summary>The C key.</summary>
    C,

    /// <summary>The X key.</summary>
    X,

    /// <summary>The V key.</summary>
    V,

    /// <summary>The Y key.</summary>
    Y,

    /// <summary>The Z key.</summary>
    Z,

    /// <summary>The Home key.</summary>
    Home,

    /// <summary>The End key.</summary>
    End,

    /// <summary>The Page Up key.</summary>
    PageUp,

    /// <summary>The Page Down key.</summary>
    PageDown,

    /// <summary>The Backspace key.</summary>
    Backspace,

    /// <summary>The Delete key.</summary>
    Delete,

    /// <summary>The F5 function key.</summary>
    F5,

    /// <summary>The = and + key on a US layout; the numeric keypad's + also reads as this key.</summary>
    OemPlus,

    /// <summary>The - and _ key on a US layout; the numeric keypad's - also reads as this key.</summary>
    OemMinus,

    /// <summary>The 0 key, on the top row or the numeric keypad.</summary>
    D0,

    /// <summary>The 1 key, on the top row or the numeric keypad.</summary>
    D1,

    /// <summary>The 2 key, on the top row or the numeric keypad.</summary>
    D2,

    /// <summary>The 3 key, on the top row or the numeric keypad.</summary>
    D3,

    /// <summary>The 4 key, on the top row or the numeric keypad.</summary>
    D4,

    /// <summary>The 5 key, on the top row or the numeric keypad.</summary>
    D5,

    /// <summary>The 6 key, on the top row or the numeric keypad.</summary>
    D6,

    /// <summary>The 7 key, on the top row or the numeric keypad.</summary>
    D7,

    /// <summary>The 8 key, on the top row or the numeric keypad.</summary>
    D8,

    /// <summary>The 9 key, on the top row or the numeric keypad.</summary>
    D9,

    // Added after D9 so the keys above keep their numbers.

    /// <summary>The D key.</summary>
    D,

    /// <summary>The E key.</summary>
    E,

    /// <summary>The H key.</summary>
    H,

    /// <summary>The I key.</summary>
    I,

    /// <summary>The J key.</summary>
    J,

    /// <summary>The M key.</summary>
    M,

    /// <summary>The N key.</summary>
    N,

    /// <summary>The Q key.</summary>
    Q,

    /// <summary>The S key.</summary>
    S,

    /// <summary>The U key.</summary>
    U,

    /// <summary>The F1 function key.</summary>
    F1,

    /// <summary>The F2 function key.</summary>
    F2,

    /// <summary>The F3 function key.</summary>
    F3,

    /// <summary>The F4 function key.</summary>
    F4,

    /// <summary>The F6 function key.</summary>
    F6,

    /// <summary>The F7 function key.</summary>
    F7,

    /// <summary>The F8 function key.</summary>
    F8,

    /// <summary>The F9 function key.</summary>
    F9,

    /// <summary>The F10 function key. Windows treats it as a system key, so it also goes on to Windows after the app
    /// sees it.</summary>
    F10,

    /// <summary>The F11 function key.</summary>
    F11,

    /// <summary>The F12 function key.</summary>
    F12,

    /// <summary>The F13 function key.</summary>
    F13,

    /// <summary>The F14 function key.</summary>
    F14,

    /// <summary>The F15 function key.</summary>
    F15,

    /// <summary>The F16 function key.</summary>
    F16,

    /// <summary>The F17 function key.</summary>
    F17,

    /// <summary>The F18 function key.</summary>
    F18,

    /// <summary>The F19 function key.</summary>
    F19,

    /// <summary>The F20 function key.</summary>
    F20,

    /// <summary>The F21 function key.</summary>
    F21,

    /// <summary>The F22 function key.</summary>
    F22,

    /// <summary>The F23 function key.</summary>
    F23,

    /// <summary>The F24 function key.</summary>
    F24,

    /// <summary>The Insert key.</summary>
    Insert,

    /// <summary>Shift, either side, pressed or released on its own. <see cref="WindowsUiInputEvent.Shift"/> says
    /// whether it is held with another key.</summary>
    Shift,

    /// <summary>Ctrl, either side, pressed or released on its own. <see cref="WindowsUiInputEvent.Control"/> says
    /// whether it is held with another key.</summary>
    Control,

    /// <summary>Alt, either side, pressed or released on its own. <see cref="WindowsUiInputEvent.Alt"/> says
    /// whether it is held with another key.</summary>
    Alt,

    /// <summary>The ; and : key on a US layout.</summary>
    OemSemicolon,

    /// <summary>The , and &lt; key on a US layout.</summary>
    OemComma,

    /// <summary>The . and &gt; key on a US layout.</summary>
    OemPeriod,

    /// <summary>The / and ? key on a US layout.</summary>
    OemQuestion,

    /// <summary>The ` and ~ key on a US layout.</summary>
    OemTilde,

    /// <summary>The [ and { key on a US layout.</summary>
    OemOpenBrackets,

    /// <summary>The \ and | key on a US layout.</summary>
    OemPipe,

    /// <summary>The ] and } key on a US layout.</summary>
    OemCloseBrackets,

    /// <summary>The ' and " key on a US layout.</summary>
    OemQuotes,

    /// <summary>The extra key beside left Shift on ISO keyboards.</summary>
    OemBackslash,

    /// <summary>The numeric keypad's * key.</summary>
    Multiply,

    /// <summary>The numeric keypad's / key.</summary>
    Divide,

    /// <summary>The numeric keypad's decimal point key.</summary>
    Decimal,

    /// <summary>The Menu (application) key.</summary>
    ContextMenu,

    /// <summary>The Pause key.</summary>
    Pause,

    /// <summary>The Caps Lock key.</summary>
    CapsLock,

    /// <summary>The Num Lock key.</summary>
    NumLock,

    /// <summary>The Scroll Lock key.</summary>
    ScrollLock,

    /// <summary>The Print Screen key. Windows often keeps it for screenshots, so it may arrive only as a key
    /// up.</summary>
    PrintScreen
}

/// <summary>Which mouse button a <see cref="WindowsUiInputKind.PointerDown"/> or
/// <see cref="WindowsUiInputKind.PointerUp"/> is for.</summary>
public enum WindowsUiPointerButton
{
    /// <summary>The primary (usually left) button. Only this button activates interactive elements.</summary>
    Primary,

    /// <summary>The secondary (usually right) button. The host opens no context menu; that is the app's to
    /// draw.</summary>
    Secondary,

    /// <summary>The middle button or wheel click.</summary>
    Middle
}

/// <summary>One piece of input from the window host, delivered on the UI thread.</summary>
/// <remarks>
/// Positions are signed client pixels (physical pixels from the window's top-left corner). Convert them to logical
/// units (DIPs) with <see cref="WindowsUiGeometry.ClientPixelsToDips"/> using <see cref="Dpi"/>, or hit-test with
/// <see cref="ElementFrame.HitTestPixels"/> on <see cref="PresentedFrame"/>. Fields that don't apply to a kind keep
/// their defaults.
/// </remarks>
/// <param name="Kind">What happened.</param>
/// <param name="PresentedFrame">The frame on screen when the input arrived (after
/// <see cref="WindowsUiHostCallbacks.PresentFrame"/>), for the app's own hit-testing; null before the first
/// frame.</param>
/// <param name="ElementPath">The path of the topmost interactive element (one with
/// <see cref="ElementOptions.Interaction"/>) under the pointer, or null when there is none or the kind has no
/// position.</param>
/// <param name="Key">The key for <see cref="WindowsUiInputKind.KeyDown"/> and <see cref="WindowsUiInputKind.KeyUp"/>;
/// null otherwise.</param>
/// <param name="ClientX">Pointer x in client physical pixels; -1 for kinds with no position. May be negative or past
/// the window's width while the pointer is captured.</param>
/// <param name="ClientY">Pointer y in client physical pixels; -1 for kinds with no position.</param>
/// <param name="Dpi">The window's DPI when the input arrived (96 is 100% scaling).</param>
/// <param name="TimeSeconds">Seconds since <see cref="WindowsUiHost.Run"/> started, on the same clock as the
/// animation and surface-animation hooks.</param>
/// <param name="IsRepeat">True for a <see cref="WindowsUiInputKind.KeyDown"/> that Windows repeats while the key is
/// held.</param>
/// <param name="Shift">Whether Shift was held when the event was read.</param>
/// <param name="Control">Whether Ctrl was held when the event was read.</param>
/// <param name="Alt">Whether Alt was held when the event was read. Ctrl and Alt together may be AltGr typing text,
/// not a shortcut.</param>
/// <param name="Character">The typed UTF-16 code unit for <see cref="WindowsUiInputKind.Character"/>; '\0'
/// otherwise.</param>
/// <param name="WheelDelta">Wheel movement for <see cref="WindowsUiInputKind.PointerWheel"/> in Windows units: 120
/// per notch, less on smooth-scrolling devices. Positive is away from the user (up), or right for a horizontal
/// wheel.</param>
/// <param name="HorizontalWheel">True when <see cref="WheelDelta"/> is horizontal.</param>
/// <param name="Button">Which mouse button a <see cref="WindowsUiInputKind.PointerDown"/> or
/// <see cref="WindowsUiInputKind.PointerUp"/> is for.</param>
/// <param name="Paths">Full paths of the dropped files and folders for <see cref="WindowsUiInputKind.FilesDropped"/>;
/// null otherwise.</param>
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

/// <summary>The app's hooks for a <see cref="WindowsUiHost"/>: input, animation frames and presentation.</summary>
/// <remarks>
/// Pass these to <see cref="WindowsUiHost.Run"/>; <see cref="WindowsUiWindow"/> builds them from its virtual
/// methods. Every hook runs on the UI thread that runs the host. An exception thrown from any hook closes the window
/// and is rethrown from <see cref="WindowsUiHost.Run"/>. Some hooks must come in pairs or
/// <see cref="WindowsUiHost.Run"/> throws: <see cref="HasActiveAnimations"/> with exactly one of
/// <see cref="AdvanceAnimations"/> or <see cref="AdvanceAnimationFrame"/>; <see cref="SurfaceAnimationRequested"/>
/// with <see cref="SurfaceAnimationCompleted"/>; and <see cref="GlobalHotKeyPressed"/> whenever
/// <see cref="WindowsUiHostOptions.HotKey"/> is set.
/// </remarks>
public sealed record WindowsUiHostCallbacks
{
    /// <summary>Runs once after the window is created and the first frame is drawn, before the message loop
    /// starts.</summary>
    public Action? Started { get; init; }

    /// <summary>Receives each input event. Return true when app state changed and the frame must be described and
    /// drawn again; false leaves the frame as it is.</summary>
    public Func<WindowsUiInputEvent, bool>? Input { get; init; }

    /// <summary>Reports whether app-owned animation needs frames. While it returns true the host calls the advance
    /// hook and redraws once per compositor frame (or about every 16 ms when the compositor clock is unavailable);
    /// return false when idle so the host stops ticking.</summary>
    public Func<bool>? HasActiveAnimations { get; init; }

    /// <summary>Reports whether an app-owned text editor has focus and needs
    /// <see cref="WindowsUiInputKind.CaretBlink"/> ticks. Checked after each input event.</summary>
    public Func<bool>? HasFocusedTextEditor { get; init; }

    /// <summary>Advances app-owned animation to the given time in seconds since <see cref="WindowsUiHost.Run"/>
    /// started. Supply this or <see cref="AdvanceAnimationFrame"/>, not both.</summary>
    public Action<double>? AdvanceAnimations { get; init; }

    /// <summary>Advances app-owned animation with the elapsed seconds since <see cref="WindowsUiHost.Run"/> started
    /// and the seconds since the previous animation frame. Supply this or <see cref="AdvanceAnimations"/>, not
    /// both.</summary>
    public Action<double, double>? AdvanceAnimationFrame { get; init; }

    /// <summary>Returns the frame to draw and hit-test in place of the freshly arranged one, for example one mapped
    /// through <see cref="ElementPresentation"/> for animation. Return the argument unchanged when there is nothing to
    /// change.</summary>
    public Func<ElementFrame, ElementFrame>? PresentFrame { get; init; }

    /// <summary>Returns how the whole window surface should be shown at rest (offset, scale, opacity, visibility,
    /// whether it takes input). Called after each input, hotkey and frame; when null the surface uses
    /// <see cref="WindowsUiSurfacePresentation.VisibleRest"/>.</summary>
    public Func<WindowsUiSurfacePresentation>? PresentSurface { get; init; }

    /// <summary>Supplies the host-owned window chrome (drop shadow and border) for the current frame.</summary>
    public Func<WindowsUiWindowChrome>? PresentChrome { get; init; }

    /// <summary>Called with the current host time after each input, hotkey and frame; return a
    /// <see cref="WindowsUiSurfaceAnimation"/> to start one, or null. Return each animation once: a new one replaces
    /// any that is playing, and the replaced one gets no <see cref="SurfaceAnimationCompleted"/> call. The surface
    /// takes no input while an animation plays.</summary>
    public Func<double, WindowsUiSurfaceAnimation?>? SurfaceAnimationRequested { get; init; }

    /// <summary>Called with the host time once a surface animation has finished playing, so the app can settle its
    /// state; <see cref="PresentSurface"/> is read again right after.</summary>
    public Action<double>? SurfaceAnimationCompleted { get; init; }

    /// <summary>Receives the registered global hotkey with the current host time, also while the window is hidden.
    /// Return true when the frame must be drawn again.</summary>
    public Func<double, bool>? GlobalHotKeyPressed { get; init; }
}