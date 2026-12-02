using System.Globalization;
using ScratchGround;

namespace ScratchGround.Tests;

public class TextBufferTests
{
    [Fact]
    public void EmptyBufferEditsAndNavigationAreSafe()
    {
        var buffer = new TextBuffer(string.Empty, true);

        Assert.Equal(string.Empty, buffer.SelectedText);
        Assert.False(buffer.Insert(string.Empty));
        Assert.False(buffer.Backspace());
        Assert.False(buffer.Delete());
        buffer.MoveHorizontal(false, false);
        buffer.MoveHorizontal(true, true);
        buffer.MoveTo(100, true);
        buffer.MoveTo(-100, false);
        buffer.MoveLineBoundary(false, false);
        buffer.MoveLineBoundary(true, true, document: true);

        Assert.Equal(string.Empty, buffer.Text);
        AssertCaret(buffer, 0);
        Assert.True(buffer.Insert("a"));
        AssertCaret(buffer, 1);
    }

    [Theory]
    [InlineData("😀")]
    [InlineData("e\u0301")]
    [InlineData("👩\u200D💻")]
    [InlineData("👨\u200D👩\u200D👧\u200D👦")]
    [InlineData("🇬🇧")]
    [InlineData("👍🏽")]
    public void ArrowsMoveAcrossWholeGraphemes(string cluster)
    {
        var buffer = new TextBuffer("a" + cluster + "z", true);
        buffer.MoveTo(1, false);

        buffer.MoveHorizontal(true, false);
        AssertCaret(buffer, 1 + cluster.Length);
        buffer.MoveHorizontal(false, false);
        AssertCaret(buffer, 1);
        buffer.MoveHorizontal(false, false);
        buffer.MoveHorizontal(false, false);
        AssertCaret(buffer, 0);
        buffer.MoveTo(buffer.Text.Length, false);
        buffer.MoveHorizontal(true, false);
        AssertCaret(buffer, buffer.Text.Length);
    }

