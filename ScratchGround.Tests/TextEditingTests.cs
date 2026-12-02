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

public class DockFocusModelTests
{
    [Fact]
    public void StartsAtDockLevel()
    {
        Assert.Equal(DockFocusState.Dock, new DockFocusModel().State);
    }

    [Fact]
    public void PressingTheFieldFocusesItAndStartsTheCaret()
    {
        var focus = new DockFocusModel();

        Assert.Equal([DockFocusCommand.StartCaretBlink], focus.FieldPressed());
        Assert.Equal(DockFocusState.Field, focus.State);
    }

    [Fact]
    public void PressingAFocusedFieldAgainRestartsTheCaret()
    {
        var focus = new DockFocusModel();
        focus.FieldPressed();

        Assert.Equal([DockFocusCommand.StartCaretBlink], focus.FieldPressed());
        Assert.Equal(DockFocusState.Field, focus.State);
    }

    [Fact]
    public void EscapeAtDockLevelDismissesTheDock()
    {
        var focus = new DockFocusModel();

        Assert.Equal([DockFocusCommand.Dismiss], focus.EscapePressed());
    }

    [Fact]
    public void EscapeInAFieldLeavesTheFieldFirstAndDoesNotDismiss()
    {
        var focus = new DockFocusModel();
        focus.FieldPressed();

        Assert.Equal([DockFocusCommand.StopCaretBlink], focus.EscapePressed());
        Assert.Equal(DockFocusState.Dock, focus.State);

        // Only a second Escape, now at dock level, dismisses.
        Assert.Equal([DockFocusCommand.Dismiss], focus.EscapePressed());
    }

    [Fact]
    public void PressingOutsideTheFieldBlursIt()
    {
        var focus = new DockFocusModel();
        focus.FieldPressed();

        Assert.Equal([DockFocusCommand.StopCaretBlink], focus.OutsideFieldPressed());
        Assert.Equal(DockFocusState.Dock, focus.State);
    }

    [Fact]
    public void PressingOutsideWithNoFocusedFieldDoesNothing()
    {
        Assert.Empty(new DockFocusModel().OutsideFieldPressed());
    }

    [Fact]
    public void LosingActivationDismissesTheDock()
    {
        var focus = new DockFocusModel();

        Assert.Equal([DockFocusCommand.Dismiss], focus.Deactivated());
    }

    [Fact]
    public void LosingActivationInAFieldAlsoStopsTheCaret()
    {
        var focus = new DockFocusModel();
        focus.FieldPressed();

        Assert.Equal([DockFocusCommand.StopCaretBlink, DockFocusCommand.Dismiss], focus.Deactivated());
        Assert.Equal(DockFocusState.Dock, focus.State);
    }

    [Fact]
    public void ResetReturnsToDockLevel()
    {
        var focus = new DockFocusModel();
        focus.FieldPressed();

        focus.Reset();

        Assert.Equal(DockFocusState.Dock, focus.State);
    }
}

public class DockDismissRequestTests
{
    private static DockVisibilityModel VisibleModel()
    {
        var model = new DockVisibilityModel();
        model.Toggle();
        model.TransitionFinished();
        return model;
    }

    [Fact]
    public void DismissRequestedWhileVisibleDismisses()
    {
        DockVisibilityModel model = VisibleModel();

        Assert.Equal([DockCommand.BeginDismiss], model.DismissRequested());
        Assert.Equal(BarState.Dismissing, model.State);
    }

    [Fact]
    public void DismissRequestedIsIdempotent()
    {
        DockVisibilityModel model = VisibleModel();
        model.DismissRequested();

        Assert.Empty(model.DismissRequested());
        Assert.Equal(BarState.Dismissing, model.State);
    }

    [Fact]
    public void DismissRequestedWhileDismissingDoesNotRecover()
    {
        DockVisibilityModel model = VisibleModel();
        model.Toggle(); // dismissing

        Assert.Empty(model.DismissRequested());
        Assert.Equal(BarState.Dismissing, model.State);
    }

    [Fact]
    public void DismissRequestedWhileHiddenDoesNothing()
    {
        var model = new DockVisibilityModel();

        Assert.Empty(model.DismissRequested());
        Assert.Equal(BarState.Hidden, model.State);
    }

    [Fact]
    public void DismissRequestedDuringASummonAppliesWhenItFinishesAndRepeatsDoNotCancelIt()
    {
        var model = new DockVisibilityModel();
        model.Toggle();

        model.DismissRequested();
        model.DismissRequested();

        Assert.Equal([DockCommand.BeginDismiss], model.TransitionFinished());
        Assert.Equal(BarState.Dismissing, model.State);
    }
}

public class DockMultiLineLayoutTests
{
    [Fact]
    public void TheMultiLineAreaIsRightAlignedBelowTheHeaderAtBaseDpi()
    {
        Assert.Equal(new PixelRect(1280 - 304, 64, 280, 216), DockContentLayout.MultiLine(1280, 96));
    }

    [Fact]
    public void TheMultiLineAreaScalesWithDpi()
    {
        Assert.Equal(new PixelRect(1920 - 456, 96, 420, 324), DockContentLayout.MultiLine(1920, 144));
    }

    [Fact]
    public void TheMultiLineAreaIsBelowTheHeaderAndAlignedWithTheButtonsRightEdge()
    {
        foreach (uint dpi in new uint[] { 96, 120, 144, 192 })
        {
            PixelRect header = DockContentLayout.Header(1280, dpi);
            PixelRect area = DockContentLayout.MultiLine(1280, dpi);
            PixelRect button = DockContentLayout.Button(1280, dpi);

            Assert.True(area.Y >= header.Bottom);
            Assert.Equal(button.Right, area.Right);
        }
    }
}

public class DockFieldLayoutTests
{
    [Fact]
    public void TheFieldIsAtTheHeadersLeftAndCenteredAtBaseDpi()
    {
        Assert.Equal(new PixelRect(24, 14, 260, 36), DockContentLayout.Field(96));
    }

    [Fact]
    public void TheFieldScalesWithDpi()
    {
        Assert.Equal(new PixelRect(36, 21, 390, 54), DockContentLayout.Field(144));
    }

    [Fact]
    public void TheFieldIsInsideTheHeaderAndLeftOfTheDotsAndTheButton()
    {
        foreach (uint dpi in new uint[] { 96, 120, 144, 192 })
        {
            PixelRect header = DockContentLayout.Header(1280, dpi);
            PixelRect field = DockContentLayout.Field(dpi);
            PixelRect button = DockContentLayout.Button(1280, dpi);

            Assert.True(field.Y >= header.Y);
            Assert.True(field.Bottom <= header.Bottom);
            Assert.True(field.Right <= Placement.ToPhysical(DockContentLayout.DotsStart, dpi));
            Assert.True(field.Right < button.X);
        }
    }
}
