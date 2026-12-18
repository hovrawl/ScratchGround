namespace ScratchGround;

public enum TextEditorKey
{
    A,
    C,
    X,
    V,
    Z,
    Y,
    Left,
    Right,
    Up,
    Down,
    Home,
    End,
    Backspace,
    Delete
}

/// <summary>Visual defaults for the editable-text drawing command; all dimensions are logical units.</summary>
public sealed record TextEditorAppearance(
    DrawColor TextColor,
    DrawColor BackgroundColor,
    DrawColor BorderColor,
    DrawColor FocusBorderColor,
    DrawColor SelectionColor,
    DrawColor CaretColor,
    float CornerRadius = 8,
    float BorderWidth = 1,
    float HorizontalInset = 10,
    float VerticalInset = 8,
    float ScrollbarGutter = 8,
    float ScrollbarWidth = 4)
{
    public DrawColor ScrollbarColor { get; init; } = new(0.60f, 0.66f, 0.76f, 0.65f);

    public static TextEditorAppearance Default { get; } = new(
        new(0.92f, 0.94f, 0.97f),
        new(0.06f, 0.07f, 0.10f),
        new(0.28f, 0.31f, 0.38f),
        new(0.45f, 0.72f, 1.00f),
        new(0.25f, 0.50f, 0.90f, 0.65f),
        new(0.92f, 0.94f, 0.97f));
}

/// <summary>An immutable render snapshot of editor state, safe to retain for one description/frame.</summary>
public sealed record TextEditorSnapshot(
    string Text,
    TextStyle Style,
    bool MultiLine,
    int SelectionStart,
    int SelectionLength,
    int CaretIndex,
    bool CaretTrailing,
    bool Focused,
    bool CaretVisible,
    float HorizontalScroll,
    float VerticalScroll,
    TextEditorAppearance Appearance);

/// <summary>Renderer-neutral editing mechanics for one application-owned editable field.</summary>
/// <remarks>
/// Keep an instance across description rebuilds. The application chooses focus and routes input, places
/// <see cref="Snapshot"/> in <see cref="ElementOptions.EditableText"/>, and updates bounds from the element's
/// presented frame before geometry-dependent input. A backend-provided text layout keeps shaping, pointer,
/// keyboard, selection, and drawing on the same text metrics; this type does not own native input resources.
/// </remarks>
public sealed class TextEditor
{
    private const float WheelLinesPerNotch = 3;
    private const float WheelNotch = 120;
    private readonly TextBuffer buffer;
    private readonly Utf16Input utf16Input = new();
    private readonly ClickCounter clickCounter = new(0.5, 4, 4);
    private readonly ScrollModel verticalScroll = new();
    private readonly ScrollModel horizontalScroll = new();
    private DrawRect bounds;
    private TextShape shape = TextShape.SingleLine;
    private float originX;
    private float originY;
    private float lineHeight;
    private float? preferredCaretX;
    private bool caretTrailing;
    private bool pressed;
    private bool dragging;

    /// <summary>Creates persistent managed state for one single-line or multi-line field.</summary>
    public TextEditor(string text, TextStyle style, bool multiLine = false, TextEditorAppearance? appearance = null)
    {
        Style = style;
        MultiLine = multiLine;
        Appearance = appearance ?? TextEditorAppearance.Default;
        ValidateAppearance(Appearance);
        buffer = new TextBuffer(text, multiLine);
    }

    public string Text => buffer.Text;
    public TextStyle Style { get; }
    public bool MultiLine { get; }
    public TextEditorAppearance Appearance { get; }
    public bool Focused { get; private set; }
    public int SelectionStart => buffer.Selection.Start;
    public int SelectionLength => buffer.Selection.Length;
    public int CaretIndex => buffer.Selection.Caret;
    public bool HasSelection => buffer.Selection.HasSelection;
    public bool CanUndo => buffer.CanUndo;
    public bool CanRedo => buffer.CanRedo;
    public float VerticalScrollOffset => verticalScroll.Offset;
    public float HorizontalScrollOffset => horizontalScroll.Offset;
    public float LineHeight => lineHeight;

