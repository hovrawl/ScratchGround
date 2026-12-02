using Windows.Win32;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ScratchGround;

/// <summary>
/// Where a field's caret is, in the dock's pixels, and whether it is inside the field's visible area (a caret
/// scrolled out of view, or beyond the clip, must not show).
/// </summary>
internal readonly record struct FieldCaret(int X, int Y, int Height, bool InView);

/// <summary>
/// An editable text field drawn into the dock's surface: a box with text that can be a single line or wrap over
/// several, a selection (click to place the caret, drag to select, double-click a word, triple-click a line,
/// <see cref="SelectAll"/>), and for multi-line text a scroll position (mouse wheel, and scrolling while a drag
/// runs past an edge). It owns its own state and tells its owner when something changed through two callbacks:
/// <c>invalidate</c> (redraw this rectangle of the dock) and <c>caretMoved</c> (reposition the caret). Which field
/// has the keyboard is the owner's decision; the field only draws itself focused or not.
/// </summary>
/// <remarks>
/// Hit-testing, the selection band, the caret, and the text all come from the one cached DirectWrite layout in
/// <see cref="TextService"/>, so what is clicked is what is shown. The caret itself is not drawn here: the owner
/// shows it as a separate visual at <see cref="GetCaret"/>. TextBuffer owns edits and grapheme boundaries;
/// this class refreshes the layout and keeps the caret visible after an edit. Not implemented:
/// Page Up/Down, visual bidi navigation, and IME.
/// </remarks>
internal sealed class TextField
{
    private const float Inset = 10;
    private const float VerticalInset = 8;
    private const float ScrollbarGutter = 8;
    private const float ScrollbarWidth = 4;
    private const float WheelLinesPerNotch = 3;
    private const float WheelNotch = 120;
    private const int RedrawMargin = 2;

    private readonly GraphicsDevices devices;
    private readonly TextService text;
    private readonly string name;
    private readonly TextBuffer buffer;
    private readonly Utf16Input input = new();
    private string content => buffer.Text;
    private TextSelectionModel selection => buffer.Selection;
    private readonly TextStyle style;
    private readonly bool multiLine;
    private readonly Action<PixelRect> invalidate;
    private readonly Action caretMoved;
    private readonly ClickCounter clicks = NewClickCounter();
    private readonly ScrollModel scroll = new();
    private readonly ScrollModel horizontalScroll = new();

    private uint dpi = Placement.BaseDpi;
    private PixelRect bounds;
    private TextShape shape = TextShape.SingleLine;
    private float originX;
    private float originY;
    private bool pressed;
    private bool dragging;
    private float? preferredCaretX;
    private bool trailingCaret;

    public TextField(
        GraphicsDevices devices,
        TextService text,
        string name,
        string content,
        TextStyle style,
        bool multiLine,
        Action<PixelRect> invalidate,
        Action caretMoved)
    {
        this.devices = devices;
        this.text = text;
        this.name = name;
        buffer = new TextBuffer(content, multiLine);
        this.style = style;
        this.multiLine = multiLine;
        this.invalidate = invalidate;
        this.caretMoved = caretMoved;
    }

    public PixelRect Bounds => bounds;

    public bool Focused { get; private set; }

    /// <summary>The tallest line's height in logical units: what the caret spans.</summary>
    public float LineHeight { get; private set; }

