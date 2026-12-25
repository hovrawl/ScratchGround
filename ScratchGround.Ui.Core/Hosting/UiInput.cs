namespace ScratchGround;

/// <summary>What happened in a <see cref="UiInputEvent"/>.</summary>
/// <remarks>
/// The platform-neutral input every host other than Windows delivers (the browser host today; the Mac and iOS hosts
/// later). The Windows host keeps its own <c>WindowsUiInputEvent</c>, which carries the same information in Windows
/// terms. Pointer kinds carry a position in logical units (DIPs); the other kinds carry -1, -1. Hosts don't interpret
/// input beyond activation (a primary press and release on the same element with an
/// <see cref="ElementOptions.Interaction"/>): focus, shortcuts, text editing and scrolling are the app's.
/// </remarks>
public enum UiInputKind
{
    /// <summary>The pointer moved over the surface, or anywhere while the surface holds pointer capture.
    /// <see cref="UiInputEvent.ElementPath"/> names the interactive element under it, if any.</summary>
    PointerMoved,

    /// <summary>The pointer left the surface. The position is -1, -1 and there is no element path.</summary>
    PointerLeft,

    /// <summary>A button was pressed, or a finger or pen touched down; <see cref="UiInputEvent.Button"/> says which.
    /// A primary press on an interactive element captures the pointer until it is released.</summary>
    PointerDown,

    /// <summary>A button was released, or a finger or pen lifted. When a primary press and release land on the same
    /// interactive element, the host's activation hook runs right after this event.</summary>
    PointerUp,

    /// <summary>The platform took pointer capture away while a press or an app capture held it. End any drag in
    /// progress. Not sent when capture ends normally.</summary>
    PointerCaptureLost,

    /// <summary>A key was pressed, or repeats while held (<see cref="UiInputEvent.IsRepeat"/>).
    /// <see cref="UiInputEvent.Key"/> names it. Keys with no <see cref="UiKey"/> are not delivered.</summary>
    KeyDown,

    /// <summary>A key was released. <see cref="UiInputEvent.Key"/> names it.</summary>
    KeyUp,

    /// <summary>
    /// Typed or pasted text in <see cref="UiInputEvent.Text"/>, after the keyboard layout, dead keys and any input
    /// method. One event can hold several characters (a paste, or a committed IME composition), and a character
    /// outside the Basic Multilingual Plane arrives whole.
    /// </summary>
    /// <remarks>
    /// Unlike the Windows host's character input, control characters are never sent here: Enter, Tab, Backspace and
    /// Escape arrive only as <see cref="KeyDown"/>, and a Ctrl or Meta shortcut types nothing. Feed each
    /// <see cref="char"/> to <see cref="TextEditor.Character"/> to insert it into an editor.
    /// </remarks>
    Text,

    /// <summary>The wheel turned or the trackpad scrolled. <see cref="UiInputEvent.WheelDelta"/> uses the same units as
    /// Windows (120 per wheel notch, positive away from the user), so it can go straight to
    /// <see cref="TextEditor.Scroll"/>. <see cref="UiInputEvent.HorizontalWheel"/> marks horizontal scrolling. The
    /// position and element path are where the pointer is.</summary>
    PointerWheel,

    /// <summary>A caret blink tick, about every 530 ms, while the surface has focus and the app reports a focused text
    /// editor. Toggle the caret and return true to redraw. Pointer, key, text and wheel input restart the interval.</summary>
    CaretBlink,

    /// <summary>The surface lost keyboard focus. Pointer capture and any pending press are already cancelled; clear
    /// held-key and drag state.</summary>
    FocusLost,