    /// <summary>Updates the viewport in DIPs and recomputes wrapping/scroll limits without losing edit state.</summary>
    public void SetBounds(DrawRect rectangle, ITextEditorLayout layout)
    {
        ValidateBounds(rectangle);
        ArgumentNullException.ThrowIfNull(layout);
        bounds = rectangle;
        float textWidth = Math.Max(1, bounds.Width - 2 * Appearance.HorizontalInset -
                                      (MultiLine ? Appearance.ScrollbarGutter : 0));
        shape = MultiLine ? TextShape.WrappedTo(textWidth) : TextShape.SingleLine;
        lineHeight = layout.MaxLineHeight(Text, Style, shape);
        originX = bounds.X + Appearance.HorizontalInset;
        originY = MultiLine
            ? bounds.Y + Appearance.VerticalInset
            : bounds.Y + (bounds.Height - lineHeight) / 2;
        TextSize measured = layout.Measure(Text, Style, shape);
        if (MultiLine)
        {
            verticalScroll.Configure(Math.Max(0, bounds.Height - 2 * Appearance.VerticalInset), measured.Height);
        }
        else
        {
            horizontalScroll.Configure(Math.Max(0, bounds.Width - 2 * Appearance.HorizontalInset),
                measured.Width + 2);
        }

        EnsureCaretVisible(layout);
    }

    /// <summary>Application-owned focus changes reset incomplete UTF-16 input and pointer gestures.</summary>
    public void SetFocused(bool focused)
    {
        if (Focused == focused)
        {
            return;
        }

        Focused = focused;
        utf16Input.Reset();
        pressed = false;
        dragging = false;
        clickCounter.Reset();
    }

    public void ClearInteraction()
    {
        pressed = false;
        dragging = false;
        clickCounter.Reset();
        utf16Input.Reset();
    }

    public void SelectAll()
    {
        preferredCaretX = null;
        caretTrailing = false;
        buffer.Selection.SelectAll(Text.Length);
    }

    /// <summary>Handles command keys; Escape and Tab intentionally remain with the application's focus policy.</summary>
    public bool KeyDown(TextEditorKey key, bool control, bool shift, ITextEditorLayout layout,
        ITextClipboard? clipboard = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        bool edited = false;
        if (control)
        {
            switch (key)
            {
                case TextEditorKey.A:
                    utf16Input.Reset();
                    clickCounter.Reset();
                    SelectAll();
                    return true;
                case TextEditorKey.C:
                    utf16Input.Reset();
                    clickCounter.Reset();
                    if (HasSelection)
                    {
                        clipboard?.TryWriteText(buffer.SelectedText);
                    }

                    return true;
                case TextEditorKey.X:
                    if (HasSelection && clipboard?.TryWriteText(buffer.SelectedText) == true)
                    {
                        edited = buffer.Delete();
                    }

                    break;
                case TextEditorKey.V:
                    string? pasted = clipboard?.ReadText();
                    if (pasted is not null)
                    {
                        edited = buffer.Insert(pasted);
                    }

                    break;
                case TextEditorKey.Z:
                    edited = shift ? buffer.Redo() : buffer.Undo();
                    break;
                case TextEditorKey.Y:
                    edited = buffer.Redo();
                    break;
                case TextEditorKey.Left:
                case TextEditorKey.Right:
                    buffer.MoveWord(key == TextEditorKey.Right, shift);
                    break;
                case TextEditorKey.Home:
                case TextEditorKey.End:
                    buffer.MoveLineBoundary(key == TextEditorKey.End, shift, document: true);
                    break;
                case TextEditorKey.Backspace:
                case TextEditorKey.Delete:
                    edited = buffer.DeleteWord(forward: key == TextEditorKey.Delete);
                    break;
                default:
                    return false;
            }
        }
        else
        {
            switch (key)
            {
                case TextEditorKey.Left:
                case TextEditorKey.Right:
                    buffer.MoveHorizontal(key == TextEditorKey.Right, shift);
                    break;
                case TextEditorKey.Up:
                case TextEditorKey.Down:
                    if (!MultiLine)
                    {
                        return false;
                    }

                    CaretPosition current = layout.CaretAt(Text, Style, shape, CaretIndex, caretTrailing);
                    preferredCaretX ??= current.X;
                    (int index, bool trailing) = layout.VerticalCaretIndex(
                        Text, Style, shape, CaretIndex, caretTrailing, key == TextEditorKey.Down,
                        preferredCaretX.Value);
                    buffer.MoveTo(index, shift);
                    caretTrailing = trailing && CaretIndex == index;
                    break;
                case TextEditorKey.Home:
                case TextEditorKey.End:
                    buffer.MoveLineBoundary(key == TextEditorKey.End, shift);
                    break;
                case TextEditorKey.Backspace:
                    edited = buffer.Backspace();
                    break;
                case TextEditorKey.Delete:
                    edited = buffer.Delete();
                    break;
                default:
                    return false;
            }
        }

        utf16Input.Reset();
        clickCounter.Reset();
        if (key is not (TextEditorKey.Up or TextEditorKey.Down))
        {
            preferredCaretX = null;
            caretTrailing = false;
        }

        if (edited)
        {
            RefreshMetrics(layout);
        }

        EnsureCaretVisible(layout);
        return true;
    }

