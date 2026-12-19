namespace ScratchGround;

/// <summary>
/// The keys <see cref="TextEditor.KeyDown"/> handles. Map your platform's key codes to these; letters and other
/// typed text go to <see cref="TextEditor.Character"/> instead.
/// </summary>
public enum TextEditorKey
{
    /// <summary>With Control: select all.</summary>
    A,
    /// <summary>With Control: copy the selection to the clipboard.</summary>
    C,
    /// <summary>With Control: cut the selection, deleting it only when the clipboard write succeeds.</summary>
    X,
    /// <summary>With Control: paste from the clipboard.</summary>
    V,
    /// <summary>With Control: undo; with Control and Shift: redo.</summary>
    Z,
    /// <summary>With Control: redo.</summary>
    Y,
    /// <summary>Move the caret one character left; with Control, one word. Shift extends the selection.</summary>
    Left,
    /// <summary>Move the caret one character right; with Control, one word. Shift extends the selection.</summary>
    Right,
    /// <summary>Move the caret one displayed row up. Multi-line editors only; not handled with Control.</summary>
    Up,
    /// <summary>Move the caret one displayed row down. Multi-line editors only; not handled with Control.</summary>
    Down,
    /// <summary>Move to the start of the line; with Control, the start of the text. Shift extends the selection.</summary>
    Home,
    /// <summary>Move to the end of the line; with Control, the end of the text. Shift extends the selection.</summary>
    End,
    /// <summary>Delete the selection, or the character before the caret; with Control, back to the previous word.</summary>
    Backspace,
    /// <summary>Delete the selection, or the character after the caret; with Control, to the next word.</summary>
    Delete
}

/// <summary>Visual defaults for the editable-text drawing command; all dimensions are logical units.</summary>
/// <remarks>
/// Every dimension must be finite and 0 or more, or the <see cref="TextEditor"/> constructor throws
/// <see cref="ArgumentOutOfRangeException"/>. Start from <see cref="Default"/> and change what you need with
/// <c>with</c>.
/// </remarks>
/// <param name="TextColor">The text colour.</param>
/// <param name="BackgroundColor">The fill behind the text.</param>
/// <param name="BorderColor">The border colour while the editor is not focused.</param>
/// <param name="FocusBorderColor">The border colour while the editor is focused.</param>
/// <param name="SelectionColor">The fill behind selected text.</param>
/// <param name="CaretColor">The caret colour.</param>
/// <param name="CornerRadius">Corner radius of the background and border, in logical units (DIPs).</param>
/// <param name="BorderWidth">Border thickness, drawn inside the editor's bounds, in logical units (DIPs).</param>
/// <param name="HorizontalInset">Space between the left and right edges and the text, in logical units (DIPs).</param>
/// <param name="VerticalInset">
/// Space between the top and bottom edges and the text of a multi-line editor, in logical units (DIPs). Single-line
/// text is centred vertically instead.
/// </param>
/// <param name="ScrollbarGutter">Width kept free at the right of a multi-line editor for the scroll thumb, in logical units (DIPs).</param>
/// <param name="ScrollbarWidth">Width of the scroll thumb, in logical units (DIPs).</param>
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
    /// <summary>The scroll thumb's colour.</summary>
    public DrawColor ScrollbarColor { get; init; } = new(0.60f, 0.66f, 0.76f, 0.65f);

    /// <summary>A dark theme: light text on a near-black background with a blue focus border and selection.</summary>
    public static TextEditorAppearance Default { get; } = new(
        new(0.92f, 0.94f, 0.97f),
        new(0.06f, 0.07f, 0.10f),
        new(0.28f, 0.31f, 0.38f),
        new(0.45f, 0.72f, 1.00f),
        new(0.25f, 0.50f, 0.90f, 0.65f),
        new(0.92f, 0.94f, 0.97f));
}