    /// <summary>
    /// Two fingers pinched or spread on a touch screen, or a trackpad pinched where the platform reports it as a
    /// gesture. <see cref="UiInputEvent.Scale"/> is how much the distance between them changed since the last pinch
    /// event (above 1 spreading, below 1 pinching), and the position is the point midway between them, so the app can
    /// zoom about it and pan as the midpoint moves. The first event of a pinch has a scale of 1 and
    /// <see cref="UiInputEvent.IsRepeat"/> false; the rest have <see cref="UiInputEvent.IsRepeat"/> true. The element
    /// path is the interactive element under the midpoint when the pinch began, for every event of it.
    /// </summary>
    /// <remarks>
    /// When the second finger lands, the first finger's press is cancelled (<see cref="PointerCaptureLost"/>), and
    /// neither finger sends pointer events again until both have lifted. What a pinch does is the app's choice.
    /// Hosts that report a trackpad pinch as Ctrl+wheel (Windows, Chrome) send <see cref="PointerWheel"/> instead.
    /// </remarks>
    Pinch
}

/// <summary>
/// A key, by where it is on the keyboard, for <see cref="UiInputKind.KeyDown"/> and <see cref="UiInputKind.KeyUp"/>.
/// Text still arrives separately as <see cref="UiInputKind.Text"/>, which follows the keyboard layout.
/// </summary>
/// <remarks>
/// The names match the Windows host's <c>WindowsUiKey</c>, so shortcut code reads the same on every platform. The
/// punctuation keys (the Oem names) are named for what they type on a US layout; take text from
/// <see cref="UiInputKind.Text"/> and keep these for shortcuts. Numeric keypad digits, + and - read as the matching
/// main-keyboard keys.
/// </remarks>
public enum UiKey
{
    /// <summary>The Tab key.</summary>
    Tab,
    /// <summary>The space bar.</summary>
    Space,
    /// <summary>Enter or Return, including the keypad Enter.</summary>
    Enter,
    /// <summary>The Escape key.</summary>
    Escape,
    /// <summary>The Backspace key (Delete on a Mac keyboard).</summary>
    Backspace,
    /// <summary>The Delete key (forward delete).</summary>
    Delete,
    /// <summary>The Insert key.</summary>
    Insert,
    /// <summary>The left arrow.</summary>
    Left,
    /// <summary>The right arrow.</summary>
    Right,
    /// <summary>The up arrow.</summary>
    Up,
    /// <summary>The down arrow.</summary>
    Down,
    /// <summary>The Home key.</summary>
    Home,
    /// <summary>The End key.</summary>
    End,
    /// <summary>The Page Up key.</summary>
    PageUp,
    /// <summary>The Page Down key.</summary>
    PageDown,
    /// <summary>Either Shift key.</summary>
    Shift,
    /// <summary>Either Ctrl key.</summary>
    Control,
    /// <summary>Either Alt key (Option on a Mac keyboard).</summary>
    Alt,
    /// <summary>Either Windows key, or Command on a Mac keyboard.</summary>
    Meta,
    /// <summary>The menu (context menu) key.</summary>
    ContextMenu,
    /// <summary>The Caps Lock key.</summary>
    CapsLock,
    /// <summary>The Num Lock key.</summary>
    NumLock,
    /// <summary>The Scroll Lock key.</summary>
    ScrollLock,
    /// <summary>The Pause key.</summary>
    Pause,
    /// <summary>The Print Screen key.</summary>
    PrintScreen,
    /// <summary>The A key.</summary>
    A,
    /// <summary>The B key.</summary>
    B,
    /// <summary>The C key.</summary>
    C,
    /// <summary>The D key.</summary>
    D,
    /// <summary>The E key.</summary>
    E,
    /// <summary>The F key.</summary>
    F,
    /// <summary>The G key.</summary>
    G,
    /// <summary>The H key.</summary>
    H,
    /// <summary>The I key.</summary>
    I,
    /// <summary>The J key.</summary>
    J,
    /// <summary>The K key.</summary>
    K,
    /// <summary>The L key.</summary>
    L,
    /// <summary>The M key.</summary>
    M,
    /// <summary>The N key.</summary>
    N,
    /// <summary>The O key.</summary>
    O,
    /// <summary>The P key.</summary>
    P,
    /// <summary>The Q key.</summary>
    Q,
    /// <summary>The R key.</summary>
    R,
    /// <summary>The S key.</summary>
    S,
    /// <summary>The T key.</summary>
    T,
    /// <summary>The U key.</summary>
    U,
    /// <summary>The V key.</summary>
    V,
    /// <summary>The W key.</summary>
    W,
    /// <summary>The X key.</summary>
    X,
    /// <summary>The Y key.</summary>
    Y,
    /// <summary>The Z key.</summary>
    Z,
    /// <summary>The 0 key on the main keyboard or keypad.</summary>
    D0,
    /// <summary>The 1 key on the main keyboard or keypad.</summary>
    D1,
    /// <summary>The 2 key on the main keyboard or keypad.</summary>
    D2,
    /// <summary>The 3 key on the main keyboard or keypad.</summary>
    D3,
    /// <summary>The 4 key on the main keyboard or keypad.</summary>
    D4,
    /// <summary>The 5 key on the main keyboard or keypad.</summary>
    D5,
    /// <summary>The 6 key on the main keyboard or keypad.</summary>
    D6,
    /// <summary>The 7 key on the main keyboard or keypad.</summary>
    D7,
    /// <summary>The 8 key on the main keyboard or keypad.</summary>
    D8,
    /// <summary>The 9 key on the main keyboard or keypad.</summary>
    D9,
    /// <summary>F1.</summary>
    F1,
    /// <summary>F2.</summary>
    F2,
    /// <summary>F3.</summary>
    F3,
    /// <summary>F4.</summary>
    F4,
    /// <summary>F5.</summary>
    F5,
    /// <summary>F6.</summary>
    F6,
    /// <summary>F7.</summary>
    F7,
    /// <summary>F8.</summary>
    F8,
    /// <summary>F9.</summary>
    F9,
    /// <summary>F10.</summary>
    F10,
    /// <summary>F11.</summary>
    F11,
    /// <summary>F12.</summary>
    F12,
    /// <summary>F13.</summary>
    F13,
    /// <summary>F14.</summary>
    F14,
    /// <summary>F15.</summary>
    F15,
    /// <summary>F16.</summary>
    F16,
    /// <summary>F17.</summary>
    F17,
    /// <summary>F18.</summary>
    F18,
    /// <summary>F19.</summary>
    F19,
    /// <summary>F20.</summary>
    F20,
    /// <summary>F21.</summary>
    F21,
    /// <summary>F22.</summary>
    F22,
    /// <summary>F23.</summary>
    F23,
    /// <summary>F24.</summary>
    F24,
    /// <summary>The = and + key, or keypad +.</summary>
    OemPlus,
    /// <summary>The - and _ key, or keypad -.</summary>
    OemMinus,
    /// <summary>The ; and : key.</summary>
    OemSemicolon,
    /// <summary>The , and &lt; key.</summary>
    OemComma,
    /// <summary>The . and &gt; key.</summary>
    OemPeriod,
    /// <summary>The / and ? key.</summary>
    OemQuestion,
    /// <summary>The ` and ~ key.</summary>
    OemTilde,
    /// <summary>The [ and { key.</summary>
    OemOpenBrackets,
    /// <summary>The \ and | key.</summary>
    OemPipe,
    /// <summary>The ] and } key.</summary>
    OemCloseBrackets,
    /// <summary>The ' and " key.</summary>
    OemQuotes,
    /// <summary>The extra key between left Shift and Z on ISO keyboards.</summary>
    OemBackslash,
    /// <summary>Keypad *.</summary>
    Multiply,
    /// <summary>Keypad /.</summary>
    Divide,
    /// <summary>Keypad decimal point.</summary>
    Decimal
}

