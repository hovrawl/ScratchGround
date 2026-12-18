using System.Globalization;
using System.Text;

namespace ScratchGround;

/// <summary>Pure text editing with UTF-16 selection indices and grapheme-safe edits and navigation.</summary>
public sealed class TextBuffer
{
    public const int HistoryCapacity = 100;

    private readonly bool multiLine;
    private int[] boundaries;
    private readonly List<Edit> history = [];
    private int historyPosition;

    private readonly record struct Snapshot(string Text, int Anchor, int Caret);
    private readonly record struct Edit(Snapshot Before, Snapshot After);

    public TextBuffer(string text, bool multiLine)
    {
        this.multiLine = multiLine;
        Text = Normalize(text, multiLine);
        boundaries = GetBoundaries(Text);
    }

    public string Text { get; private set; }

    public TextSelectionModel Selection { get; } = new();

    public bool CanUndo => historyPosition > 0;

    public bool CanRedo => historyPosition < history.Count;

    public bool Undo()
    {
        if (!CanUndo)
        {
            return false;
        }

        Restore(history[--historyPosition].Before);
        return true;
    }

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

    /// <summary>Returns whether text changed. Empty or entirely filtered input is a no-op.</summary>
    public bool Insert(string value)
    {
        value = Normalize(value, multiLine);
        NormalizeSelection();

        return value.Length > 0 && Replace(Selection.Start, Selection.Length, value);
    }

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