    /// <summary>Accepts one WM_CHAR code unit; incomplete surrogate pairs are held until their mate arrives.</summary>
    public bool Character(char value, ITextEditorLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        string? typed = utf16Input.Push(value);
        if (typed is null)
        {
            return false;
        }

        if (value is '\r' or '\n')
        {
            if (!MultiLine)
            {
                return false;
            }

            typed = "\n";
        }
        else if (char.IsControl(value))
        {
            return false;
        }

        (int anchor, int caret) = (buffer.Selection.Anchor, buffer.Selection.Caret);
        bool edited = buffer.Insert(typed);
        bool selectionChanged = anchor != buffer.Selection.Anchor || caret != buffer.Selection.Caret;
        if (!edited && !selectionChanged)
        {
            return false;
        }

        preferredCaretX = null;
        caretTrailing = false;
        clickCounter.Reset();
        if (edited)
        {
            RefreshMetrics(layout);
        }

        EnsureCaretVisible(layout);
        return true;
    }

    /// <summary>Starts a caret placement, drag selection, word selection, or line selection.</summary>
    public void PointerDown(float x, float y, double nowSeconds, ITextEditorLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        utf16Input.Reset();
        preferredCaretX = null;
        caretTrailing = false;
        int count = clickCounter.Register(nowSeconds, (int)MathF.Round(x), (int)MathF.Round(y));
        (float textX, float textY) = TextPoint(x, y);
        pressed = true;
        dragging = false;

        if (count == 1)
        {
            (int index, bool trailing) = layout.HitTest(Text, Style, shape, textX, textY);
            buffer.Selection.Place(index, Text.Length);
            caretTrailing = trailing;
            dragging = true;
        }
        else
        {
            int character = layout.CharacterAt(Text, Style, shape, textX, textY);
            (int start, int length) = count == 2
                ? WordSelection.WordAt(Text, character)
                : LineSelection.LineAt(Text, character);
            buffer.Selection.Place(start, Text.Length);
            buffer.Selection.ExtendTo(start + length, Text.Length);
        }

        EnsureCaretVisible(layout);
    }

