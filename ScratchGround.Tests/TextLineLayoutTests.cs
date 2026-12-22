namespace ScratchGround.Tests;

/// <summary>Every character is 10 wide; ascent 8 and descent 2 make 10-high rows.</summary>
internal sealed class FixedWidthRunMeasure : ITextRunMeasure
{
    public int Calls { get; private set; }

    public float Width(TextStyle style, string text)
    {
        Calls++;
        return text.Length * 10;
    }

    public (float Ascent, float Descent) Metrics(TextStyle style) => (8, 2);
}

/// <summary>
/// Core's own line breaking (<see cref="TextLineLayout"/> and <see cref="TextLineService"/>): rows, carets, hit tests,
/// selection rectangles and ellipsis over measured run widths. The browser host draws from these layouts.
/// </summary>
public sealed class TextLineLayoutTests
{
    private static readonly TextStyle Font = new("Test", 10);

    private static TextLineLayout Layout(string text, float maxWidth = float.PositiveInfinity, bool wrap = false) =>
        TextLineLayout.Create(text, Font, maxWidth, wrap, new FixedWidthRunMeasure());

    [Fact]
    public void SingleLineMeasuresWholeText()
    {
        TextLineLayout layout = Layout("hello");
        Assert.Single(layout.Lines);
        Assert.Equal(50, layout.Width);
        Assert.Equal(10, layout.Height);
        Assert.Equal(8, layout.Ascent);
    }

    [Fact]
    public void LineFeedsBreakRowsAndEmptyTextHasOneRow()
    {
        TextLineLayout layout = Layout("ab\r\ncd\n");
        Assert.Equal(3, layout.Lines.Count);
        Assert.Equal(new TextLine(0, 4, 2, 2, 20), layout.Lines[0]);
        Assert.Equal(new TextLine(4, 3, 2, 2, 20), layout.Lines[1]);
        Assert.Equal(new TextLine(7, 0, 0, 0, 0), layout.Lines[2]);
        Assert.Single(Layout("").Lines);
        Assert.Equal(10, Layout("").Height);
    }

    [Fact]
    public void WrapsAfterSpacesAndHangsTrailingSpaces()
    {
        // "aaa bbb ccc" at 75 wide: "aaa bbb" is 70, so rows are "aaa bbb " and "ccc".
        TextLineLayout layout = Layout("aaa bbb ccc", 75, wrap: true);
        Assert.Equal(2, layout.Lines.Count);
        Assert.Equal(new TextLine(0, 8, 8, 7, 70), layout.Lines[0]);
        Assert.Equal(new TextLine(8, 3, 3, 3, 30), layout.Lines[1]);
        Assert.Equal(70, layout.Width);
    }

    [Fact]
    public void BreaksInsideAWordWiderThanTheRow()
    {
        TextLineLayout layout = Layout("abcdefgh", 35, wrap: true);
        Assert.Equal(["abc", "def", "gh"], layout.Lines.Select(line => layout.Text.Substring(line.Start, line.Length)));
    }

    [Fact]
    public void NeverSplitsASurrogatePair()
    {
        string text = "a\U0001F600b";
        TextLineLayout layout = Layout(text, 25, wrap: true);
        Assert.All(layout.Lines, line => Assert.False(char.IsLowSurrogate(text[line.Start])));
    }

    [Fact]
    public void CaretSitsAtMeasuredPrefixAndFollowsTrailingAtRowEnds()
    {
        TextLineLayout layout = Layout("aaa bbb ccc", 75, wrap: true);
        Assert.Equal(new CaretPosition(30, 0, 10), layout.CaretAt(3, false));
        // Index 8 starts the second row, or ends the first when trailing.
        Assert.Equal(new CaretPosition(0, 10, 10), layout.CaretAt(8, false));
        Assert.Equal(new CaretPosition(80, 0, 10), layout.CaretAt(8, true));
        Assert.Equal(new CaretPosition(30, 10, 10), layout.CaretAt(11, false));
    }