/// <summary>An immutable render snapshot of editor state, safe to retain for one description/frame.</summary>
/// <remarks>Get one from <see cref="TextEditor.Snapshot(bool)"/> and put it in <see cref="ElementOptions.EditableText"/>.</remarks>
/// <param name="Text">The editor's text.</param>
/// <param name="Style">The text style.</param>
/// <param name="MultiLine">Whether the text wraps over lines.</param>
/// <param name="SelectionStart">The first selected UTF-16 index.</param>
/// <param name="SelectionLength">The number of selected UTF-16 chars; 0 for none.</param>
/// <param name="CaretIndex">The caret's UTF-16 index.</param>
/// <param name="CaretTrailing">Whether the caret sits at the end of a wrapped row rather than the start of the next.</param>
/// <param name="Focused">Whether the editor has focus, which picks the border colour.</param>
/// <param name="CaretVisible">Whether to draw the caret now.</param>
/// <param name="HorizontalScroll">How far a single-line editor is scrolled, in logical units (DIPs).</param>
/// <param name="VerticalScroll">How far a multi-line editor is scrolled, in logical units (DIPs).</param>
/// <param name="Appearance">Colours and dimensions.</param>
/// <param name="Runs">
/// Colour and background runs to draw over the text, or null for none. <see cref="TextEditor.Snapshot(bool)"/> fills
/// it from <see cref="TextEditor.Atoms"/>.
/// </param>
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
    TextEditorAppearance Appearance,
    TextRuns? Runs = null);

