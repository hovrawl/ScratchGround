using System.Globalization;
using ScratchGround;

namespace ScratchGround.Tests;

public class WordNavigationTests
{
    [Theory]
    [InlineData("one two three", new int[] { 4, 8, 13 }, new int[] { 8, 4, 0 })]
    [InlineData("  one   two  ", new int[] { 2, 8, 13 }, new int[] { 8, 2, 0 })]
    [InlineData("one\n\n two\n", new int[] { 6, 10 }, new int[] { 6, 0 })]
    [InlineData("wait... what?!", new int[] { 4, 8, 12, 14 }, new int[] { 12, 8, 4, 0 })]
    [InlineData("don't don’t dogs' bones", new int[] { 6, 12, 16, 18, 23 }, new int[] { 18, 16, 12, 6, 0 })]
    [InlineData("日本語のテキストとカタカナ", new int[] { 3, 4, 8, 9, 13 }, new int[] { 9, 8, 4, 3, 0 })]
    [InlineData("item_42 Ελληνικά, Кириллица", new int[] { 8, 16, 18, 27 }, new int[] { 18, 16, 8, 0 })]
    public void RepeatedMovesFollowWordBlocksInBothDirections(string text, int[] forward, int[] backward)
    {
        var buffer = new TextBuffer(text, true);

        AssertRoute(buffer, true, forward);
        buffer.MoveWord(true, false);
        AssertCaret(buffer, buffer.Text.Length);
        AssertRoute(buffer, false, backward);
        buffer.MoveWord(false, false);
        AssertCaret(buffer, 0);
        Assert.Equal(text, buffer.Text);
    }

    [Theory]
    [InlineData(1, true, 4)]
    [InlineData(2, false, 0)]
    [InlineData(3, true, 4)]
    [InlineData(3, false, 0)]
    [InlineData(4, true, 7)]
    [InlineData(4, false, 0)]
    [InlineData(6, false, 4)]
    [InlineData(7, false, 4)]
    public void MovesFromInsideWordsAndAtBlockEdges(int caret, bool right, int expected)
    {
        var buffer = new TextBuffer("one two", true);
        buffer.MoveTo(caret, false);

        buffer.MoveWord(right, false);

        AssertCaret(buffer, expected);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("\t")]
    [InlineData("\n")]
    [InlineData("\r\n\r\n")]
    [InlineData("\u0085\u2028\u2029")]
    [InlineData("\u00A0\u2003\u202F\u3000")]
    [InlineData(" \u0301")]
    public void WhitespaceIsSkippedWithoutConsumingTheNextWord(string whitespace)
    {
        var buffer = new TextBuffer("one" + whitespace + "two", true);
        int next = buffer.Text.Length - 3;

        buffer.MoveWord(true, false);
        AssertCaret(buffer, next);
        buffer.MoveWord(false, false);
        AssertCaret(buffer, 0);

        buffer.MoveTo(3, false);
        buffer.MoveWord(true, false);
        AssertCaret(buffer, next);
        buffer.MoveTo(next, false);
        buffer.MoveWord(false, false);
        AssertCaret(buffer, 0);
    }

    [Theory]
    [InlineData("😀")]
    [InlineData("e\u0301")]
    [InlineData("👩\u200D💻")]
    [InlineData("👨\u200D👩\u200D👧\u200D👦")]
    [InlineData("👍🏽")]
    [InlineData("❤\uFE0F")]
    [InlineData("🇬🇧")]
    [InlineData("1\uFE0F\u20E3")]
    [InlineData("\u0600😀")]
    [InlineData("\u0600a")]
    [InlineData("\u1100\u1161\u11A8")]
    [InlineData("\u0915\u094D\u0937")]
    public void GraphemeSequencesAreTraversedEvenWhenWordApproximationSplitsThem(string cluster)
    {
        var buffer = new TextBuffer("x " + cluster + " z", true);
        int after = 2 + cluster.Length;

        AssertRoute(buffer, true, [2, after + 1, after + 2]);
        AssertRoute(buffer, false, [after + 1, 2, 0]);
    }

    [Fact]
    public void AdjacentEmojiFlagsAndCombiningWordsHaveDistinctSafeStops()
    {
        string[] blocks = ["😀", "👩\u200D💻", "🇬🇧", "🇯🇵", "👍🏽", "e\u0301"];
        var buffer = new TextBuffer(string.Concat(blocks), true);
        int index = 0;

        foreach (string block in blocks)
        {
            index += block.Length;
            buffer.MoveWord(true, false);
            AssertCaret(buffer, index);
        }

        foreach (string block in blocks.Reverse())
        {
            index -= block.Length;
            buffer.MoveWord(false, false);
            AssertCaret(buffer, index);
        }
    }

    [Theory]
    [InlineData(2, 5, true, 8)]
    [InlineData(5, 2, true, 8)]
    [InlineData(5, 9, false, 4)]
    [InlineData(9, 5, false, 4)]
    [InlineData(4, 8, true, 13)]
    [InlineData(8, 4, false, 0)]
    public void WithoutShiftMovesFromDirectionalSelectionEndRatherThanJustCollapsing(
        int anchor, int caret, bool right, int expected)
    {
        var buffer = new TextBuffer("one two three", true);
        Select(buffer, anchor, caret);

        buffer.MoveWord(right, false);

        AssertCaret(buffer, expected);
    }

