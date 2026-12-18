namespace ScratchGround;

/// <summary>
/// The caret and selection of a text, as UTF-16 indices into the text. The selection runs from the
/// anchor (where it started) to the caret (where it is now, which may be before the anchor). Indices are
/// positions between characters, clamped to the text; callers pass cluster boundaries from the text layout,
/// so a surrogate pair or a combining sequence is never split.
/// </summary>
public sealed class TextSelectionModel
{
    /// <summary>Where the selection started: the end that stays put while the selection is extended.</summary>
    public int Anchor { get; private set; }

    /// <summary>Where the caret is: the end of the selection that moves.</summary>
    public int Caret { get; private set; }

    /// <summary>True when the anchor and caret differ, so some text is selected.</summary>
    public bool HasSelection => Anchor != Caret;

    /// <summary>The lower of <see cref="Anchor"/> and <see cref="Caret"/>: where the selected text begins.</summary>
    public int Start => Math.Min(Anchor, Caret);

    /// <summary>The higher of <see cref="Anchor"/> and <see cref="Caret"/>: where the selected text ends.</summary>
    public int End => Math.Max(Anchor, Caret);

    /// <summary>The number of selected UTF-16 chars; 0 with no selection.</summary>
    public int Length => End - Start;

    /// <summary>Puts the caret at <paramref name="index"/> with nothing selected (a click).</summary>
    /// <param name="index">The caret index; clamped to 0 through <paramref name="textLength"/>.</param>
    /// <param name="textLength">The text's length in UTF-16 chars.</param>
    public void Place(int index, int textLength)
    {
        Anchor = Caret = Math.Clamp(index, 0, textLength);
    }

    /// <summary>Moves the caret, keeping the anchor, so the selection grows or shrinks (a drag).</summary>
    /// <param name="index">The new caret index; clamped to 0 through <paramref name="textLength"/>.</param>
    /// <param name="textLength">The text's length in UTF-16 chars.</param>
    public void ExtendTo(int index, int textLength)
    {
        Caret = Math.Clamp(index, 0, textLength);
    }

    /// <summary>Selects the whole text, with the anchor at the start and the caret at the end.</summary>
    /// <param name="textLength">The text's length in UTF-16 chars.</param>
    public void SelectAll(int textLength)
    {
        Anchor = 0;
        Caret = textLength;
    }

    /// <summary>Drops the selection, leaving the caret where it is.</summary>
    public void Collapse()
    {
        Anchor = Caret;
    }

    /// <summary>Keeps both indices valid after the text was replaced with a different length.</summary>
    /// <param name="textLength">The new text's length in UTF-16 chars.</param>
    public void Clamp(int textLength)
    {
        Anchor = Math.Clamp(Anchor, 0, textLength);
        Caret = Math.Clamp(Caret, 0, textLength);
    }
}

/// <summary>
/// Counts rapid clicks for double-click (word) and triple-click (line) selection. A click continues the
/// sequence if it comes within the double-click time and within the double-click distance of the previous
/// one; the count then runs 1, 2, 3 and starts again at 1 (so a fourth quick click is a single click).
/// Time is injected so it can be tested.
/// </summary>
/// <param name="intervalSeconds">The longest gap between clicks in one sequence, in seconds (Windows' double-click time).</param>
/// <param name="slopX">How far apart horizontally two clicks may be and still count as one sequence.</param>
/// <param name="slopY">How far apart vertically two clicks may be and still count as one sequence.</param>
public sealed class ClickCounter(double intervalSeconds, int slopX, int slopY)
{
    private int count;
    private double lastTime;
    private int lastX;
    private int lastY;

    /// <summary>Registers a click and returns where it falls in the sequence: 1, 2, or 3.</summary>
    /// <param name="nowSeconds">The click's time in seconds, from a clock that only moves forward.</param>
    /// <param name="x">The click's horizontal position, in the same units as the slop.</param>
    /// <param name="y">The click's vertical position, in the same units as the slop.</param>
    /// <returns>1 for a single click, 2 for a double click, 3 for a triple click.</returns>
    public int Register(double nowSeconds, int x, int y)
    {
        bool continues = count > 0
            && nowSeconds - lastTime <= intervalSeconds
            && Math.Abs(x - lastX) <= slopX
            && Math.Abs(y - lastY) <= slopY;

        count = continues ? count % 3 + 1 : 1;
        lastTime = nowSeconds;
        lastX = x;
        lastY = y;
        return count;
    }

    /// <summary>Forgets the sequence, for example when another target was clicked.</summary>
    public void Reset()
    {
        count = 0;
    }
}

/// <summary>Whether the caret is currently drawn. A click or key press makes it solid for a full interval.</summary>
/// <remarks>
/// The app owns the timing. With <see cref="WindowsUiWindow"/>, the host sends
/// <see cref="WindowsUiInputKind.CaretBlink"/> input while <c>IsTextEditorFocused</c> returns true: call
/// <see cref="Toggle"/> for each, <see cref="Reset"/> on typing, clicks and focus changes, and pass
/// <see cref="Visible"/> to <see cref="TextEditor.Snapshot(bool)"/>.
/// </remarks>
public sealed class CaretBlinkModel
{
    /// <summary>Whether the caret should be drawn now. True to start with.</summary>
    public bool Visible { get; private set; } = true;

    /// <summary>Shows the caret and restarts the cycle (call when the caret moves or focus arrives).</summary>
    public void Reset()
    {
        Visible = true;
    }

    /// <summary>One interval elapsed: flip the caret. Returns whether it is now visible.</summary>
    /// <returns>The new value of <see cref="Visible"/>.</returns>
    public bool Toggle()
    {
        Visible = !Visible;
        return Visible;
    }
}