    /// <summary>A click counter using the system's double-click time and distance.</summary>
    private static ClickCounter NewClickCounter()
    {
        // The system metric is the width of the area (centered on the first click) that counts as the same place.
        int slopX = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXDOUBLECLK) / 2;
        int slopY = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYDOUBLECLK) / 2;
        return new ClickCounter(PInvoke.GetDoubleClickTime() / 1000.0, slopX, slopY);
    }

    private float PixelsPerLogical => (float)dpi / Placement.BaseDpi;

    private float LogicalPerPixel => (float)Placement.BaseDpi / dpi;

    /// <summary>The scroll offset in logical units, on a whole device pixel so scrolled text stays crisp.</summary>
    private float ScrollOffset => PixelSnap.Align(scroll.Offset, PixelsPerLogical);

    private float HorizontalOffset => PixelSnap.Align(horizontalScroll.Offset, PixelsPerLogical);

    /// <summary>
    /// Sets the field's rectangle (in the dock's pixels) and DPI, lays the text out for it, and resets the
    /// selection, scroll position, and any press in progress.
    /// </summary>
    public void Layout(PixelRect rectangle, uint newDpi)
    {
        bounds = rectangle;
        dpi = newDpi;

        float s = LogicalPerPixel;
        float left = bounds.X * s;
        float top = bounds.Y * s;
        float width = bounds.Width * s;
        float height = bounds.Height * s;

        if (multiLine)
        {
            shape = TextShape.WrappedTo(width - 2 * Inset - ScrollbarGutter);
            LineHeight = text.MaxLineHeight(content, style, shape);
            originX = left + Inset;
            originY = top + VerticalInset;
            scroll.Configure(height - 2 * VerticalInset, text.Measure(content, style, shape).Height);
            scroll.ScrollTo(0);
        }
        else
        {
            shape = TextShape.SingleLine;
            LineHeight = text.MaxLineHeight(content, style, shape);
            originX = left + Inset;
            originY = top + (height - LineHeight) / 2;
            scroll.Configure(0, 0);
        }

        RefreshMetrics();
        horizontalScroll.ScrollTo(0);
        selection.Place(0, content.Length);
        clicks.Reset();
        pressed = false;
        dragging = false;
        Focused = false;
        preferredCaretX = null;
        trailingCaret = false;
    }

    public bool Contains(int x, int y)
    {
        return HitTesting.Contains(bounds, x, y);
    }

    // ---- Focus and state ----

    /// <summary>Draws the field focused or not (the owner decides which field has the keyboard).</summary>
    public void SetFocused(bool focused)
    {
        if (Focused == focused)
        {
            return;
        }

        input.Reset();
        Focused = focused;
        invalidate(bounds.Inflate(RedrawMargin));
    }

    /// <summary>Forgets a press in progress and the click sequence, for example when the dock goes away or another target is clicked.</summary>
    public void ClearInteraction()
    {
        pressed = false;
        dragging = false;
        clicks.Reset();
        input.Reset();
    }

    public void SelectAll()
    {
        preferredCaretX = null;
        trailingCaret = false;
        selection.SelectAll(content.Length);
        Changed(ensureCaretVisible: false);
    }

    // ---- Editing ----

    /// <summary>Command keys are separate from WM_CHAR, which supplies translated text, not virtual keys.</summary>
    public bool KeyDown(int virtualKey, bool control, bool shift)
    {
        bool edited = false;

        if (control)
        {
            switch ((VIRTUAL_KEY)virtualKey)
            {
                case VIRTUAL_KEY.VK_A:
                    input.Reset();
                    clicks.Reset();
                    SelectAll();
                    return true;
                case VIRTUAL_KEY.VK_C:
                    input.Reset();
                    clicks.Reset();
                    if (selection.HasSelection)
                    {
                        ClipboardText.TryWrite(buffer.SelectedText);
                    }
                    return true;
                case VIRTUAL_KEY.VK_X:
                    // A busy clipboard must not make Cut lose the selected text.
                    if (selection.HasSelection && ClipboardText.TryWrite(buffer.SelectedText))
                    {
                        edited = buffer.Delete();
                    }
                    break;
                case VIRTUAL_KEY.VK_V:
                    string? pasted = ClipboardText.Read();
                    if (pasted is not null)
                    {
                        edited = buffer.Insert(pasted);
                    }
                    break;
                case VIRTUAL_KEY.VK_Z:
                    edited = shift ? buffer.Redo() : buffer.Undo();
                    break;
                case VIRTUAL_KEY.VK_Y:
                    edited = buffer.Redo();
                    break;
                case VIRTUAL_KEY.VK_LEFT:
                case VIRTUAL_KEY.VK_RIGHT:
                    buffer.MoveWord(virtualKey == (int)VIRTUAL_KEY.VK_RIGHT, shift);
                    break;
                case VIRTUAL_KEY.VK_HOME:
                case VIRTUAL_KEY.VK_END:
                    buffer.MoveLineBoundary(virtualKey == (int)VIRTUAL_KEY.VK_END, shift, document: true);
                    break;
                default:
                    return false;
            }
        }
        else
        {
            switch ((VIRTUAL_KEY)virtualKey)
            {
                case VIRTUAL_KEY.VK_LEFT:
                case VIRTUAL_KEY.VK_RIGHT:
                    buffer.MoveHorizontal(virtualKey == (int)VIRTUAL_KEY.VK_RIGHT, shift);
                    break;
                case VIRTUAL_KEY.VK_UP:
                case VIRTUAL_KEY.VK_DOWN:
                    if (multiLine)
                    {
                        CaretPosition current = text.CaretAt(content, style, shape, selection.Caret, trailingCaret);
                        preferredCaretX ??= current.X;
                        var next = text.VerticalCaretIndex(content, style, shape, selection.Caret, trailingCaret,
                            virtualKey == (int)VIRTUAL_KEY.VK_DOWN, preferredCaretX.Value);
                        buffer.MoveTo(next.Index, shift);
                        trailingCaret = next.Trailing && selection.Caret == next.Index;
                    }
                    break;
                case VIRTUAL_KEY.VK_HOME:
                case VIRTUAL_KEY.VK_END:
                    buffer.MoveLineBoundary(virtualKey == (int)VIRTUAL_KEY.VK_END, shift);
                    break;
                case VIRTUAL_KEY.VK_BACK:
                    edited = buffer.Backspace();
                    break;
                case VIRTUAL_KEY.VK_DELETE:
                    edited = buffer.Delete();
                    break;
                default:
                    return false;
            }
        }

        input.Reset();
        clicks.Reset();
        if (virtualKey != (int)VIRTUAL_KEY.VK_UP && virtualKey != (int)VIRTUAL_KEY.VK_DOWN)
        {
            preferredCaretX = null;
            trailingCaret = false;
        }
        if (edited)
        {
            RefreshMetrics();
        }

        Changed(ensureCaretVisible: true);
        return true;
    }

    public bool Character(char value)
    {
        string? typed = input.Push(value);
        if (typed is null)
        {
            return false;
        }

        // Backspace is already a command; Escape, Tab, and Ctrl shortcuts must not insert controls.
        // Enter inserts only in the multi-line field. WM_CHAR represents Enter as CR.
        if (value is '\r' or '\n')
        {
            if (!multiLine)
            {
                return false;
            }
            typed = "\n";
        }
        else if (char.IsControl(value))
        {
            return false;
        }

        (int anchor, int caret) = (selection.Anchor, selection.Caret);
        bool edited = buffer.Insert(typed);
        // Replacing a selection with identical text still collapses it, and must erase the highlight.
        if (edited || anchor != selection.Anchor || caret != selection.Caret)
        {
            preferredCaretX = null;
            trailingCaret = false;
            clicks.Reset();
            if (edited)
            {
                RefreshMetrics();
            }
            Changed(ensureCaretVisible: true);
            return true;
        }

        return false;
    }

    private void RefreshMetrics()
    {
        LineHeight = text.MaxLineHeight(content, style, shape);
        if (multiLine)
        {
            scroll.Configure(bounds.Height * LogicalPerPixel - 2 * VerticalInset, text.Measure(content, style, shape).Height);
        }
        else
        {
            originY = bounds.Y * LogicalPerPixel + (bounds.Height * LogicalPerPixel - LineHeight) / 2;
            // Leave a pixel for the caret at the end of the text.
            horizontalScroll.Configure(bounds.Width * LogicalPerPixel - 2 * Inset,
                text.Measure(content, style, shape).Width + 2 * LogicalPerPixel);
        }
    }

    // ---- Pointer ----

    /// <summary>
    /// A press on the field. One click places the caret and starts a drag selection; two select the word under
    /// the pointer; three select the line (the paragraph between line breaks).
    /// </summary>
    public void Press(int x, int y, double now)
    {
        input.Reset();
        preferredCaretX = null;
        trailingCaret = false;
        int count = clicks.Register(now, x, y);
        (float tx, float ty) = TextPoint(x, y);

        pressed = true;
        dragging = false;

        switch (count)
        {
            case 1:
            {
                var hit = text.HitTest(content, style, shape, tx, ty);
                selection.Place(hit.Index, content.Length);
                trailingCaret = hit.Trailing;
                dragging = true;
                break;
            }

            case 2:
            {
                int character = text.CharacterAt(content, style, shape, tx, ty);
                (int start, int length) = WordSelection.WordAt(content, character);
                SelectRange(start, length);
                Console.WriteLine($"Dock: {name}: word selected: \"{content.Substring(start, length)}\".");
                break;
            }

            default:
            {
                int character = text.CharacterAt(content, style, shape, tx, ty);
                (int start, int length) = LineSelection.LineAt(content, character);
                SelectRange(start, length);
                Console.WriteLine($"Dock: {name}: line selected.");
                break;
            }
        }

        Changed(ensureCaretVisible: true);
    }

    /// <summary>The pointer moved while the button is held. Extends the selection; a multi-line field also scrolls when the pointer is above or below it.</summary>
    public void Drag(int x, int y)
    {
        if (!dragging)
        {
            return;
        }

        bool scrolled = false;

        if (multiLine)
        {
            float top = bounds.Y * LogicalPerPixel + VerticalInset;
            float bottom = bounds.Bottom * LogicalPerPixel - VerticalInset;
            float pointer = y * LogicalPerPixel;

            // A step per move event, so scrolling needs the pointer to keep moving. A timer could scroll while
            // it is still, but that is not worth the wakeups here.
            if (pointer < top)
            {
                scrolled = scroll.ScrollBy(-LineHeight / 2);
            }
            else if (pointer > bottom)
            {
                scrolled = scroll.ScrollBy(LineHeight / 2);
            }
        }

        (float tx, float ty) = TextPoint(x, y);
        int before = selection.Caret;
        bool wasTrailing = trailingCaret;
        var hit = text.HitTest(content, style, shape, tx, ty);
        selection.ExtendTo(hit.Index, content.Length);
        trailingCaret = hit.Trailing;

        if (selection.Caret != before || wasTrailing != trailingCaret || scrolled)
        {
            Changed(ensureCaretVisible: !scrolled);
        }
    }

    public void Release()
    {
        pressed = false;
        dragging = false;
    }

    /// <summary>True from a press on the field until its release, so the owner knows the field owns the pointer.</summary>
    public bool Pressed => pressed;

    /// <summary>The mouse wheel turned over the field (positive away from the user). Only a multi-line field scrolls.</summary>
    public void Wheel(int delta)
    {
        if (!multiLine || !scroll.CanScroll)
        {
            return;
        }

        if (scroll.ScrollBy(-delta / WheelNotch * WheelLinesPerNotch * LineHeight))
        {
            invalidate(bounds.Inflate(RedrawMargin));
            caretMoved();
        }
    }

    // ---- Caret ----

    /// <summary>
    /// Where the caret goes, in the dock's pixels: its x, the top and height of its line, and whether it is
    /// inside the visible area of the field.
    /// </summary>
    public FieldCaret GetCaret(int caretWidthPixels)
    {
        CaretPosition position = text.CaretAt(content, style, shape, selection.Caret, trailingCaret);

        float ppl = PixelsPerLogical;
        float s = LogicalPerPixel;
        float x = originX - HorizontalOffset + position.X;
        float y = originY - ScrollOffset + position.Y;

        float clipLeft = bounds.X * s + 2;
        float clipTop = bounds.Y * s + 2;
        float clipRight = bounds.Right * s - 2 - (multiLine ? ScrollbarGutter : 0);
        float clipBottom = bounds.Bottom * s - 2;

        bool inView = x >= clipLeft
            && x <= clipRight
            && y >= clipTop - 0.5f
            && y + position.Height <= clipBottom + 0.5f;

        return new FieldCaret(
            (int)MathF.Round(x * ppl - caretWidthPixels / 2f),
            (int)MathF.Round(y * ppl),
            Placement.ToPhysical(position.Height, dpi),
            inView);
    }

    // ---- Drawing ----

    /// <summary>
    /// Draws the field: a border that lights up with focus, the selection behind the text, the text, and (for
    /// scrollable text) a scroll thumb. Everything is clipped to the field. Call only from a draw callback.
    /// </summary>
    public void Draw()
    {
        float s = LogicalPerPixel;
        float left = bounds.X * s;
        float top = bounds.Y * s;
        float right = bounds.Right * s;
        float bottom = bounds.Bottom * s;

        D2D1_COLOR_F border = Focused
            ? new D2D1_COLOR_F { r = 0.45f, g = 0.72f, b = 1.00f, a = 1 }
            : new D2D1_COLOR_F { r = 0.28f, g = 0.31f, b = 0.38f, a = 1 };

        devices.FillRoundedRectangle(left, top, right, bottom, 8, border);
        devices.FillRoundedRectangle(
            left + 1.5f,
            top + 1.5f,
            right - 1.5f,
            bottom - 1.5f,
            6.5f,
            new D2D1_COLOR_F { r = 0.06f, g = 0.07f, b = 0.10f, a = 1 });

        float textTop = originY - ScrollOffset;
        devices.PushClip(left + 2, top + 2, right - 2, bottom - 2);

        if (selection.HasSelection)
        {
            var highlight = new D2D1_COLOR_F { r = 0.25f, g = 0.50f, b = 0.90f, a = Focused ? 0.65f : 0.35f };

            // The horizontal extent comes from the characters; the vertical extent is the whole line's, so the band
            // does not step up and down with the fonts of its runs.
            foreach (TextRect rect in text.RangeRects(content, style, shape, selection.Start, selection.Length))
            {
                devices.FillRoundedRectangle(
                    originX - HorizontalOffset + rect.Left,
                    textTop + rect.Top,
                    originX - HorizontalOffset + rect.Left + rect.Width,
                    textTop + rect.Top + rect.Height,
                    2,
                    highlight);
            }
        }

        text.DrawText(
            content,
            style,
            shape,
            originX - HorizontalOffset,
            textTop,
            new D2D1_COLOR_F { r = 0.92f, g = 0.94f, b = 0.97f, a = 1 });

        devices.PopClip();

        DrawScrollThumb(right, top, bottom);
    }

    private void DrawScrollThumb(float right, float top, float bottom)
    {
        float trackTop = top + 6;
        float trackHeight = bottom - top - 12;

        if (!multiLine || scroll.Thumb(trackHeight, 14) is not (float thumbTop, float thumbHeight))
        {
            return;
        }

        float x = right - 6 - ScrollbarWidth;

        devices.FillRoundedRectangle(
            x,
            trackTop + thumbTop,
            x + ScrollbarWidth,
            trackTop + thumbTop + thumbHeight,
            ScrollbarWidth / 2,
            new D2D1_COLOR_F { r = 0.60f, g = 0.66f, b = 0.76f, a = Focused ? 0.75f : 0.45f });
    }

    // ---- Helpers ----

    /// <summary>A pointer position (in the dock's pixels) relative to the text's origin, as the layout sees it: scrolled.</summary>
    private (float X, float Y) TextPoint(int x, int y)
    {
        float s = LogicalPerPixel;
        return (x * s - originX + HorizontalOffset, y * s - (originY - ScrollOffset));
    }

    private void SelectRange(int start, int length)
    {
        selection.Place(start, content.Length);
        selection.ExtendTo(start + length, content.Length);
    }

    /// <summary>Scrolls to keep the caret in view if asked, then redraws the field and repositions the caret.</summary>
    private void Changed(bool ensureCaretVisible)
    {
        if (ensureCaretVisible)
        {
            CaretPosition position = text.CaretAt(content, style, shape, selection.Caret, trailingCaret);
            if (multiLine)
            {
                scroll.EnsureVisible(position.Y, position.Y + position.Height);
            }
            else
            {
                horizontalScroll.EnsureVisible(position.X, position.X + 2 * LogicalPerPixel);
            }
        }

        invalidate(bounds.Inflate(RedrawMargin));
        caretMoved();
    }
}