    [Theory]
    [InlineData(4, 8)]
    [InlineData(8, 4)]
    public void ShiftKeepsOriginalAnchorAcrossRepeatedMovesAndDirectionReversal(int anchor, int caret)
    {
        var buffer = new TextBuffer("one two three", true);
        Select(buffer, anchor, caret);
        buffer.MoveWord(false, true);
        Assert.Equal(anchor, buffer.Selection.Anchor);
        Assert.Equal(caret == 8 ? 4 : 0, buffer.Selection.Caret);

        foreach (int expected in new[] { 0, 0, 4, 8, 13, 13, 8, 4, 0 })
        {
            bool right = expected > buffer.Selection.Caret || expected == 13;
            buffer.MoveWord(right, true);
            Assert.Equal(anchor, buffer.Selection.Anchor);
            Assert.Equal(expected, buffer.Selection.Caret);
            AssertBoundaries(buffer);
        }
    }

    [Theory]
    [InlineData(false, false, 0)]
    [InlineData(false, true, 8)]
    [InlineData(true, false, 0)]
    [InlineData(true, true, 8)]
    public void PartialGraphemeSelectionIsNormalizedBeforeChoosingDirectionalEnd(bool reversed, bool right, int expected)
    {
        var buffer = new TextBuffer("x 👩\u200D💻 z", true);
        Select(buffer, reversed ? 6 : 3, reversed ? 3 : 6);

        buffer.MoveWord(right, false);

        AssertCaret(buffer, expected);
    }

    [Theory]
    [InlineData(false, 2, 2)]
    [InlineData(true, 7, 8)]
    public void ShiftNormalizesPartialSelectionAndKeepsItsDirectionalAnchor(bool reversed, int anchor, int expected)
    {
        var buffer = new TextBuffer("x 👩\u200D💻 z", true);
        Select(buffer, reversed ? 6 : 3, reversed ? 3 : 6);

        buffer.MoveWord(reversed, true);

        Assert.Equal(anchor, buffer.Selection.Anchor);
        Assert.Equal(expected, buffer.Selection.Caret);
        AssertBoundaries(buffer);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 8)]
    public void InteriorPointerCaretIsNormalizedBeforeWordMovement(bool right, int expected)
    {
        var buffer = new TextBuffer("x 👩\u200D💻 z", true);
        buffer.Selection.Place(4, buffer.Text.Length);

        buffer.MoveWord(right, false);

        AssertCaret(buffer, expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \n\u2003 ")]
    [InlineData("word")]
    public void EmptyBuffersAndDocumentBoundsAreSafeWithOrWithoutShift(string text)
    {
        var buffer = new TextBuffer(text, true);

        foreach (bool extend in new[] { false, true })
        {
            buffer.MoveTo(0, false);
            buffer.MoveWord(false, extend);
            AssertCaret(buffer, 0);
            buffer.MoveTo(buffer.Text.Length, false);
            buffer.MoveWord(true, extend);
            AssertCaret(buffer, buffer.Text.Length);
        }

        buffer.Selection.Place(100, 100);
        buffer.MoveWord(true, false);
        AssertCaret(buffer, buffer.Text.Length);
        buffer.MoveWord(false, false);
        AssertCaret(buffer, 0);
    }

    [Theory]
    [InlineData("a e\u0301 👩\u200D💻🇬🇧🇯🇵🇨 👍🏽 z")]
    [InlineData("\u0600😀 \u0600a \u1100\u1161\u11A8 \u0915\u094D\u0937")]
    [InlineData(" \u0301\n\n a\u200Db... 日本語のテキスト ")]
    public void EveryPointerIndexMakesDirectionalProgressFromItsNormalizedCaret(string text)
    {
        var buffer = new TextBuffer(text, true);
        int[] boundaries = [.. StringInfo.ParseCombiningCharacters(buffer.Text), buffer.Text.Length];

        for (int index = 0; index <= buffer.Text.Length; index++)
        {
            int normalized = boundaries.Last(boundary => boundary <= index);

            foreach (bool right in new[] { false, true })
            {
                foreach (bool extend in new[] { false, true })
                {
                    buffer.Selection.Place(index, buffer.Text.Length);
                    buffer.MoveWord(right, extend);

                    int destination = buffer.Selection.Caret;
                    Assert.True(right
                        ? destination > normalized || normalized == buffer.Text.Length
                        : destination < normalized || normalized == 0);
                    Assert.Equal(extend ? normalized : destination, buffer.Selection.Anchor);
                    AssertBoundaries(buffer);
                }
            }
        }
    }

    private static void Select(TextBuffer buffer, int anchor, int caret)
    {
        buffer.Selection.Place(anchor, buffer.Text.Length);
        buffer.Selection.ExtendTo(caret, buffer.Text.Length);
    }

    private static void AssertRoute(TextBuffer buffer, bool right, int[] stops)
    {
        foreach (int stop in stops)
        {
            int previous = buffer.Selection.Caret;
            buffer.MoveWord(right, false);
            Assert.True(right ? buffer.Selection.Caret > previous : buffer.Selection.Caret < previous);
            AssertCaret(buffer, stop);
        }
    }

    private static void AssertCaret(TextBuffer buffer, int expected)
    {
        Assert.Equal(expected, buffer.Selection.Anchor);
        Assert.Equal(expected, buffer.Selection.Caret);
        Assert.False(buffer.Selection.HasSelection);
        AssertBoundaries(buffer);
    }

    private static void AssertBoundaries(TextBuffer buffer)
    {
        int[] boundaries = [.. StringInfo.ParseCombiningCharacters(buffer.Text), buffer.Text.Length];
        Assert.Contains(buffer.Selection.Anchor, boundaries);
        Assert.Contains(buffer.Selection.Caret, boundaries);
    }
}
