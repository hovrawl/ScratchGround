using System.Globalization;
using System.Text;

namespace ScratchGround;

/// <summary>Pure text editing with UTF-16 selection indices and grapheme-safe edits and navigation.</summary>
/// <remarks>
/// <para>
/// <see cref="TextEditor"/> is built on it; use it directly only when writing an editor of your own. Edits and
/// moves work on whole user-perceived characters, so a surrogate pair or a letter with its accent marks is never
/// split.
/// </para>
/// <para>
/// Text is normalized on the way in: each line break (CR, LF, CRLF, NEL, LS, PS) becomes <c>\n</c> in a multi-line
/// buffer or a space in a single-line one, tabs become spaces, and other control characters and unpaired
/// surrogates are dropped.
/// </para>
/// </remarks>
public sealed class TextBuffer
{
    /// <summary>The most edits kept for undo; past it, the oldest edit is forgotten.</summary>
    public const int HistoryCapacity = 100;

    private readonly bool multiLine;
    private int[] boundaries;
    private readonly List<Edit> history = [];
    private int historyPosition;

    private readonly record struct Snapshot(string Text, int Anchor, int Caret);
    private readonly record struct Edit(Snapshot Before, Snapshot After);

    /// <summary>Creates a buffer holding <paramref name="text"/>, with the caret at the start and no undo history.</summary>
    /// <param name="text">The starting text; it is normalized (see the remarks on <see cref="TextBuffer"/>).</param>
    /// <param name="multiLine">True to keep line breaks; false to turn them into spaces.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public TextBuffer(string text, bool multiLine)
    {
        this.multiLine = multiLine;
        Text = Normalize(text, multiLine);
        boundaries = GetBoundaries(Text);
    }

    /// <summary>The current, normalized text.</summary>
    public string Text { get; private set; }

    /// <summary>
    /// The caret and selection. You may set it directly, for example from a click; the next edit or move snaps it
    /// to whole characters first.
    /// </summary>
    public TextSelectionModel Selection { get; } = new();

    /// <summary>True when there is an edit to undo.</summary>
    public bool CanUndo => historyPosition > 0;

    /// <summary>True when there is an undone edit to redo. Any new edit clears it.</summary>
    public bool CanRedo => historyPosition < history.Count;

    /// <summary>Restores the text and selection from before the last edit.</summary>
    /// <returns>True when an edit was undone; false when there was nothing to undo.</returns>
    public bool Undo()
    {
        if (!CanUndo)
        {
            return false;
        }

        Restore(history[--historyPosition].Before);
        return true;
    }

    /// <summary>Applies the last undone edit again, with the selection it left.</summary>
    /// <returns>True when an edit was redone; false when there was nothing to redo.</returns>
    public bool Redo()
    {
        if (!CanRedo)
        {
            return false;
        }

        Restore(history[historyPosition++].After);
        return true;
    }

    private Snapshot Capture() => new(Text, Selection.Anchor, Selection.Caret);

    private void Restore(Snapshot snapshot)
    {
        Text = snapshot.Text;
        boundaries = GetBoundaries(Text);
        Selection.Place(snapshot.Anchor, Text.Length);
        Selection.ExtendTo(snapshot.Caret, Text.Length);
    }

    /// <summary>Includes whole graphemes even if a pointer supplied indices inside a cluster.</summary>
    public string SelectedText => Selection.HasSelection
        ? Text[Boundary(Selection.Start, false)..Boundary(Selection.End, true)]
        : string.Empty;

    /// <summary>
    /// Replaces the selection, or inserts at the caret, and puts the caret after the new text. Returns whether text
    /// changed. Empty or entirely filtered input is a no-op.
    /// </summary>
    /// <param name="value">The text to insert; it is normalized like the buffer's text.</param>
    /// <returns>True when the text changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    public bool Insert(string value)
    {
        value = Normalize(value, multiLine);
        NormalizeSelection();

        return value.Length > 0 && Replace(Selection.Start, Selection.Length, value);
    }

