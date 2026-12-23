using ScratchGround;

namespace ScratchGround.Tests;

public class TextSelectionModelTests
{
    [Fact]
    public void StartsEmptyAtTheBeginning()
    {
        var selection = new TextSelectionModel();

        Assert.False(selection.HasSelection);
        Assert.Equal(0, selection.Caret);
    }

    [Fact]
    public void PlaceMovesTheCaretWithNoSelection()
    {
        var selection = new TextSelectionModel();

        selection.Place(5, 20);

        Assert.Equal(5, selection.Caret);
        Assert.Equal(5, selection.Anchor);
        Assert.False(selection.HasSelection);
    }

    [Fact]
    public void ExtendingKeepsTheAnchorAndGrowsTheSelection()
    {
        var selection = new TextSelectionModel();
        selection.Place(5, 20);

        selection.ExtendTo(12, 20);

        Assert.True(selection.HasSelection);
        Assert.Equal(5, selection.Start);
        Assert.Equal(12, selection.End);
        Assert.Equal(7, selection.Length);
    }

    [Fact]
    public void ExtendingBackwardsPastTheAnchorStillSelectsTheRange()
    {
        var selection = new TextSelectionModel();
        selection.Place(10, 20);

        selection.ExtendTo(4, 20);

        Assert.Equal(4, selection.Start);
        Assert.Equal(10, selection.End);
        Assert.Equal(4, selection.Caret);
        Assert.Equal(10, selection.Anchor);
    }

    [Fact]
    public void IndicesAreClampedToTheText()
    {
        var selection = new TextSelectionModel();

        selection.Place(-3, 8);
        Assert.Equal(0, selection.Caret);

        selection.Place(99, 8);
        Assert.Equal(8, selection.Caret);

        selection.ExtendTo(-1, 8);
        Assert.Equal(0, selection.Caret);
        Assert.Equal(8, selection.Anchor);
    }

    [Fact]
    public void SelectAllCoversTheWholeText()
    {
        var selection = new TextSelectionModel();

        selection.SelectAll(12);

        Assert.Equal(0, selection.Start);
        Assert.Equal(12, selection.End);
    }

    [Fact]
    public void CollapseKeepsTheCaretAndDropsTheSelection()
    {
        var selection = new TextSelectionModel();
        selection.Place(3, 20);
        selection.ExtendTo(9, 20);

        selection.Collapse();

        Assert.False(selection.HasSelection);
        Assert.Equal(9, selection.Caret);
    }

    [Fact]
    public void ClampPullsBothIndicesInsideShorterText()
    {
        var selection = new TextSelectionModel();
        selection.SelectAll(20);

        selection.Clamp(6);

        Assert.Equal(0, selection.Anchor);
        Assert.Equal(6, selection.Caret);
    }
}

public class CaretBlinkModelTests
{
    [Fact]
    public void StartsVisibleAndTogglesEachInterval()
    {
        var caret = new CaretBlinkModel();

        Assert.True(caret.Visible);
        Assert.False(caret.Toggle());
        Assert.True(caret.Toggle());
    }

    [Fact]
    public void ResetMakesTheCaretSolidAgain()
    {
        var caret = new CaretBlinkModel();
        caret.Toggle();

        caret.Reset();

        Assert.True(caret.Visible);
    }
}