    public bool PointerMove(float x, float y, ITextEditorLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (!pressed || !dragging)
        {
            return false;
        }

        if (MultiLine)
        {
            float edge = Math.Max(2, lineHeight / 2);
            if (y < bounds.Y + edge)
            {
                verticalScroll.ScrollBy(-lineHeight);
            }
            else if (y > bounds.Bottom - edge)
            {
                verticalScroll.ScrollBy(lineHeight);
            }
        }

        (float textX, float textY) = TextPoint(x, y);
        (int index, bool trailing) = layout.HitTest(Text, Style, shape, textX, textY);
        int previous = CaretIndex;
        bool previousTrailing = caretTrailing;
        buffer.Selection.ExtendTo(index, Text.Length);
        caretTrailing = trailing && CaretIndex == index;
        return previous != CaretIndex || previousTrailing != caretTrailing;
    }

    public void PointerUp()
    {
        pressed = false;
        dragging = false;
    }

    /// <summary>Scrolls a multi-line editor by three displayed rows per wheel notch.</summary>
    public bool Scroll(int wheelDelta)
    {
        if (!MultiLine || wheelDelta == 0)
        {
            return false;
        }

        return verticalScroll.ScrollBy(-wheelDelta / WheelNotch * WheelLinesPerNotch * Math.Max(1, lineHeight));
    }

    /// <summary>Captures the current render state; rebuild this snapshot when editor presentation changes.</summary>
    public TextEditorSnapshot Snapshot(bool caretVisible) => new(
        Text,
        Style,
        MultiLine,
        SelectionStart,
        SelectionLength,
        CaretIndex,
        caretTrailing,
        Focused,
        Focused && caretVisible,
        horizontalScroll.Offset,
        verticalScroll.Offset,
        Appearance);

    private (float X, float Y) TextPoint(float x, float y)
    {
        float textOriginY = originY - verticalScroll.Offset;
        return (x - originX + horizontalScroll.Offset, y - textOriginY);
    }

    private void RefreshMetrics(ITextEditorLayout layout)
    {
        lineHeight = layout.MaxLineHeight(Text, Style, shape);
        TextSize measured = layout.Measure(Text, Style, shape);
        if (MultiLine)
        {
            verticalScroll.Configure(Math.Max(0, bounds.Height - 2 * Appearance.VerticalInset), measured.Height);
        }
        else
        {
            horizontalScroll.Configure(Math.Max(0, bounds.Width - 2 * Appearance.HorizontalInset), measured.Width + 2);
            originY = bounds.Y + (bounds.Height - lineHeight) / 2;
        }
    }

    private void EnsureCaretVisible(ITextEditorLayout layout)
    {
        CaretPosition position = layout.CaretAt(Text, Style, shape, CaretIndex, caretTrailing);
        if (MultiLine)
        {
            verticalScroll.EnsureVisible(position.Y, position.Y + position.Height);
        }
        else
        {
            horizontalScroll.EnsureVisible(position.X, position.X + 2);
        }
    }

    private static void ValidateAppearance(TextEditorAppearance appearance)
    {
        if (!float.IsFinite(appearance.CornerRadius) || appearance.CornerRadius < 0 ||
            !float.IsFinite(appearance.BorderWidth) || appearance.BorderWidth < 0 ||
            !float.IsFinite(appearance.HorizontalInset) || appearance.HorizontalInset < 0 ||
            !float.IsFinite(appearance.VerticalInset) || appearance.VerticalInset < 0 ||
            !float.IsFinite(appearance.ScrollbarGutter) || appearance.ScrollbarGutter < 0 ||
            !float.IsFinite(appearance.ScrollbarWidth) || appearance.ScrollbarWidth < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(appearance),
                "Editor dimensions must be finite and non-negative.");
        }
    }

    private static void ValidateBounds(DrawRect bounds)
    {
        if (!float.IsFinite(bounds.X) || !float.IsFinite(bounds.Y) || !float.IsFinite(bounds.Width) ||
            !float.IsFinite(bounds.Height) || bounds.Width <= 0 || bounds.Height <= 0 ||
            !float.IsFinite(bounds.Right) || !float.IsFinite(bounds.Bottom))
        {
            throw new ArgumentOutOfRangeException(nameof(bounds),
                "Editor bounds must be finite with positive dimensions.");
        }
    }
}