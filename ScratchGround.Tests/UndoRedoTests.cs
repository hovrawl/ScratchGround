using System.Globalization;
using ScratchGround;

namespace ScratchGround.Tests;

public class UndoRedoTests
{
    [Theory]
    [InlineData("")]
    [InlineData("existing\ntext")]
    public void NewBufferHasNoHistoryAndUnavailableCommandsPreserveSelection(string text)
    {
        var buffer = new TextBuffer(text, true);
        Select(buffer, text.Length, 0);

        for (int i = 0; i < 3; i++)
        {
            AssertHistory(buffer, false, false);
            Assert.False(buffer.Undo());
            Assert.False(buffer.Redo());
            AssertState(buffer, text, text.Length, 0);
        }
    }

    [Fact]
    public void InsertionRestoresRecordedStatesRatherThanCaretMovedBeforeUndoOrRedo()
    {
        var buffer = new TextBuffer("ac", false);
        buffer.MoveTo(1, false);

        Assert.True(buffer.Insert("b"));
        AssertState(buffer, "abc", 2, 2);
        AssertHistory(buffer, true, false);
        Select(buffer, 3, 0);

        Assert.True(buffer.Undo());
        AssertState(buffer, "ac", 1, 1);
        AssertHistory(buffer, false, true);
        buffer.MoveTo(0, false);

        Assert.True(buffer.Redo());
        AssertState(buffer, "abc", 2, 2);
        AssertHistory(buffer, true, false);
        Assert.False(buffer.Redo());
        AssertState(buffer, "abc", 2, 2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReplacementIsOneItemAndRestoresSelectionDirection(bool reversed)
    {
        var buffer = new TextBuffer("abcdef", true);
        int anchor = reversed ? 5 : 1;
        int caret = reversed ? 1 : 5;
        Select(buffer, anchor, caret);

        Assert.True(buffer.Insert("XY"));
        AssertState(buffer, "aXYf", 3, 3);
        Assert.True(buffer.Undo());
        AssertState(buffer, "abcdef", anchor, caret);
        AssertHistory(buffer, false, true);
        Assert.False(buffer.Undo());
        AssertState(buffer, "abcdef", anchor, caret);
        Assert.True(buffer.Redo());
        AssertState(buffer, "aXYf", 3, 3);
        AssertHistory(buffer, true, false);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void SelectedDeletionIncludingCutIsOneItem(bool reversed, bool backspace)
    {
        var buffer = new TextBuffer("abcdef", true);
        int anchor = reversed ? 5 : 1;
        int caret = reversed ? 1 : 5;
        Select(buffer, anchor, caret);
        Assert.Equal("bcde", buffer.SelectedText);

        Assert.True(backspace ? buffer.Backspace() : buffer.Delete());
        AssertState(buffer, "af", 1, 1);
        Assert.True(buffer.Undo());
        AssertState(buffer, "abcdef", anchor, caret);
        AssertHistory(buffer, false, true);
        Assert.True(buffer.Redo());
        AssertState(buffer, "af", 1, 1);
        AssertHistory(buffer, true, false);
    }

    [Theory]
    [InlineData(true, "a\nb\nc d")]
    [InlineData(false, "a b c d")]
    public void NormalizedPasteIsOneItem(bool multiLine, string pasted)
    {
        var buffer = new TextBuffer("<>tail", multiLine);
        Select(buffer, 2, 1);
        string expected = "<" + pasted + "tail";
        int after = 1 + pasted.Length;

        Assert.True(buffer.Insert("a\r\nb\rc\td"));
        AssertState(buffer, expected, after, after);
        Assert.True(buffer.Undo());
        AssertState(buffer, "<>tail", 2, 1);
        AssertHistory(buffer, false, true);
        Assert.True(buffer.Redo());
        AssertState(buffer, expected, after, after);
        AssertHistory(buffer, true, false);
    }

    [Theory]
    [InlineData("😀", false)]
    [InlineData("😀", true)]
    [InlineData("e\u0301", false)]
    [InlineData("e\u0301", true)]
    [InlineData("👩\u200D💻", false)]
    [InlineData("👩\u200D💻", true)]
    [InlineData("👨\u200D👩\u200D👧\u200D👦", false)]
    [InlineData("👨\u200D👩\u200D👧\u200D👦", true)]
    public void GraphemeDeletionRoundTripsExactTextAndCaret(string cluster, bool backspace)
    {
        string original = "a" + cluster + "z";
        var buffer = new TextBuffer(original, true);
        int before = backspace ? 1 + cluster.Length : 1;
        buffer.MoveTo(before, false);

        Assert.True(backspace ? buffer.Backspace() : buffer.Delete());
        AssertState(buffer, "az", 1, 1);

        for (int i = 0; i < 3; i++)
        {
            Assert.True(buffer.Undo());
            AssertState(buffer, original, before, before);
            AssertHistory(buffer, false, true);
            Assert.True(buffer.Redo());
            AssertState(buffer, "az", 1, 1);
            AssertHistory(buffer, true, false);
        }
    }

    [Theory]
    [InlineData("\u0301z", 0, "e", "e\u0301z", 2)]
    [InlineData("ez", 1, "\u0301", "e\u0301z", 2)]
    [InlineData("👩💻z", 2, "\u200D", "👩\u200D💻z", 5)]
    [InlineData("\u200D💻z", 0, "👩", "👩\u200D💻z", 5)]
    [InlineData("az", 1, "😀", "a😀z", 3)]
    public void UnicodeInsertionRestoresSnapshotsEvenWhenClustersMerge(
        string original, int before, string input, string expected, int after)
    {
        var buffer = new TextBuffer(original, true);
        buffer.MoveTo(before, false);

        Assert.True(buffer.Insert(input));
        AssertState(buffer, expected, after, after);
        Assert.True(buffer.Undo());
        AssertState(buffer, original, before, before);
        Assert.True(buffer.Redo());
        AssertState(buffer, expected, after, after);
    }

    [Fact]
    public void DeletionThatMergesSurroundingClustersRestoresExactSnapshots()
    {
        var buffer = new TextBuffer("🇬x🇧z", true);
        Select(buffer, 3, 2);

        Assert.True(buffer.Delete());
        AssertState(buffer, "🇬🇧z", 4, 4);
        Assert.True(buffer.Undo());
        AssertState(buffer, "🇬x🇧z", 3, 2);
        Assert.True(buffer.Redo());
        AssertState(buffer, "🇬🇧z", 4, 4);
    }

    [Theory]
    [InlineData("insert", false)]
    [InlineData("insert", true)]
    [InlineData("backspace", false)]
    [InlineData("backspace", true)]
    [InlineData("delete", false)]
    [InlineData("delete", true)]
    public void BeforeSnapshotNormalizesPartialGraphemeSelection(string operation, bool reversed)
    {
        var buffer = new TextBuffer("ae\u0301😀z", true);
        Select(buffer, reversed ? 4 : 2, reversed ? 2 : 4);
        bool insert = operation == "insert";

        Assert.True(Edit(buffer, operation));
        AssertState(buffer, insert ? "aXz" : "az", insert ? 2 : 1, insert ? 2 : 1);
        Assert.True(buffer.Undo());
        AssertState(buffer, "ae\u0301😀z", reversed ? 5 : 1, reversed ? 1 : 5);
        Assert.True(buffer.Redo());
        AssertState(buffer, insert ? "aXz" : "az", insert ? 2 : 1, insert ? 2 : 1);
    }

    [Theory]
    [InlineData("insert", "ax", 2)]
    [InlineData("backspace", "a", 1)]
    [InlineData("delete", "a", 1)]
    public void BeforeSnapshotClampsExternalSelectionToActualText(
        string operation, string expected, int after)
    {
        var buffer = new TextBuffer("abc", true);
        buffer.Selection.Place(50, 100);
        buffer.Selection.ExtendTo(1, 100);

        Assert.True(operation == "insert" ? buffer.Insert("x") : Edit(buffer, operation));
        AssertState(buffer, expected, after, after);
        Assert.True(buffer.Undo());
        AssertState(buffer, "abc", 3, 1);
        Assert.True(buffer.Redo());
        AssertState(buffer, expected, after, after);
    }

    [Fact]
    public void BeforeSnapshotSnapsCollapsedInteriorCaretBackward()
    {
        var buffer = new TextBuffer("a😀z", true);
        buffer.Selection.Place(2, buffer.Text.Length);

        Assert.True(buffer.Insert("X"));
        Assert.True(buffer.Undo());
        AssertState(buffer, "a😀z", 1, 1);
        Assert.True(buffer.Redo());
        AssertState(buffer, "aX😀z", 2, 2);
    }

    [Fact]
    public void NavigationAndSelectionAloneCreateNoHistoryAndPreserveRedo()
    {
        var buffer = new TextBuffer("one two\nthree", true);
        NavigateAndSelect(buffer);
        AssertHistory(buffer, false, false);
        Select(buffer, 7, 4);
        Assert.True(buffer.Insert("X"));
        Assert.True(buffer.Undo());

        NavigateAndSelect(buffer);

        AssertHistory(buffer, false, true);
        Assert.True(buffer.Redo());
        AssertState(buffer, "one X\nthree", 5, 5);
        AssertHistory(buffer, true, false);
        Assert.True(buffer.Undo());
        AssertState(buffer, "one two\nthree", 7, 4);
        AssertHistory(buffer, false, true);
    }

    [Fact]
    public void EmptyInsertDoesNotCreateHistoryOrInvalidateRedo()
    {
        AssertInsertDoesNotCreateHistoryOrInvalidateRedo(string.Empty);
    }

    [Fact]
    public void FilteredInsertDoesNotCreateHistoryOrInvalidateRedo()
    {
        // Attribute serialization does not preserve unpaired UTF-16 surrogates.
        string input = new(['\0', '\u0001', '\uD800', '\0', '\uDC00', '\u007F']);
        AssertInsertDoesNotCreateHistoryOrInvalidateRedo(input);
    }

    private static void AssertInsertDoesNotCreateHistoryOrInvalidateRedo(string input)
    {
        var buffer = new TextBuffer("abc", true);
        Select(buffer, 2, 1);

        Assert.False(buffer.Insert(input));
        AssertState(buffer, "abc", 2, 1);
        AssertHistory(buffer, false, false);
        Assert.True(buffer.Insert("X"));
        Assert.True(buffer.Undo());

        Assert.False(buffer.Insert(input));
        AssertState(buffer, "abc", 2, 1);
        AssertHistory(buffer, false, true);
        Assert.True(buffer.Redo());
        AssertState(buffer, "aXc", 2, 2);
    }

    [Fact]
    public void IdenticalReplacementCollapsesSelectionWithoutHistoryOrRedoInvalidation()
    {
        var buffer = new TextBuffer("abc", true);
        Select(buffer, 2, 1);
        Assert.False(buffer.Insert("b"));
        AssertState(buffer, "abc", 2, 2);
        AssertHistory(buffer, false, false);
        Select(buffer, 2, 1);
        Assert.True(buffer.Insert("X"));
        Assert.True(buffer.Undo());

        Assert.False(buffer.Insert("b"));
        AssertState(buffer, "abc", 2, 2);
        AssertHistory(buffer, false, true);
        Assert.True(buffer.Redo());
        AssertState(buffer, "aXc", 2, 2);
        Assert.True(buffer.Undo());
        AssertState(buffer, "abc", 2, 1);
        AssertHistory(buffer, false, true);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    public void BoundaryDeletionNoOpsDoNotCreateHistoryOrInvalidateRedo(string text)
    {
        var buffer = new TextBuffer(text, true);
        Assert.False(buffer.Backspace());
        buffer.MoveTo(text.Length, false);
        Assert.False(buffer.Delete());
        AssertHistory(buffer, false, false);
        Assert.True(buffer.Insert("X"));
        Assert.True(buffer.Undo());

        buffer.MoveTo(0, false);
        Assert.False(buffer.Backspace());
        buffer.MoveTo(text.Length, false);
        Assert.False(buffer.Delete());
        AssertState(buffer, text, text.Length, text.Length);
        AssertHistory(buffer, false, true);
        Assert.True(buffer.Redo());
        AssertState(buffer, text + "X", text.Length + 1, text.Length + 1);
    }

    [Fact]
    public void MixedEditsCanTraverseRepeatedlyWithoutCoalescingOrRecordingTraversal()
    {
        var buffer = new TextBuffer("abc", true);
        buffer.MoveTo(1, false);
        Assert.True(buffer.Insert("X"));
        Select(buffer, 3, 1);
        Assert.True(buffer.Delete());
        Assert.True(buffer.Backspace());
        Assert.True(buffer.Insert("p\r\nq"));

        for (int pass = 0; pass < 3; pass++)
        {
            Assert.True(buffer.Undo());
            AssertState(buffer, "c", 0, 0);
            Assert.True(buffer.Undo());
            AssertState(buffer, "ac", 1, 1);
            Assert.True(buffer.Undo());
            AssertState(buffer, "aXbc", 3, 1);
            Assert.True(buffer.Undo());
            AssertState(buffer, "abc", 1, 1);
            AssertHistory(buffer, false, true);
            Assert.False(buffer.Undo());

            Assert.True(buffer.Redo());
            AssertState(buffer, "aXbc", 2, 2);
            Assert.True(buffer.Redo());
            AssertState(buffer, "ac", 1, 1);
            Assert.True(buffer.Redo());
            AssertState(buffer, "c", 0, 0);
            Assert.True(buffer.Redo());
            AssertState(buffer, "p\nqc", 3, 3);
            AssertHistory(buffer, true, false);
            Assert.False(buffer.Redo());
        }
    }

    [Theory]
    [InlineData("insert", "abXc", 3)]
    [InlineData("backspace", "ac", 1)]
    [InlineData("delete", "ab", 2)]
    public void NewTextEditAfterUndoReplacesRedoBranch(string operation, string expected, int after)
    {
        var buffer = new TextBuffer("abc", true);
        buffer.MoveTo(1, false);
        Assert.True(buffer.Insert("!"));
        Assert.True(buffer.Insert("?"));
        Assert.True(buffer.Undo());
        Assert.True(buffer.Undo());
        buffer.MoveTo(2, false);

        Assert.True(Edit(buffer, operation));
        AssertState(buffer, expected, after, after);
        AssertHistory(buffer, true, false);
        Assert.False(buffer.Redo());
        Assert.True(buffer.Undo());
        AssertState(buffer, "abc", 2, 2);
        AssertHistory(buffer, false, true);
        Assert.True(buffer.Redo());
        AssertState(buffer, expected, after, after);
        Assert.False(buffer.Redo());
    }

    [Theory]
    [InlineData("insert")]
    [InlineData("backspace")]
    [InlineData("delete")]
    public void EachKeystrokeHasItsOwnHistoryItem(string operation)
    {
        bool inserting = operation == "insert";
        var buffer = new TextBuffer(inserting ? string.Empty : "abc", false);
        if (operation == "backspace")
        {
            buffer.MoveTo(3, false);
        }

        for (int i = 0; i < 3; i++)
        {
            Assert.True(inserting ? buffer.Insert("abc"[i].ToString()) : Edit(buffer, operation));
        }

        for (int i = 2; i >= 0; i--)
        {
            Assert.True(buffer.Undo());
            string expected = inserting ? "abc"[..i]
                : operation == "backspace" ? "abc"[..(3 - i)] : "abc"[i..];
            int caret = inserting ? i : operation == "backspace" ? 3 - i : 0;
            AssertState(buffer, expected, caret, caret);
        }

        AssertHistory(buffer, false, true);
        Assert.False(buffer.Undo());
        for (int i = 0; i < 3; i++)
        {
            Assert.True(buffer.Redo());
        }
        AssertState(buffer, inserting ? "abc" : string.Empty, inserting ? 3 : 0, inserting ? 3 : 0);
        AssertHistory(buffer, true, false);
    }

    [Fact]
    public void CapacityPrunesOldestEntriesAndRetainsFullRedoRangeAcrossTraversals()
    {
        Assert.Equal(100, TextBuffer.HistoryCapacity);
        const int overflow = 7;
        int total = TextBuffer.HistoryCapacity + overflow;
        var buffer = new TextBuffer(string.Empty, false);
        for (int i = 0; i < total; i++)
        {
            Assert.True(buffer.Insert("x"));
        }

        for (int pass = 0; pass < 3; pass++)
        {
            for (int length = total - 1; length >= overflow; length--)
            {
                Assert.True(buffer.Undo());
                AssertState(buffer, new string('x', length), length, length);
                AssertHistory(buffer, length > overflow, true);
            }
            Assert.False(buffer.Undo());
            AssertState(buffer, new string('x', overflow), overflow, overflow);

            for (int length = overflow + 1; length <= total; length++)
            {
                Assert.True(buffer.Redo());
                AssertState(buffer, new string('x', length), length, length);
                AssertHistory(buffer, true, length < total);
            }
            Assert.False(buffer.Redo());
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(40)]
    [InlineData(100)]
    public void BranchingAtCapacityDiscardsRedoBeforePruningRetainedEntries(int undone)
    {
        const int overflow = 5;
        int capacity = TextBuffer.HistoryCapacity;
        int total = capacity + overflow;
        var buffer = new TextBuffer(string.Empty, false);
        for (int i = 0; i < total; i++)
        {
            Assert.True(buffer.Insert("x"));
        }
        for (int i = 0; i < undone; i++)
        {
            Assert.True(buffer.Undo());
        }
        int branchLength = total - undone;
        Assert.True(buffer.Insert("Y"));
        AssertHistory(buffer, true, false);
        Assert.False(buffer.Redo());
        Assert.True(buffer.Undo());
        AssertState(buffer, new string('x', branchLength), branchLength, branchLength);

        for (int length = branchLength - 1; length >= overflow; length--)
        {
            Assert.True(buffer.Undo());
            AssertState(buffer, new string('x', length), length, length);
        }
        AssertHistory(buffer, false, true);
        Assert.False(buffer.Undo());
        for (int length = overflow + 1; length <= branchLength; length++)
        {
            Assert.True(buffer.Redo());
            AssertState(buffer, new string('x', length), length, length);
        }
        Assert.True(buffer.Redo());
        AssertState(buffer, new string('x', branchLength) + "Y", branchLength + 1, branchLength + 1);
        AssertHistory(buffer, true, false);
        Assert.False(buffer.Redo());
    }

    [Fact]
    public void HistoryAndRedoBranchesBelongToEachBuffer()
    {
        var first = new TextBuffer("abc", false);
        var second = new TextBuffer("xyz", true);
        Select(first, 2, 1);
        Select(second, 3, 1);
        Assert.True(first.Insert("A"));
        AssertHistory(second, false, false);
        Assert.True(second.Delete());
        Assert.True(first.Undo());
        AssertState(first, "abc", 2, 1);
        AssertState(second, "x", 1, 1);
        AssertHistory(second, true, false);
        Assert.True(second.Undo());
        Assert.True(second.Insert("B"));
        AssertHistory(second, true, false);
        AssertHistory(first, false, true);

        Assert.True(first.Redo());
        AssertState(first, "aAc", 2, 2);
        AssertState(second, "xB", 2, 2);
        Assert.True(second.Undo());
        AssertState(second, "xyz", 3, 1);
        AssertState(first, "aAc", 2, 2);
        AssertHistory(first, true, false);
    }

    private static bool Edit(TextBuffer buffer, string operation) => operation switch
    {
        "insert" => buffer.Insert("X"),
        "backspace" => buffer.Backspace(),
        "delete" => buffer.Delete(),
        _ => throw new ArgumentOutOfRangeException(nameof(operation))
    };

    private static void NavigateAndSelect(TextBuffer buffer)
    {
        buffer.MoveTo(2, false);
        buffer.MoveHorizontal(true, true);
        buffer.MoveWord(true, false);
        buffer.MoveWord(false, true);
        buffer.MoveLineBoundary(true, true);
        buffer.MoveLineBoundary(false, false, document: true);
        buffer.Selection.SelectAll(buffer.Text.Length);
        buffer.Selection.Collapse();
        Select(buffer, buffer.Text.Length, 0);
    }

    private static void Select(TextBuffer buffer, int anchor, int caret)
    {
        buffer.Selection.Place(anchor, buffer.Text.Length);
        buffer.Selection.ExtendTo(caret, buffer.Text.Length);
    }

    private static void AssertHistory(TextBuffer buffer, bool canUndo, bool canRedo)
    {
        Assert.Equal(canUndo, buffer.CanUndo);
        Assert.Equal(canRedo, buffer.CanRedo);
    }

    private static void AssertState(TextBuffer buffer, string text, int anchor, int caret)
    {
        Assert.Equal(text, buffer.Text);
        Assert.Equal(anchor, buffer.Selection.Anchor);
        Assert.Equal(caret, buffer.Selection.Caret);
        int[] boundaries = [.. StringInfo.ParseCombiningCharacters(buffer.Text), buffer.Text.Length];
        Assert.Contains(anchor, boundaries);
        Assert.Contains(caret, boundaries);
    }
}