/// <summary>Renderer-neutral editing mechanics for one application-owned editable field.</summary>
/// <remarks>
/// <para>
/// Use one instance per editable field and keep it across description rebuilds: it holds the text, selection, undo
/// history and scroll position. The app owns focus and input: it decides which editor has focus
/// (<see cref="SetFocused"/>) and passes that editor its pointer, wheel, key and character events. Nothing reaches
/// an editor by itself.
/// </para>
/// <para>
/// After each layout, call <see cref="SetBounds"/> with the element's arranged bounds and the same
/// <see cref="ITextEditorLayout"/> used for drawing, before passing pointer input or taking a snapshot; stale bounds
/// put clicks and scrolling in the wrong place. Put <see cref="Snapshot(bool)"/> into
/// <see cref="ElementOptions.EditableText"/> of an element with an <see cref="ElementOptions.Interaction"/>, so
/// pointer events name it. Coordinates are logical units (DIPs) in the frame's space; convert client pixels with
/// <c>pixels * 96f / dpi</c>.
/// </para>
/// <para>
/// Atoms: set <see cref="Atoms"/> to mark ranges of the text that edit as one piece, such as a pasted-text pill
/// or a mention. The caret never stops inside one, Backspace and Delete remove it whole, and a selection that cuts
/// into one grows to cover it. Each atom's colour and background are drawn. What makes a range an atom is up to the
/// app; the editor only asks for the ranges. <see cref="PasteTransform"/> lets the app rewrite pasted text first,
/// and <see cref="Select"/> with <see cref="Insert"/> lets it change the text in code, as one undoable edit.
/// </para>
/// <para>
/// Not implemented: IME composition (input methods for Chinese, Japanese, Korean and others) and accessibility
/// (screen readers and UI Automation). Tab and Escape, and Enter in a single-line editor, are left to the app. The
/// <see cref="Style"/> is not checked here; an invalid one throws when it is measured or drawn (rule SGUI007).
/// Use it on the UI thread only.
/// </para>
/// </remarks>
/// <example>
/// Routing input in a <see cref="WindowsUiWindow"/> (the Dock example app does the same for several editors):
/// <code>
/// readonly TextEditor note = new("Hello", new TextStyle("Segoe UI", 14), multiLine: true);
/// readonly CaretBlinkModel blink = new();
/// readonly ITextClipboard clipboard = new WindowsTextClipboard();
/// ITextEditorLayout layout = null!; // in Describe: layout = (ITextEditorLayout)measurer;
///
/// // In Describe:
/// using (ui.OpenElement("note", new ElementOptions
/// {
///     Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fixed(120) },
///     EditableText = note.Snapshot(blink.Visible),
///     Interaction = new ElementInteraction("edit-note")
/// }))
/// {
/// }
///
/// protected override bool IsTextEditorFocused() => note.Focused; // turns on CaretBlink events
///
/// protected override bool OnInput(WindowsUiInputEvent input)
/// {
///     if (input.PresentedFrame?.Elements.FirstOrDefault(e => e.Id == "note") is not { } element)
///         return false;
///     note.SetBounds(element.Bounds, layout);
///     float x = input.ClientX * 96f / input.Dpi, y = input.ClientY * 96f / input.Dpi;
///
///     if (input.Kind == WindowsUiInputKind.PointerDown)
///     {
///         note.SetFocused(input.ElementPath == element.Path); // the app decides focus
///         if (note.Focused) { blink.Reset(); note.PointerDown(x, y, input.TimeSeconds, layout); }
///         return true;
///     }
///
///     if (!note.Focused) return false;
///     switch (input.Kind)
///     {
///         case WindowsUiInputKind.PointerMoved: return note.PointerMove(x, y, layout);
///         case WindowsUiInputKind.PointerUp: note.PointerUp(); return false;
///         case WindowsUiInputKind.PointerCaptureLost: note.ClearInteraction(); return false;
///         case WindowsUiInputKind.PointerWheel: return note.Scroll(input.WheelDelta);
///         case WindowsUiInputKind.CaretBlink: blink.Toggle(); return true;
///         case WindowsUiInputKind.Character: blink.Reset(); return note.Character(input.Character, layout);
///         case WindowsUiInputKind.KeyDown when ToEditorKey(input.Key) is { } key: // your WindowsUiKey mapping
///             blink.Reset();
///             return note.KeyDown(key, input.Control, input.Shift, layout, clipboard);
///         default: return false;
///     }
/// }
/// </code>
/// </example>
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
    private Func<string, TextRuns?>? atoms;
    private string? atomsText;
    private TextRuns? atomRuns;

    /// <summary>Creates persistent managed state for one single-line or multi-line field.</summary>
    /// <param name="text">The starting text. Line breaks become spaces in a single-line editor, tabs become spaces, and other control characters are dropped.</param>
    /// <param name="style">The text style; it needs a family, a size above 0 and a weight from 1 through 999 to draw.</param>
    /// <param name="multiLine">True for wrapped text with line breaks and vertical scrolling; false (the default) for one line that scrolls sideways.</param>
    /// <param name="appearance">Colours and dimensions, or null for <see cref="TextEditorAppearance.Default"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">A dimension in <paramref name="appearance"/> is negative or not finite.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public TextEditor(string text, TextStyle style, bool multiLine = false, TextEditorAppearance? appearance = null)
    {
        Style = style;
        MultiLine = multiLine;
        Appearance = appearance ?? TextEditorAppearance.Default;
        ValidateAppearance(Appearance);
        buffer = new TextBuffer(text, multiLine);
    }

    /// <summary>The current text. Read it to save or submit the field's value.</summary>
    public string Text => buffer.Text;
    /// <summary>The text style given to the constructor.</summary>
    public TextStyle Style { get; }
    /// <summary>Whether the editor wraps text over lines and accepts line breaks.</summary>
    public bool MultiLine { get; }
    /// <summary>The colours and dimensions used to draw the editor.</summary>
    public TextEditorAppearance Appearance { get; }
    /// <summary>Whether the app has given this editor focus with <see cref="SetFocused"/>.</summary>
    public bool Focused { get; private set; }
    /// <summary>The first selected UTF-16 index (the caret index when nothing is selected).</summary>
    public int SelectionStart => buffer.Selection.Start;
    /// <summary>The number of selected UTF-16 chars; 0 when nothing is selected.</summary>
    public int SelectionLength => buffer.Selection.Length;
    /// <summary>The caret's UTF-16 index; it may be before or after the selection's anchor.</summary>
    public int CaretIndex => buffer.Selection.Caret;
    /// <summary>True when some text is selected.</summary>
    public bool HasSelection => buffer.Selection.HasSelection;
    /// <summary>True when there is an edit to undo (Control+Z).</summary>
    public bool CanUndo => buffer.CanUndo;
    /// <summary>True when there is an undone edit to redo (Control+Y or Control+Shift+Z).</summary>
    public bool CanRedo => buffer.CanRedo;
    /// <summary>How far a multi-line editor is scrolled down, in logical units (DIPs); 0 for single-line.</summary>
    public float VerticalScrollOffset => verticalScroll.Offset;
    /// <summary>How far a single-line editor is scrolled sideways, in logical units (DIPs); 0 for multi-line.</summary>
    public float HorizontalScrollOffset => horizontalScroll.Offset;
    /// <summary>The height of the tallest row, in logical units (DIPs), as of the last <see cref="SetBounds"/> or edit; 0 before.</summary>
    public float LineHeight => lineHeight;

    /// <summary>
    /// Finds the atoms in a text: ranges that edit as one piece. Null (the default) for none.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The editor calls it with the current text when the text changes, and keeps the result until the text changes
    /// again; set the property again to make it ask afresh. Each run in the result is one atom: the caret skips over
    /// it, Backspace and Delete next to it remove all of it, and a selection that cuts into it grows to cover it.
    /// Its <see cref="TextRun.Color"/> and <see cref="TextRun.Background"/> are drawn; leave both null for an atom
    /// that looks like plain text.
    /// </para>
    /// <para>
    /// Return runs built with <see cref="TextRuns.Create"/> for the text given. Runs may only set a colour and a
    /// background, because weight, italic, underline and strikethrough would change the layout the editor measures
    /// with.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Thrown by the next edit, move or snapshot when the function returns runs that go past the end of the text or
    /// set a weight, italic, underline or strikethrough.
    /// </exception>
    public Func<string, TextRuns?>? Atoms
    {
        get => atoms;
        set
        {
            atoms = value;
            atomsText = null;
            atomRuns = null;
        }
    }

    /// <summary>
    /// Rewrites clipboard text before Control+V inserts it, or null (the default) to insert it as it is. Return the
    /// text to insert, or an empty string to ignore the paste.
    /// </summary>
    /// <remarks>
    /// The result is normalized like typed text (line breaks become spaces in a single-line editor, tabs become
    /// spaces, other control characters are dropped) and replaces the selection as one undoable edit.
    /// </remarks>
    public Func<string, string>? PasteTransform { get; set; }

    /// <summary>Updates the viewport in DIPs and recomputes wrapping/scroll limits without losing edit state.</summary>
    /// <remarks>
    /// Call it after each layout and before pointer input or a snapshot, with the bounds from the frame the user
    /// sees and the layout used for drawing. It also scrolls to keep the caret in view.
    /// </remarks>
    /// <param name="rectangle">The element's arranged bounds in logical units (DIPs), background and border included.</param>
    /// <param name="layout">The text layout used to draw the editor (on Windows, the host's text service).</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="rectangle"/> is not finite or has a width or height of 0 or less (for example a collapsed
    /// element): skip the call until the element has a size.
    /// </exception>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is null.</exception>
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
    /// <remarks>
    /// The editor does not take or give up focus itself, and focusing one editor does not blur another; the app
    /// keeps track of which editor has focus. Focus changes the border colour and whether the caret is drawn.
    /// </remarks>
    /// <param name="focused">True to give the editor focus; false to take it away.</param>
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

    /// <summary>
    /// Cancels a pointer press or drag, the click count for double and triple clicks, and any half-received
    /// surrogate pair. Call it when the pointer capture is lost or the editor's element goes away mid-gesture.
    /// </summary>
    public void ClearInteraction()
    {
        pressed = false;
        dragging = false;
        clickCounter.Reset();
        utf16Input.Reset();
    }

    /// <summary>Selects the whole text, with the caret at the end. Does not scroll; redraw afterwards.</summary>
    public void SelectAll()
    {
        preferredCaretX = null;
        caretTrailing = false;
        buffer.Selection.SelectAll(Text.Length);
    }

    /// <summary>
    /// Selects <paramref name="length"/> UTF-16 chars from <paramref name="start"/>, with the caret at the end. The
    /// range is clamped to the text and grows to cover whole <see cref="Atoms"/>. A length of 0 places the caret
    /// (outside any atom). Does not scroll; redraw afterwards.
    /// </summary>
    /// <param name="start">The first UTF-16 index to select.</param>
    /// <param name="length">The number of UTF-16 chars to select; 0 or more.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> or <paramref name="length"/> is negative.</exception>
    public void Select(int start, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        preferredCaretX = null;
        caretTrailing = false;
        int end = (int)Math.Min((long)start + length, Text.Length);
        buffer.Selection.Place(Math.Min(start, Text.Length), Text.Length);
        buffer.Selection.ExtendTo(end, Text.Length);
        SnapToAtoms(0);
    }

    /// <summary>
    /// Replaces the selection, or inserts at the caret, as one undoable edit, and puts the caret after the new
    /// text. Use it to insert text from code, such as a pill picked from a menu. Empty text deletes the selection.
    /// </summary>
    /// <remarks>The text is normalized like typed text. The editor scrolls to keep the caret in view.</remarks>
    /// <param name="value">The text to insert.</param>
    /// <param name="layout">The text layout used to draw the editor.</param>
    /// <returns>True when the text changed, so the app should redraw.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> or <paramref name="layout"/> is null.</exception>
    public bool Insert(string value, ITextEditorLayout layout)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(layout);
        utf16Input.Reset();
        clickCounter.Reset();
        preferredCaretX = null;
        caretTrailing = false;
        bool edited = value.Length == 0
            ? HasSelection && buffer.Delete()
            : buffer.Insert(value);
        if (edited)
        {
            SnapToAtoms(1);
            RefreshMetrics(layout);
        }

        EnsureCaretVisible(layout);
        return edited;
    }

    /// <summary>Handles command keys; Escape and Tab intentionally remain with the application's focus policy.</summary>
    /// <remarks>
    /// See <see cref="TextEditorKey"/> for what each key does. Send letters typed without Control to
    /// <see cref="Character"/>, not here. Clipboard keys do nothing when <paramref name="clipboard"/> is null.
    /// </remarks>
    /// <param name="key">The key pressed.</param>
    /// <param name="control">Whether Control is held.</param>
    /// <param name="shift">Whether Shift is held (extends the selection, or turns Control+Z into redo).</param>
    /// <param name="layout">The text layout used to draw the editor.</param>
    /// <param name="clipboard">The clipboard for copy, cut and paste, or null to ignore those keys.</param>
    /// <returns>
    /// True when the editor handled the key, so the app should redraw and not use the key elsewhere; false when it
    /// is not an editing key in this combination (for example a letter without Control, Up in a single-line editor,
    /// or Control+Up).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is null.</exception>
    public bool KeyDown(TextEditorKey key, bool control, bool shift, ITextEditorLayout layout,
        ITextClipboard? clipboard = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        bool edited = false;
        SnapToAtoms(0);
        int previousCaret = CaretIndex;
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
                    if (pasted is not null && PasteTransform is { } transform)
                    {
                        pasted = transform(pasted);
                    }

                    if (!string.IsNullOrEmpty(pasted))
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
                    edited = CurrentAtoms() is null || HasSelection
                        ? buffer.DeleteWord(forward: key == TextEditorKey.Delete)
                        : DeleteWordAroundAtoms(forward: key == TextEditorKey.Delete);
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
                    SelectAdjacentAtom(forward: false);
                    edited = buffer.Backspace();
                    break;
                case TextEditorKey.Delete:
                    SelectAdjacentAtom(forward: true);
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

        SnapToAtoms(key is TextEditorKey.Up or TextEditorKey.Down ? 0 : Math.Sign(CaretIndex - previousCaret));

        if (edited)
        {
            RefreshMetrics(layout);
        }

        EnsureCaretVisible(layout);
        return true;
    }

    /// <summary>Accepts one WM_CHAR code unit; incomplete surrogate pairs are held until their mate arrives.</summary>
    /// <remarks>
    /// Typed text replaces the selection. Enter inserts a line break in a multi-line editor; in a single-line editor
    /// it is ignored, so the app can treat it as submit. Tab and other control characters are ignored.
    /// </remarks>
    /// <param name="value">The UTF-16 code unit from the character message.</param>
    /// <param name="layout">The text layout used to draw the editor.</param>
    /// <returns>True when the text or selection changed, so the app should redraw.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is null.</exception>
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

        SnapToAtoms(0);
        (int anchor, int caret) = (buffer.Selection.Anchor, buffer.Selection.Caret);
        bool edited = buffer.Insert(typed);
        SnapToAtoms(1);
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
    /// <remarks>
    /// A single click places the caret and starts a drag; a double click selects a word and a triple click a line
    /// (clicks within 0.5 seconds and 4 units of each other). Call <see cref="SetBounds"/> first.
    /// </remarks>
    /// <param name="x">Pointer x in logical units (DIPs), in the same space as the editor's bounds.</param>
    /// <param name="y">Pointer y in logical units (DIPs), in the same space as the editor's bounds.</param>
    /// <param name="nowSeconds">The event's time in seconds from a clock that only moves forward, for click counting.</param>
    /// <param name="layout">The text layout used to draw the editor.</param>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is null.</exception>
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
            SnapToAtoms(0);
        }
        else
        {
            int character = layout.CharacterAt(Text, Style, shape, textX, textY);
            (int start, int length) = count == 2
                ? WordSelection.WordAt(Text, character)
                : LineSelection.LineAt(Text, character);
            buffer.Selection.Place(start, Text.Length);
            buffer.Selection.ExtendTo(start + length, Text.Length);
            SnapToAtoms(0);
        }

        EnsureCaretVisible(layout);
    }

    /// <summary>
    /// Extends the selection to the pointer while a drag started by <see cref="PointerDown"/> is in progress. Near the
    /// top or bottom edge of a multi-line editor it also scrolls one row.
    /// </summary>
    /// <param name="x">Pointer x in logical units (DIPs), in the same space as the editor's bounds.</param>
    /// <param name="y">Pointer y in logical units (DIPs), in the same space as the editor's bounds.</param>
    /// <param name="layout">The text layout used to draw the editor.</param>
    /// <returns>True when the caret moved, so the app should redraw; false when no drag is in progress.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is null.</exception>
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
        SnapToAtoms(0);
        return previous != CaretIndex || previousTrailing != caretTrailing;
    }

    /// <summary>Ends a press or drag started by <see cref="PointerDown"/>. The selection stays.</summary>
    public void PointerUp()
    {
        pressed = false;
        dragging = false;
    }

    /// <summary>Scrolls a multi-line editor by three displayed rows per wheel notch.</summary>
    /// <param name="wheelDelta">Wheel movement in Windows units of 120 per notch; positive (away from the user) scrolls up.</param>
    /// <returns>True when the editor scrolled, so the app should redraw; always false for a single-line editor.</returns>
    public bool Scroll(int wheelDelta)
    {
        if (!MultiLine || wheelDelta == 0)
        {
            return false;
        }

        return verticalScroll.ScrollBy(-wheelDelta / WheelNotch * WheelLinesPerNotch * Math.Max(1, lineHeight));
    }

    /// <summary>Captures the current render state; rebuild this snapshot when editor presentation changes.</summary>
    /// <remarks>Put it in <see cref="ElementOptions.EditableText"/> each time the UI is described.</remarks>
    /// <param name="caretVisible">Whether the caret blink is in its visible phase; the caret is drawn only when the editor is also focused.</param>
    /// <returns>An immutable snapshot of the text, selection, caret, scroll and appearance.</returns>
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
        Appearance,
        CurrentAtoms());

    private TextRuns? CurrentAtoms()
    {
        if (atoms is null)
        {
            return null;
        }

        string text = Text;
        if (!ReferenceEquals(atomsText, text))
        {
            TextRuns? runs = atoms(text);
            if (runs is not null)
            {
                TextRun last = runs.Runs[^1];
                if (last.Start + last.Length > text.Length)
                {
                    throw new InvalidOperationException("Atom runs must be inside the editor's text.");
                }

                if (runs.AffectsLayout)
                {
                    throw new InvalidOperationException(
                        "Atom runs may only set a colour and a background, not a weight, italic, underline or strikethrough.");
                }
            }

            atomsText = text;
            atomRuns = runs;
        }

        return atomRuns;
    }

    /// <summary>
    /// Moves a caret or selection end that sits inside an atom to the atom's edge. A collapsed caret goes the way it
    /// was moving (<paramref name="direction"/> 1 for the end, -1 for the start, 0 for the nearer edge); a selection
    /// grows outward so it covers whole atoms.
    /// </summary>
    private void SnapToAtoms(int direction)
    {
        if (CurrentAtoms() is not { } runs)
        {
            return;
        }

        int anchor = buffer.Selection.Anchor;
        int caret = buffer.Selection.Caret;
        int newAnchor;
        int newCaret;
        if (anchor == caret)
        {
            newAnchor = newCaret = SnapIndex(runs, caret, direction);
        }
        else
        {
            bool forward = caret > anchor;
            newAnchor = SnapIndex(runs, anchor, forward ? -1 : 1);
            newCaret = SnapIndex(runs, caret, forward ? 1 : -1);
        }

        if (newAnchor == anchor && newCaret == caret)
        {
            return;
        }

        buffer.Selection.Place(newAnchor, Text.Length);
        buffer.Selection.ExtendTo(newCaret, Text.Length);
        caretTrailing = false;
    }

    private static int SnapIndex(TextRuns runs, int index, int direction)
    {
        foreach (TextRun run in runs.Runs)
        {
            int end = run.Start + run.Length;
            if (index <= run.Start)
            {
                break;
            }

            if (index < end)
            {
                return direction switch
                {
                    > 0 => end,
                    < 0 => run.Start,
                    _ => index - run.Start <= end - index ? run.Start : end
                };
            }
        }

        return index;
    }

    /// <summary>Selects the atom just before (or after) a collapsed caret, so one Backspace or Delete removes it.</summary>
    private void SelectAdjacentAtom(bool forward)
    {
        if (HasSelection || CurrentAtoms() is not { } runs)
        {
            return;
        }

        int caret = CaretIndex;
        foreach (TextRun run in runs.Runs)
        {
            int end = run.Start + run.Length;
            if (forward ? run.Start == caret : end == caret)
            {
                buffer.Selection.Place(run.Start, Text.Length);
                buffer.Selection.ExtendTo(end, Text.Length);
                return;
            }
        }
    }

    /// <summary>Ctrl+Backspace and Ctrl+Delete with atoms: the word range grows to cover any atom it cuts.</summary>
    private bool DeleteWordAroundAtoms(bool forward)
    {
        buffer.MoveWord(forward, extend: true);
        SnapToAtoms(forward ? 1 : -1);
        return HasSelection && buffer.Delete();
    }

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