/// <summary>Which button a <see cref="UiInputKind.PointerDown"/> or <see cref="UiInputKind.PointerUp"/> is
/// for.</summary>
public enum UiPointerButton
{
    /// <summary>The primary (usually left) mouse button, a finger, or a pen tip. Only this button activates interactive
    /// elements.</summary>
    Primary,

    /// <summary>The secondary (usually right) button, or a pen's barrel button. The host opens no context menu; that is
    /// the app's to draw.</summary>
    Secondary,

    /// <summary>The middle button or wheel click.</summary>
    Middle
}

/// <summary>What kind of device moved or pressed the pointer.</summary>
public enum UiPointerKind
{
    /// <summary>A mouse or trackpad.</summary>
    Mouse,

    /// <summary>A finger on a touch screen.</summary>
    Touch,

    /// <summary>A pen or stylus.</summary>
    Pen
}

/// <summary>One piece of input from a host, delivered on its UI thread.</summary>
/// <remarks>
/// Positions are in logical units (DIPs) from the surface's top-left corner, the same units the layout and
/// <see cref="ElementFrame.HitTest(float, float)"/> use, so hosts never show physical pixels to scenes. Fields that
/// don't apply to a kind keep their defaults.
/// </remarks>
/// <param name="Kind">What happened.</param>
/// <param name="PresentedFrame">The frame on screen when the input arrived, for the app's own hit testing; null
/// before the first frame.</param>
/// <param name="ElementPath">The path of the topmost interactive element (one with
/// <see cref="ElementOptions.Interaction"/>) under the pointer, or null when there is none or the kind has no
/// position.</param>
/// <param name="Key">The key for <see cref="UiInputKind.KeyDown"/> and <see cref="UiInputKind.KeyUp"/>; null
/// otherwise.</param>
/// <param name="X">Pointer x in DIPs; -1 for kinds with no position. May be negative or past the surface's width while
/// the pointer is captured.</param>
/// <param name="Y">Pointer y in DIPs; -1 for kinds with no position.</param>
/// <param name="TimeSeconds">Seconds since the host started, on the same clock as its animation hooks.</param>
/// <param name="IsRepeat">True for a <see cref="UiInputKind.KeyDown"/> that repeats while the key is held, and for
/// every <see cref="UiInputKind.Pinch"/> of a gesture after its first.</param>
/// <param name="Shift">Whether Shift was held.</param>
/// <param name="Control">Whether Ctrl was held.</param>
/// <param name="Alt">Whether Alt (Option) was held. Ctrl and Alt together may be AltGr typing text, not a
/// shortcut.</param>
/// <param name="Meta">Whether the Windows key or Command was held. Mac shortcuts use this where Windows uses
/// Ctrl; which one a shortcut listens for is the app's choice.</param>
/// <param name="Text">The typed or pasted text for <see cref="UiInputKind.Text"/>; null otherwise.</param>
/// <param name="WheelDelta">Wheel movement for <see cref="UiInputKind.PointerWheel"/> in Windows units: 120 per
/// notch, less for smooth scrolling. Positive is away from the user (up), or right when
/// <see cref="HorizontalWheel"/> is true.</param>
/// <param name="HorizontalWheel">True when <see cref="WheelDelta"/> is horizontal.</param>
/// <param name="Button">Which button a <see cref="UiInputKind.PointerDown"/> or <see cref="UiInputKind.PointerUp"/>
/// is for.</param>
/// <param name="PointerKind">What kind of device the pointer input came from.</param>
/// <param name="Scale">For <see cref="UiInputKind.Pinch"/>, how much the distance between the fingers changed since
/// the last pinch event; 1 otherwise.</param>
/// <param name="PointerId">Which pointer a pointer event is for, as the platform numbers them: each finger on a touch
/// screen has its own while it is down. 0 when the host does not tell pointers apart. Hosts that send each finger on
/// its own (the browser host with <c>MultiTouch</c>) set it, so an app can follow two hands at once.</param>
public readonly record struct UiInputEvent(
    UiInputKind Kind,
    ElementFrame? PresentedFrame,
    string? ElementPath,
    UiKey? Key,
    float X,
    float Y,
    double TimeSeconds,
    bool IsRepeat = false,
    bool Shift = false,
    bool Control = false,
    bool Alt = false,
    bool Meta = false,
    string? Text = null,
    int WheelDelta = 0,
    bool HorizontalWheel = false,
    UiPointerButton Button = UiPointerButton.Primary,
    UiPointerKind PointerKind = UiPointerKind.Mouse,
    float Scale = 1f,
    int PointerId = 0);
