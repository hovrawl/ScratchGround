namespace ScratchGround;

/// <summary>
/// The caret and selection of one line of text, as UTF-16 indices into the text. The selection runs from the
/// anchor (where it started) to the caret (where it is now, which may be before the anchor). Indices are
/// positions between characters, clamped to the text; callers pass cluster boundaries from the text layout,
/// so a surrogate pair or a combining sequence is never split.
/// </summary>
public sealed class TextSelectionModel
{
    public int Anchor { get; private set; }

    public int Caret { get; private set; }

    public bool HasSelection => Anchor != Caret;

    public int Start => Math.Min(Anchor, Caret);

    public int End => Math.Max(Anchor, Caret);

    public int Length => End - Start;

    /// <summary>Puts the caret at <paramref name="index"/> with nothing selected (a click).</summary>
    public void Place(int index, int textLength)
    {
        Anchor = Caret = Math.Clamp(index, 0, textLength);
    }

    /// <summary>Moves the caret, keeping the anchor, so the selection grows or shrinks (a drag).</summary>
    public void ExtendTo(int index, int textLength)
    {
        Caret = Math.Clamp(index, 0, textLength);
    }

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
public sealed class ClickCounter(double intervalSeconds, int slopX, int slopY)
{
    private int count;
    private double lastTime;
    private int lastX;
    private int lastY;

    /// <summary>Registers a click and returns where it falls in the sequence: 1, 2, or 3.</summary>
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
public sealed class CaretBlinkModel
{
    public bool Visible { get; private set; } = true;

    /// <summary>Shows the caret and restarts the cycle (call when the caret moves or focus arrives).</summary>
    public void Reset()
    {
        Visible = true;
    }

    /// <summary>One interval elapsed: flip the caret. Returns whether it is now visible.</summary>
    public bool Toggle()
    {
        Visible = !Visible;
        return Visible;
    }
}