    /// <summary>Deletes the selection, or with none, the whole character before the caret.</summary>
    /// <returns>True when the text changed; false at the start of the text with nothing selected.</returns>
    public bool Backspace()
    {
        NormalizeSelection();

        if (Selection.HasSelection)
        {
            return Replace(Selection.Start, Selection.Length, string.Empty);
        }

        int caret = Selection.Caret;
        int start = Adjacent(caret, false);
        return start != caret && Replace(start, caret - start, string.Empty);
    }

    /// <summary>Deletes the selection, or with none, the whole character after the caret.</summary>
    /// <returns>True when the text changed; false at the end of the text with nothing selected.</returns>
    public bool Delete()
    {
        NormalizeSelection();

        if (Selection.HasSelection)
        {
            return Replace(Selection.Start, Selection.Length, string.Empty);
        }

        int caret = Selection.Caret;
        int end = Adjacent(caret, true);
        return end != caret && Replace(caret, end - caret, string.Empty);
    }

    /// <summary>
    /// Moves the caret one whole character left or right (the arrow keys). Without <paramref name="extend"/>, a
    /// selection collapses to its left or right end instead.
    /// </summary>
    /// <param name="right">True to move right (towards the end); false to move left.</param>
    /// <param name="extend">True to extend the selection (Shift held); false to move the caret alone.</param>
    public void MoveHorizontal(bool right, bool extend)
    {
        // From a pointer index inside a cluster, the first arrow reaches its edge, not the next cluster.
        int caret = Math.Clamp(Selection.Caret, 0, Text.Length);
        bool selected = Selection.HasSelection;
        NormalizeSelection();

        if (!extend && selected)
        {
            Selection.Place(right ? Selection.End : Selection.Start, Text.Length);
            return;
        }

        MoveTo(Adjacent(caret, right), extend);
    }

    /// <summary>Moves by word blocks, skipping whitespace; without Shift, starts at the directional selection end.</summary>
    /// <param name="right">
    /// True to move right past the current word and the spaces after it; false to move left to the start of the
    /// previous word.
    /// </param>
    /// <param name="extend">True to extend the selection (Shift held); false to move the caret alone.</param>
    public void MoveWord(bool right, bool extend)
    {
        NormalizeSelection();
        int index = !extend && Selection.HasSelection
            ? (right ? Selection.End : Selection.Start)
            : Selection.Caret;

        MoveTo(WordBoundary(index, right), extend);
    }

    /// <summary>
    /// Deletes the selection, or with none, from the caret to the word boundary that <see cref="MoveWord"/> would reach
    /// in the same direction (Ctrl+Backspace / Ctrl+Delete). Returns whether text changed.
    /// </summary>
    /// <param name="forward">True to delete towards the end (Ctrl+Delete); false towards the start (Ctrl+Backspace).</param>
    /// <returns>True when the text changed.</returns>
    public bool DeleteWord(bool forward)
    {
        NormalizeSelection();

        if (Selection.HasSelection)
        {
            return Replace(Selection.Start, Selection.Length, string.Empty);
        }

        int caret = Selection.Caret;
        int target = WordBoundary(caret, forward);
        int start = Math.Min(caret, target);
        int end = Math.Max(caret, target);
        return end != start && Replace(start, end - start, string.Empty);
    }

    private int WordBoundary(int index, bool right)
    {
        if (right)
        {
            if (index < Text.Length && !char.IsWhiteSpace(Text[index]))
            {
                (int start, int length) = WordSelection.WordAt(Text, index);
                // WordAt approximates clusters; round outward so navigation cannot split one or stall.
                index = Boundary(start + length, true);
            }

            while (index < Text.Length && char.IsWhiteSpace(Text[index]))
            {
                index = Adjacent(index, true);
            }
        }
        else
        {
            while (index > 0 && char.IsWhiteSpace(Text[Adjacent(index, false)]))
            {
                index = Adjacent(index, false);
            }

            if (index > 0)
            {
                (int start, _) = WordSelection.WordAt(Text, index - 1);
                index = Boundary(start, false);
            }
        }

        return index;
    }

