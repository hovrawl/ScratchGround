using ScratchGround;

namespace ScratchGround.Tests;

public class ScrollModelTests
{
    private static ScrollModel Model(float viewport = 100, float content = 400)
    {
        var scroll = new ScrollModel();
        scroll.Configure(viewport, content);
        return scroll;
    }

    [Fact]
    public void ContentThatFitsCannotScroll()
    {
        ScrollModel scroll = Model(100, 80);

        Assert.False(scroll.CanScroll);
        Assert.Equal(0, scroll.MaxOffset);
        Assert.False(scroll.ScrollBy(50));
        Assert.Null(scroll.Thumb(100, 10));
    }

    [Fact]
    public void ScrollingIsClampedToTheRange()
    {
        ScrollModel scroll = Model();

        Assert.True(scroll.ScrollBy(500));
        Assert.Equal(300, scroll.Offset);
        Assert.False(scroll.ScrollBy(10)); // already at the end

        Assert.True(scroll.ScrollBy(-1000));
        Assert.Equal(0, scroll.Offset);
        Assert.False(scroll.ScrollBy(-1));
    }

    [Fact]
    public void ReconfiguringKeepsTheOffsetInRange()
    {
        ScrollModel scroll = Model();
        scroll.ScrollTo(300);

        scroll.Configure(100, 250);

        Assert.Equal(150, scroll.Offset);

        scroll.Configure(100, 50);

        Assert.Equal(0, scroll.Offset);
    }

    [Fact]
    public void EnsureVisibleDoesNothingForAnAlreadyVisibleRange()
    {
        ScrollModel scroll = Model();
        scroll.ScrollTo(100);

        Assert.False(scroll.EnsureVisible(120, 140));
        Assert.Equal(100, scroll.Offset);
    }

    [Fact]
    public void EnsureVisibleScrollsUpToTheTopOfARangeAboveTheViewport()
    {
        ScrollModel scroll = Model();
        scroll.ScrollTo(200);

        Assert.True(scroll.EnsureVisible(150, 170));
        Assert.Equal(150, scroll.Offset);
    }

    [Fact]
    public void EnsureVisibleScrollsDownJustEnoughForARangeBelowTheViewport()
    {
        ScrollModel scroll = Model();

        Assert.True(scroll.EnsureVisible(150, 170));
        Assert.Equal(70, scroll.Offset); // the bottom of the range lands on the viewport's bottom edge
    }

    [Fact]
    public void ARangeTallerThanTheViewportShowsItsTop()
    {
        ScrollModel scroll = Model();

        scroll.EnsureVisible(120, 320);

        Assert.Equal(120, scroll.Offset);
    }

    [Fact]
    public void TheThumbIsProportionalAndMovesWithTheOffset()
    {
        ScrollModel scroll = Model(100, 400);

        (float top, float height) = scroll.Thumb(100, 8)!.Value;

        Assert.Equal(25, height, 0.001f);
        Assert.Equal(0, top, 0.001f);

        scroll.ScrollTo(scroll.MaxOffset);
        (top, height) = scroll.Thumb(100, 8)!.Value;

        Assert.Equal(75, top, 0.001f); // flush with the bottom of the track
        Assert.Equal(25, height, 0.001f);
    }

    [Fact]
    public void TheThumbHasAMinimumHeight()
    {
        ScrollModel scroll = Model(100, 100_000);

        Assert.Equal(12, scroll.Thumb(100, 12)!.Value.Height, 0.001f);
    }
}

public class LineSelectionTests
{
    private static string Line(string text, int position)
    {
        (int start, int length) = LineSelection.LineAt(text, position);
        return text.Substring(start, length);
    }

    [Theory]
    [InlineData(0, "first")]
    [InlineData(3, "first")]
    [InlineData(5, "first")] // at the end of the line, before its break
    [InlineData(6, "second line")]
    [InlineData(12, "second line")]
    [InlineData(18, "third")]
    public void SelectsTheLineAroundThePosition(int position, string expected)
    {
        Assert.Equal(expected, Line("first\nsecond line\nthird", position));
    }

    [Fact]
    public void AnEmptyLineSelectsNothing()
    {
        (int start, int length) = LineSelection.LineAt("a\n\nb", 2);

        Assert.Equal(2, start);
        Assert.Equal(0, length);
    }

    [Fact]
    public void CarriageReturnLineFeedIsOneBreak()
    {
        const string text = "one\r\ntwo\r\nthree";

        Assert.Equal("one", Line(text, 1));
        Assert.Equal("two", Line(text, 6));
        Assert.Equal("three", Line(text, 12));
    }

    [Fact]
    public void ThePositionAtTheEndOfTheTextBelongsToTheLastLine()
    {
        Assert.Equal("last", Line("first\nlast", 10));
    }

    [Fact]
    public void ALongWrappedParagraphIsOneLine()
    {
        string paragraph = string.Join(' ', Enumerable.Repeat("word", 40));

        Assert.Equal(paragraph, Line(paragraph + "\nnext", 50));
    }

    [Fact]
    public void PositionsOutsideTheTextAreClampedAndEmptyTextIsEmpty()
    {
        Assert.Equal("only", Line("only", 99));
        Assert.Equal("only", Line("only", -5));
        Assert.Equal((0, 0), LineSelection.LineAt(string.Empty, 0));
    }
}