    [Theory]
    [InlineData("😀", false)]
    [InlineData("😀", true)]
    [InlineData("e\u0301", false)]
    [InlineData("e\u0301", true)]
    [InlineData("👩\u200D💻", false)]
    [InlineData("👩\u200D💻", true)]
    public void DeletionRemovesOneWholeGrapheme(string cluster, bool backspace)
    {
        var buffer = new TextBuffer("a" + cluster + "z", true);
        buffer.MoveTo(backspace ? 1 + cluster.Length : 1, false);

        Assert.True(backspace ? buffer.Backspace() : buffer.Delete());

        Assert.Equal("az", buffer.Text);
        AssertCaret(buffer, 1);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ArrowWithoutShiftCollapsesSelectionWithoutExtraMovement(bool reversed, bool right)
    {
        var buffer = new TextBuffer("abcdef", true);
        Select(buffer, reversed ? 5 : 1, reversed ? 1 : 5);

        buffer.MoveHorizontal(right, false);

        AssertCaret(buffer, right ? 5 : 1);
    }

    [Fact]
    public void ShiftArrowsKeepAnchorAndCanReverseSelection()
    {
        var buffer = new TextBuffer("a😀z", true);
        buffer.MoveTo(1, false);

        buffer.MoveHorizontal(true, true);
        Assert.Equal("😀", buffer.SelectedText);
        Assert.Equal(1, buffer.Selection.Anchor);
        buffer.MoveHorizontal(false, true);
        AssertCaret(buffer, 1);
        buffer.MoveHorizontal(false, true);
        Assert.Equal("a", buffer.SelectedText);
        Assert.Equal(1, buffer.Selection.Anchor);
        Assert.Equal(0, buffer.Selection.Caret);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PointerCaretInsideGraphemeMovesToDirectionalEdge(bool right)
    {
        var buffer = new TextBuffer("a👩\u200D💻z", true);
        buffer.Selection.Place(3, buffer.Text.Length);

        buffer.MoveHorizontal(right, false);

        AssertCaret(buffer, right ? 6 : 1);
    }

    [Fact]
    public void MoveToClampsAndSnapsBackwardWithoutLosingShiftAnchor()
    {
        var buffer = new TextBuffer("a😀z", true);
        buffer.MoveTo(2, false);
        AssertCaret(buffer, 1);
        buffer.MoveTo(100, true);
        Assert.Equal(1, buffer.Selection.Anchor);
        Assert.Equal(buffer.Text.Length, buffer.Selection.Caret);
        buffer.MoveTo(-10, false);
        AssertCaret(buffer, 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InsertReplacesForwardOrReversedSelectionOnce(bool reversed)
    {
        var buffer = new TextBuffer("abcdef", true);
        Select(buffer, reversed ? 5 : 1, reversed ? 1 : 5);
        Assert.Equal("bcde", buffer.SelectedText);

        Assert.True(buffer.Insert("XY"));

        Assert.Equal("aXYf", buffer.Text);
        AssertCaret(buffer, 3);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void DeletingSelectionDoesNotAlsoDeleteAnAdjacentCharacter(bool reversed, bool backspace)
    {
        var buffer = new TextBuffer("abcdef", true);
        Select(buffer, reversed ? 5 : 1, reversed ? 1 : 5);

        Assert.True(backspace ? buffer.Backspace() : buffer.Delete());

        Assert.Equal("af", buffer.Text);
        AssertCaret(buffer, 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PartialClusterSelectionExpandsOutwardForCopyAndReplacement(bool reversed)
    {
        var buffer = new TextBuffer("ae\u0301😀z", true);
        Select(buffer, reversed ? 4 : 2, reversed ? 2 : 4);

        Assert.Equal("e\u0301😀", buffer.SelectedText);
        Assert.True(buffer.Insert("X"));

        Assert.Equal("aXz", buffer.Text);
        AssertCaret(buffer, 2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PartialClusterSelectionExpandsOutwardForDeletion(bool backspace)
    {
        var buffer = new TextBuffer("ae\u0301😀z", true);
        Select(buffer, 4, 2);

        Assert.True(backspace ? buffer.Backspace() : buffer.Delete());

        Assert.Equal("az", buffer.Text);
        AssertCaret(buffer, 1);
    }

    [Fact]
    public void IdenticalReplacementStillCollapsesSelection()
    {
        var buffer = new TextBuffer("a", false);
        buffer.Selection.SelectAll(buffer.Text.Length);

        Assert.False(buffer.Insert("a")); // The return value describes text, not selection changes.

        Assert.Equal("a", buffer.Text);
        AssertCaret(buffer, 1);
    }

    [Fact]
    public void ExternalIndicesAreClampedBeforeMutation()
    {
        var buffer = new TextBuffer("abc", true);
        buffer.Selection.Place(50, 100);
        buffer.Selection.ExtendTo(1, 100);

        Assert.Equal("bc", buffer.SelectedText);
        Assert.True(buffer.Insert("x"));
        Assert.Equal("ax", buffer.Text);
        AssertCaret(buffer, 2);
    }

    [Fact]
    public void CollapsedPointerCaretSnapsBackwardBeforeInsertion()
    {
        var buffer = new TextBuffer("a😀z", true);
        buffer.Selection.Place(2, buffer.Text.Length);

        Assert.True(buffer.Insert("X"));

        Assert.Equal("aX😀z", buffer.Text);
        AssertCaret(buffer, 2);
    }

    [Theory]
    [InlineData("\u0301z", 0, "e", "e\u0301z", 2)]
    [InlineData("ez", 1, "\u0301", "e\u0301z", 2)]
    [InlineData("👩💻z", 2, "\u200D", "👩\u200D💻z", 5)]
    [InlineData("\u200D💻z", 0, "👩", "👩\u200D💻z", 5)]
    [InlineData("🇬z", 0, "🇧", "🇧🇬z", 4)]
    public void InsertionCaretAccountsForClustersMergingAcrossTheEdit(
        string text, int index, string input, string expected, int caret)
    {
        var buffer = new TextBuffer(text, true);
        buffer.MoveTo(index, false);

        Assert.True(buffer.Insert(input));

        Assert.Equal(expected, buffer.Text);
        AssertCaret(buffer, caret);
        Assert.True(buffer.Backspace());
        Assert.Equal("z", buffer.Text);
        AssertCaret(buffer, 0);
    }

    [Fact]
    public void DeletionAlsoKeepsCaretValidWhenSurroundingClustersMerge()
    {
        var buffer = new TextBuffer("🇬x🇧z", true);
        Select(buffer, 2, 3);

        Assert.True(buffer.Delete());

        Assert.Equal("🇬🇧z", buffer.Text);
        AssertCaret(buffer, 4);
    }

    [Theory]
    [InlineData(true, "a\nb\nc\nd\ne\nf\ng h")]
    [InlineData(false, "a b c d e f g h")]
    public void InitialAndInsertedTextNormalizeNewlinesAndTabs(bool multiLine, string expected)
    {
        const string input = "a\r\nb\rc\nd\u0085e\u2028f\u2029g\th";
        var initial = new TextBuffer(input, multiLine);
        var inserted = new TextBuffer(string.Empty, multiLine);

        Assert.True(inserted.Insert(input));

        Assert.Equal(expected, initial.Text);
        Assert.Equal(expected, inserted.Text);
        AssertCaret(inserted, expected.Length);
    }

    [Fact]
    public void ControlsAndUnpairedSurrogatesAreDiscardedButValidUnicodeIsPreserved()
    {
        const string input = "a\0\u0001\u0008\u000B\u000C\u001B\u007F\u0080\uD800b\uDC00😀e\u0301👩\u200D💻";
        const string expected = "ab😀e\u0301👩\u200D💻";
        var buffer = new TextBuffer(input, false);

        Assert.Equal(expected, buffer.Text);
        buffer.Selection.SelectAll(buffer.Text.Length);
        Assert.False(buffer.Insert(input));
        Assert.Equal(expected, buffer.Text);
        AssertCaret(buffer, expected.Length);
    }

    [Fact]
    public void EmptyOrEntirelyFilteredInputDoesNotEraseSelection()
    {
        var buffer = new TextBuffer("abc", true);
        Select(buffer, 2, 1);

        Assert.False(buffer.Insert(string.Empty));
        Assert.False(buffer.Insert("\0\u0001\uD800"));

        Assert.Equal("abc", buffer.Text);
        Assert.Equal(2, buffer.Selection.Anchor);
        Assert.Equal(1, buffer.Selection.Caret);
    }

    [Fact]
    public void CrLfInputUsesLogicalParagraphHomeAndEndWithoutIncludingBreaks()
    {
        var buffer = new TextBuffer("abc\r\ndef\r\n\r\nz\r\n", true);
        Assert.Equal("abc\ndef\n\nz\n", buffer.Text);
        buffer.MoveTo(5, false);

        buffer.MoveLineBoundary(false, false);
        AssertCaret(buffer, 4);
        buffer.MoveLineBoundary(true, true);
        Assert.Equal("def", buffer.SelectedText);
        Assert.Equal(4, buffer.Selection.Anchor);
        Assert.Equal(7, buffer.Selection.Caret);
        buffer.MoveHorizontal(true, false);
        AssertCaret(buffer, 7);
        buffer.MoveHorizontal(true, false);
        AssertCaret(buffer, 8);
        buffer.MoveLineBoundary(false, false);
        buffer.MoveLineBoundary(true, false);
        AssertCaret(buffer, 8);
        buffer.MoveTo(buffer.Text.Length, false);
        buffer.MoveLineBoundary(false, false);
        AssertCaret(buffer, buffer.Text.Length);
    }

    [Fact]
    public void HomeAndEndUseActiveCaretAndDocumentFlagCanExtendSelection()
    {
        var buffer = new TextBuffer("abc\ndef\nghi", true);
        Select(buffer, 10, 5);

        buffer.MoveLineBoundary(false, true);
        Assert.Equal(10, buffer.Selection.Anchor);
        Assert.Equal(4, buffer.Selection.Caret);
        buffer.MoveLineBoundary(true, false);
        AssertCaret(buffer, 7);
        buffer.MoveLineBoundary(false, true, document: true);
        Assert.Equal(7, buffer.Selection.Anchor);
        Assert.Equal(0, buffer.Selection.Caret);
        buffer.MoveLineBoundary(true, true, document: true);
        Assert.Equal(7, buffer.Selection.Anchor);
        Assert.Equal(buffer.Text.Length, buffer.Selection.Caret);
    }

    [Fact]
    public void DeletionAtDocumentEdgesDoesNotChangeText()
    {
        var buffer = new TextBuffer("abc", true);

        Assert.False(buffer.Backspace());
        buffer.MoveTo(buffer.Text.Length, false);
        Assert.False(buffer.Delete());
        Assert.Equal("abc", buffer.Text);
        AssertCaret(buffer, 3);
    }

    private static void Select(TextBuffer buffer, int anchor, int caret)
    {
        buffer.Selection.Place(anchor, buffer.Text.Length);
        buffer.Selection.ExtendTo(caret, buffer.Text.Length);
    }

    private static void AssertCaret(TextBuffer buffer, int expected)
    {
        Assert.Equal(expected, buffer.Selection.Anchor);
        Assert.Equal(expected, buffer.Selection.Caret);
        Assert.False(buffer.Selection.HasSelection);
        Assert.True(expected == buffer.Text.Length
            || StringInfo.ParseCombiningCharacters(buffer.Text).Contains(expected));
    }
}