    [Fact]
    public void HitTestPicksTheNearerSideOfACharacter()
    {
        TextLineLayout layout = Layout("abcd");
        Assert.Equal((1, false), layout.HitTest(12, 5));
        Assert.Equal((2, true), layout.HitTest(17, 5));
        Assert.Equal((4, true), layout.HitTest(200, 5));
        Assert.Equal((0, false), layout.HitTest(-5, 5));
        Assert.Equal(2, layout.CharacterAt(25, 5));
        Assert.Equal(3, layout.CharacterAt(200, 5));
    }

    [Fact]
    public void HitTestUsesTheRowUnderThePoint()
    {
        TextLineLayout layout = Layout("ab\ncd");
        Assert.Equal((4, false), layout.HitTest(12, 15));
        Assert.Equal((2, true), layout.HitTest(50, 5));
    }

    [Fact]
    public void RangeRectsCoverEachRowAndShowSelectedLineBreaks()
    {
        TextLineLayout layout = Layout("ab\ncd");
        IReadOnlyList<TextRect> rects = layout.RangeRects(1, 3);
        Assert.Equal(2, rects.Count);
        Assert.Equal(new TextRect(10, 0, 12.5f, 10), rects[0]);
        Assert.Equal(new TextRect(0, 10, 10, 10), rects[1]);
        Assert.Empty(layout.RangeRects(2, 0));
    }

    [Fact]
    public void EllipsizeCutsToFitWithAnEllipsis()
    {
        var measure = new FixedWidthRunMeasure();
        Assert.Equal("hello", TextLineLayout.Ellipsize("hello", Font, 50, measure));
        Assert.Equal("hel\u2026", TextLineLayout.Ellipsize("hello world", Font, 40, measure));
        Assert.Equal("\u2026", TextLineLayout.Ellipsize("hello", Font, 5, measure));
    }

    [Fact]
    public void TextServiceCachesLayoutsAndAnswersEditorQueries()
    {
        var measure = new FixedWidthRunMeasure();
        var service = new TextLineService(measure);
        var style = new TextStyle("Segoe UI", 14);
        Assert.Equal(new TextSize(110, 10), service.Measure("hello world", style));
        int calls = measure.Calls;
        service.Measure("hello world", style);
        Assert.Equal(calls, measure.Calls);
        Assert.Equal(10, service.MaxLineHeight("", style, TextShape.SingleLine));
        Assert.Equal((0, false), service.VerticalCaretIndex("ab\ncd", style, TextShape.SingleLine, 1, false,
            down: false, preferredX: 10));
        Assert.Equal((4, false), service.VerticalCaretIndex("ab\ncd", style, TextShape.SingleLine, 1, false,
            down: true, preferredX: 10));
        Assert.Equal((5, false), service.VerticalCaretIndex("ab\ncd", style, TextShape.SingleLine, 4, false,
            down: true, preferredX: 10));
    }

    [Fact]
    public void WrappedMeasureUsesTheRowsAndClearForgetsLayouts()
    {
        var measure = new FixedWidthRunMeasure();
        var service = new TextLineService(measure);
        var style = new TextStyle("Segoe UI", 14);
        Assert.Equal(new TextSize(70, 20), service.Measure("aaa bbb ccc", style, TextShape.WrappedTo(75)));
        int calls = measure.Calls;
        service.Measure("aaa bbb ccc", style, TextShape.WrappedTo(75));
        Assert.Equal(calls, measure.Calls);
        service.Clear();
        service.Measure("aaa bbb ccc", style, TextShape.WrappedTo(75));
        Assert.True(measure.Calls > calls);
    }

    [Fact]
    public void ServiceRefusesAShapeWithNoWidth()
    {
        var service = new TextLineService(new FixedWidthRunMeasure());
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            service.Measure("a", new TextStyle("Segoe UI", 14), TextShape.WrappedTo(0)));
    }

    [Theory]
    [InlineData("aaa bbb ccc", 75, new[] { 7 })]
    [InlineData("aaa  bbb", 45, new[] { 4 })]
    [InlineData("aa bb\ncc dd", 1000, new int[0])]
    [InlineData("aaa\nbbb ccc", 45, new[] { 7 })]
    [InlineData("abcdefgh", 35, new int[0])]
    public void SoftBreakSpacesAreTheLastSpaceOfEachWrappedRow(string text, float width, int[] expected)
    {
        Assert.Equal(expected, Layout(text, width, wrap: true).SoftBreakSpaces());
    }
}