    /// <summary>Clamps to the text and snaps an interior cluster index backward to its start.</summary>
    /// <param name="index">The UTF-16 index to move the caret to.</param>
    /// <param name="extend">True to extend the selection to it; false to place the caret there with nothing selected.</param>
    public void MoveTo(int index, bool extend)
    {
        NormalizeSelection();
        index = Boundary(index, false);

        if (extend)
        {
            Selection.ExtendTo(index, Text.Length);
        }
        else
        {
            Selection.Place(index, Text.Length);
        }
    }

    /// <summary>Home/End use logical paragraphs, not wrapped rows; document selects the whole text's bounds.</summary>
    /// <param name="end">True to move to the end (End); false to the start (Home).</param>
    /// <param name="extend">True to extend the selection (Shift held); false to move the caret alone.</param>
    /// <param name="document">True to go to the start or end of the whole text (Ctrl+Home, Ctrl+End).</param>
    public void MoveLineBoundary(bool end, bool extend, bool document = false)
    {
        NormalizeSelection();
        int index = Selection.Caret;

        if (document)
        {
            index = end ? Text.Length : 0;
        }
        else if (end)
        {
            while (index < Text.Length && Text[index] is not ('\r' or '\n'))
            {
                index++;
            }
        }
        else
        {
            while (index > 0 && Text[index - 1] is not ('\r' or '\n'))
            {
                index--;
            }
        }

        MoveTo(index, extend);
    }

    private bool Replace(int start, int length, string value)
    {
        Snapshot before = Capture();
        string result = Text.Remove(start, length).Insert(start, value);
        bool changed = result != Text;
        Text = result;
        boundaries = GetBoundaries(Text);
        // Inserting a base before a mark, or a joiner between emoji, can merge with the following cluster.
        Selection.Place(Boundary(start + value.Length, true), Text.Length);

        if (changed)
        {
            // History stores the original post-edit selection too: a later caret move must not
            // change what Redo restores. Selection-only changes do not discard the redo branch.
            history.RemoveRange(historyPosition, history.Count - historyPosition);
            history.Add(new Edit(before, Capture()));
            if (history.Count > HistoryCapacity)
            {
                history.RemoveAt(0);
            }
            historyPosition = history.Count;
        }

        return changed;
    }

    private void NormalizeSelection()
    {
        Selection.Clamp(Text.Length);
        bool reversed = Selection.Caret < Selection.Anchor;
        int start = Boundary(Selection.Start, false);
        int end = Selection.HasSelection ? Boundary(Selection.End, true) : start;
        Selection.Place(reversed ? end : start, Text.Length);
        Selection.ExtendTo(reversed ? start : end, Text.Length);
    }

    private int Boundary(int index, bool forward)
    {
        index = Math.Clamp(index, 0, Text.Length);
        int found = Array.BinarySearch(boundaries, index);
        return found >= 0 ? index : boundaries[forward ? ~found : ~found - 1];
    }

    private int Adjacent(int index, bool right)
    {
        int found = Array.BinarySearch(boundaries, index);
        int next = found >= 0 ? found + (right ? 1 : -1) : (right ? ~found : ~found - 1);
        return boundaries[Math.Clamp(next, 0, boundaries.Length - 1)];
    }

    private static int[] GetBoundaries(string text)
    {
        return [.. StringInfo.ParseCombiningCharacters(text), text.Length];
    }

    private static string Normalize(string value, bool multiLine)
    {
        ArgumentNullException.ThrowIfNull(value);
        var result = new StringBuilder(value.Length);

        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];

            if (c is '\r' or '\n' or '\u0085' or '\u2028' or '\u2029')
            {
                if (c == '\r' && i + 1 < value.Length && value[i + 1] == '\n')
                {
                    i++;
                }

                result.Append(multiLine ? '\n' : ' ');
            }
            else if (c == '\t')
            {
                result.Append(' ');
            }
            else if (char.IsHighSurrogate(c))
            {
                if (i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                {
                    result.Append(c);
                    result.Append(value[++i]);
                }
            }
            else if (!char.IsLowSurrogate(c) && !char.IsControl(c))
            {
                result.Append(c);
            }
        }

        return result.ToString();
    }
}
