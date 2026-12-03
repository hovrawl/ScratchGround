using ScratchGround;

namespace ScratchGround.Tests;

public class TileSelectionTests
{
    private static readonly string[] TwoTileIds = ["inbox", "japanese"];

    private sealed class Measuring : ITextMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 10, 20);
    }

    [Fact]
    public void PointerDownSqueezesAndHoldsUntilReleaseReboundsAndSettles()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame arranged = Arrange(adapter, itemCount: 1);
        var selection = new TileSelection();
        ElementFrame hittable = selection.Present(arranged, ["inbox"]);
        ArrangedElement restingTile = Tile(arranged, "inbox");
        int centerX = Pixel(restingTile.Bounds.X + restingTile.Bounds.Width / 2, 96);
        int centerY = Pixel(restingTile.Bounds.Y + restingTile.Bounds.Height / 2, 96);

        Assert.Equal("inbox", selection.HitTestId(hittable, centerX, centerY, 96));
        Assert.Null(selection.HitTestId(hittable, Pixel(restingTile.Bounds.X + 1, 96),
            Pixel(restingTile.Bounds.Y + 1, 96), 96));
        Assert.True(selection.PointerDown(hittable, centerX, centerY, 96, 0, preserveSelection: false));
        Assert.Equal("inbox", selection.SelectedId);
        Assert.Equal("inbox", selection.PointerPressedId);
        Assert.True(selection.IsAnimating);

        Assert.True(selection.Advance(TileSelection.PressDurationSeconds / 2));
        ElementFrame squeezing = selection.Present(arranged, ["inbox"]);
        ArrangedElement squeezingTile = Tile(squeezing, "inbox");
        Assert.True(squeezingTile.Bounds.Width < restingTile.Bounds.Width);
        Assert.True(squeezingTile.Bounds.Height < restingTile.Bounds.Height);
        Assert.Equal(restingTile.Bounds.X + restingTile.Bounds.Width / 2,
            squeezingTile.Bounds.X + squeezingTile.Bounds.Width / 2, 3);
        Assert.Equal(restingTile.Bounds.Y + restingTile.Bounds.Height / 2,
            squeezingTile.Bounds.Y + squeezingTile.Bounds.Height / 2, 3);

        Assert.True(selection.Advance(TileSelection.PressDurationSeconds));
        Assert.False(selection.IsAnimating);
        Assert.Equal("inbox", selection.PointerPressedId);
        ElementFrame held = selection.Present(arranged, ["inbox"]);
        ArrangedElement heldTile = Tile(held, "inbox");
        Assert.Equal(restingTile.Bounds.Width * .95f, heldTile.Bounds.Width, 3);
        Assert.Equal(restingTile.Bounds.Height * .95f, heldTile.Bounds.Height, 3);
        AssertSelectionOutline(held, heldTile);
        Assert.False(selection.PointerMoved(held, centerX, centerY, 96, TileSelection.PressDurationSeconds));
        Assert.False(selection.Advance(1));
        Assert.False(selection.IsAnimating);
        Assert.Equal(heldTile.Bounds, Tile(selection.Present(arranged, ["inbox"]), "inbox").Bounds);

        Assert.True(selection.PointerUp(1));
        Assert.Null(selection.PointerPressedId);
        Assert.True(selection.IsAnimating);
        Assert.Equal(heldTile.Bounds, Tile(selection.Present(arranged, ["inbox"]), "inbox").Bounds);
        Assert.True(selection.Advance(1 + TileSelection.ReleaseDurationSeconds / 2));
        ElementFrame rebounding = selection.Present(arranged, ["inbox"]);
        Assert.True(Tile(rebounding, "inbox").Bounds.Width > heldTile.Bounds.Width);

        Assert.True(selection.Advance(1 + TileSelection.ReleaseDurationSeconds + 0.001));
        Assert.False(selection.IsAnimating);
        ElementFrame settled = selection.Present(arranged, ["inbox"]);
        Assert.Equal(restingTile.Bounds, Tile(settled, "inbox").Bounds);
        AssertSelectionOutline(settled, Tile(settled, "inbox"));
        Assert.Equal(arranged.Commands.Count + 1, settled.Commands.Count);
    }

    [Fact]
    public void EarlyReleaseContinuesFromTheScaleReachedDuringPress()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame arranged = Arrange(adapter, itemCount: 1);
        var selection = new TileSelection();
        ArrangedElement tile = Tile(arranged, "inbox");
        int centerX = Pixel(tile.Bounds.X + tile.Bounds.Width / 2, 96);
        int centerY = Pixel(tile.Bounds.Y + tile.Bounds.Height / 2, 96);

        Assert.True(selection.PointerDown(selection.Present(arranged, ["inbox"]), centerX, centerY, 96, 0,
            preserveSelection: false));
        Assert.True(selection.Advance(0.06));
        DrawRect beforeRelease = Tile(selection.Present(arranged, ["inbox"]), "inbox").Bounds;

        Assert.True(selection.PointerUp(0.06));
        DrawRect afterRelease = Tile(selection.Present(arranged, ["inbox"]), "inbox").Bounds;
        Assert.Equal(beforeRelease, afterRelease);
        Assert.True(selection.Advance(0.06 + TileSelection.ReleaseDurationSeconds));
        Assert.Equal(tile.Bounds, Tile(selection.Present(arranged, ["inbox"]), "inbox").Bounds);
    }

    [Fact]
    public void MovingOffPressedTileStartsReleaseAndReturningDoesNotRearmPress()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame arranged = Arrange(adapter, itemCount: 1);
        var selection = new TileSelection();
        ArrangedElement tile = Tile(arranged, "inbox");
        int centerX = Pixel(tile.Bounds.X + tile.Bounds.Width / 2, 96);
        int centerY = Pixel(tile.Bounds.Y + tile.Bounds.Height / 2, 96);
        ElementFrame hittable = selection.Present(arranged, ["inbox"]);

        Assert.True(selection.PointerDown(hittable, centerX, centerY, 96, 0, preserveSelection: false));
        Assert.True(selection.PointerMoved(hittable, -1, -1, 96, 0.02));
        Assert.Null(selection.PointerPressedId);
        Assert.True(selection.IsAnimating);
        Assert.False(selection.PointerMoved(hittable, centerX, centerY, 96, 0.03));
        Assert.Null(selection.PointerPressedId);
        Assert.False(selection.PointerUp(0.03));
        Assert.False(selection.PointerCaptureLost(0.03));
        Assert.False(selection.PointerLeft(0.03));
        Assert.True(selection.Advance(0.02 + TileSelection.ReleaseDurationSeconds + 0.001));
        Assert.False(selection.IsAnimating);
        Assert.Equal(tile.Bounds, Tile(selection.Present(arranged, ["inbox"]), "inbox").Bounds);
    }

    [Fact]
    public void KeyboardSelectionEndsHeldPointerFeedbackWithoutAJump()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame arranged = Arrange(adapter, itemCount: 1);
        var selection = new TileSelection();
        ArrangedElement tile = Tile(arranged, "inbox");
        int centerX = Pixel(tile.Bounds.X + tile.Bounds.Width / 2, 96);
        int centerY = Pixel(tile.Bounds.Y + tile.Bounds.Height / 2, 96);

        Assert.True(selection.PointerDown(selection.Present(arranged, ["inbox"]), centerX, centerY, 96, 0,
            preserveSelection: false));
        Assert.True(selection.Advance(TileSelection.PressDurationSeconds));
        DrawRect heldBounds = Tile(selection.Present(arranged, ["inbox"]), "inbox").Bounds;

        Assert.True(selection.Select("inbox", TileSelection.PressDurationSeconds + 0.01));
        Assert.Null(selection.PointerPressedId);
        Assert.Equal(heldBounds,
            Tile(selection.Present(arranged, ["inbox"]), "inbox").Bounds);
        Assert.True(selection.IsAnimating);
    }

    [Fact]
    public void SelectionOutlineHugsPresentedFillWithoutChangingLayoutOrHitGeometry()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame arranged = Arrange(adapter, itemCount: 1);
        DrawCommand[] sourceCommands = arranged.Commands.ToArray();
        ArrangedElement[] sourceElements = arranged.Elements.ToArray();
        ArrangedElement tile = Tile(arranged, "inbox");
        float centerY = tile.Bounds.Y + tile.Bounds.Height / 2;
        var selection = new TileSelection();
        selection.Select("inbox", 0);

        ElementFrame presented = selection.Present(arranged, ["inbox"]);
        RoundedRectangleCommand fill = TileFill(presented, tile);
        RoundedBorderCommand outline = SelectionOutline(presented, tile);
        BorderGeometry geometry = Assert.IsType<BorderGeometry>(
            BorderGeometry.Create(outline.Bounds, outline.Radius, outline.Width));

        Assert.Equal(2, outline.Width);
        Assert.Equal(fill.Bounds.X - outline.Width, outline.Bounds.X);
        Assert.Equal(fill.Bounds.Y - outline.Width, outline.Bounds.Y);
        Assert.Equal(fill.Bounds.Width + 2 * outline.Width, outline.Bounds.Width);
        Assert.Equal(fill.Bounds.Height + 2 * outline.Width, outline.Bounds.Height);
        Assert.Equal(fill.Bounds, geometry.InnerBounds);
        Assert.Equal(NormalizedRadius(fill), geometry.InnerRadius);
        Assert.Null(presented.HitTest(outline.Bounds.X + 0.5f, centerY));
        Assert.Equal(tile.Bounds, Tile(presented, "inbox").Bounds);
        Assert.Equal(sourceCommands, arranged.Commands);
        Assert.Equal(sourceElements, arranged.Elements);
        Assert.Equal(sourceCommands, presented.Commands.Take(sourceCommands.Length));
        Assert.Equal(sourceElements.Select(element => element.Bounds),
            presented.Elements.Select(element => element.Bounds));
    }

    [Fact]
    public void SelectionOutlineUsesPresentedCornerRadiusForTinyTilesAndSkipsZeroTiles()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame arranged = Arrange(adapter, itemCount: 1);
        ArrangedElement tile = Tile(arranged, "inbox");
        DrawRect tinyBounds = new(tile.Bounds.X, tile.Bounds.Y, 0.5f, 0.75f);
        ElementFrame tiny = WithTileBounds(arranged, tile, tinyBounds, radius: 8);
        var selection = new TileSelection();
        selection.Select("inbox", 0);

        ElementFrame presentedTiny = selection.Present(tiny, ["inbox"]);
        RoundedRectangleCommand tinyFill = TileFill(presentedTiny, tile);
        RoundedBorderCommand tinyOutline = SelectionOutline(presentedTiny, Tile(presentedTiny, "inbox"));
        BorderGeometry tinyGeometry = Assert.IsType<BorderGeometry>(
            BorderGeometry.Create(tinyOutline.Bounds, tinyOutline.Radius, tinyOutline.Width));

        Assert.Equal(tinyBounds, tinyGeometry.InnerBounds);
        Assert.Equal(NormalizedRadius(tinyFill), tinyGeometry.InnerRadius);

        selection.Settle();
        ElementFrame zero = WithTileBounds(arranged, tile, tinyBounds with { Width = 0, Height = 0 }, radius: 8);
        ElementFrame presentedZero = selection.Present(zero, ["inbox"]);

        Assert.Null(Tile(presentedZero, "inbox").Options.Interaction);
        Assert.DoesNotContain(presentedZero.CommandSources.Zip(presentedZero.Commands), pair =>
            pair.First.ElementPath == tile.Path && pair.Second is RoundedBorderCommand);
    }

    [Fact]
    public void RepeatedClickRestartsFromCurrentScaleWithoutJumping()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame arranged = Arrange(adapter, itemCount: 1);
        var selection = new TileSelection();
        selection.Select("inbox", 0);
        Assert.True(selection.Advance(0.045));
        ElementFrame beforeRepeat = selection.Present(arranged, ["inbox"]);
        DrawRect currentBounds = Tile(beforeRepeat, "inbox").Bounds;
        int centerX = Pixel(currentBounds.X + currentBounds.Width / 2, 96);
        int centerY = Pixel(currentBounds.Y + currentBounds.Height / 2, 96);

        Assert.True(selection.PointerDown(beforeRepeat, centerX, centerY, 96, 0.045, preserveSelection: false));
        ElementFrame restarted = selection.Present(arranged, ["inbox"]);

        Assert.Equal(currentBounds, Tile(restarted, "inbox").Bounds);
        Assert.True(selection.IsAnimating);
        Assert.True(selection.Advance(0.12));
        Assert.True(Tile(selection.Present(arranged, ["inbox"]), "inbox").Bounds.Width <
                    Tile(arranged, "inbox").Bounds.Width);
    }

    [Fact]
    public void PulsesOnDifferentItemsRunIndependently()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame arranged = Arrange(adapter, itemCount: 2);
        var selection = new TileSelection();

        selection.Select("inbox", 0);
        selection.Select("japanese", 0.06);
        Assert.True(selection.Advance(0.12));
        ElementFrame presented = selection.Present(arranged, TwoTileIds);

        float inboxScale = Tile(presented, "inbox").Bounds.Width / Tile(arranged, "inbox").Bounds.Width;
        float japaneseScale = Tile(presented, "japanese").Bounds.Width / Tile(arranged, "japanese").Bounds.Width;
        Assert.NotEqual(inboxScale, japaneseScale);
        Assert.True(selection.IsAnimating);
        Assert.Equal("japanese", selection.SelectedId);
    }

    [Fact]
    public void PresentedHitRegionsFollowReflowAndKeepStableSelectionAcrossPathChanges()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame original = Arrange(adapter, itemCount: 2);
        ElementFrame reversed = Arrange(adapter, reverseOrder: true, itemCount: 2);
        ElementFrame compact = Arrange(adapter, reverseOrder: true, spacious: false, itemCount: 2);
        var selection = new TileSelection();
        var reflow = new ItemReflow();
        selection.Select("inbox", 0);
        reflow.Retarget(original, reversed, TwoTileIds, 0);
        Assert.True(selection.Advance(0.1));
        Assert.True(reflow.Advance(0.1));
        ElementFrame reordered = selection.Present(reflow.Present(reversed, TwoTileIds), TwoTileIds);
        ArrangedElement movedInbox = Tile(reordered, "inbox");

        Assert.NotEqual(Tile(original, "inbox").Path, movedInbox.Path);
        Assert.Equal("inbox", selection.HitTestId(reordered,
            Pixel(movedInbox.Bounds.X + movedInbox.Bounds.Width / 2, 144),
            Pixel(movedInbox.Bounds.Y + movedInbox.Bounds.Height / 2, 144), 144));
        Assert.Equal(Tile(reversed, "add").Bounds, Tile(reordered, "add").Bounds);
        AssertSelectionOutline(reordered, movedInbox);

        reflow.Retarget(reflow.Present(reversed, TwoTileIds), compact, TwoTileIds, 0.1);
        Assert.True(selection.Advance(0.18));
        Assert.True(reflow.Advance(0.18));
        ElementFrame respaced = selection.Present(reflow.Present(compact, TwoTileIds), TwoTileIds);
        ArrangedElement respacedInbox = Tile(respaced, "inbox");
        Assert.Equal("inbox", selection.SelectedId);
        Assert.Equal("inbox", selection.HitTestId(respaced,
            Pixel(respacedInbox.Bounds.X + respacedInbox.Bounds.Width / 2, 96),
            Pixel(respacedInbox.Bounds.Y + respacedInbox.Bounds.Height / 2, 96), 96));
        AssertSelectionOutline(respaced, respacedInbox);
    }

    [Fact]
    public void OnlyVisibleActiveRoundedTileRootsAreInteractiveAndTopmostWins()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame arranged = Arrange(adapter, itemCount: 2);
        ArrangedElement inbox = Tile(arranged, "inbox");
        ArrangedElement japanese = Tile(arranged, "japanese");
        ArrangedElement[] overlappedElements = arranged.Elements
            .Select(element => element.Path == japanese.Path ? element with { Bounds = inbox.Bounds } : element)
            .ToArray();
        ElementFrame overlapped = arranged with { Elements = Array.AsReadOnly(overlappedElements) };
        var selection = new TileSelection();
        ElementFrame interactive = selection.Present(overlapped, TwoTileIds);
        ArrangedElement topmost = interactive.Elements
            .Where(element => TwoTileIds.Contains(element.Id) && element.Bounds == inbox.Bounds)
            .Last();
        int x = Pixel(inbox.Bounds.X + inbox.Bounds.Width / 2, 96);
        int y = Pixel(inbox.Bounds.Y + inbox.Bounds.Height / 2, 96);

        Assert.Equal(topmost.Id, selection.HitTestId(interactive, x, y, 96));

        ElementFrame empty = Arrange(adapter, itemCount: 0);
        ElementFrame noTiles = selection.Present(empty, []);
        Assert.DoesNotContain(noTiles.Elements,
            element => element.Options.Interaction?.Action == TileSelection.InteractionAction);
        Assert.Null(selection.HitTestId(noTiles, x, y, 96));

        var budding = new BuddingItems();
        Assert.True(budding.TryAdd(0));
        string tilePath = Tile(arranged, "inbox").Path;
        ElementFrame zeroProgress = budding.Present(arranged, [tilePath]);
        ElementFrame zeroPresented = selection.Present(zeroProgress, ["inbox"]);
        Assert.Null(Tile(zeroPresented, "inbox").Options.Interaction);
        Assert.Null(selection.HitTestId(zeroPresented, x, y, 96));

        Assert.True(budding.Advance(0.25));
        ElementFrame buddingFrame = selection.Present(budding.Present(arranged, [tilePath]), ["inbox"]);
        ArrangedElement buddingTile = Tile(buddingFrame, "inbox");
        Assert.Equal("inbox", selection.HitTestId(buddingFrame,
            Pixel(buddingTile.Bounds.X + buddingTile.Bounds.Width / 2, 96),
            Pixel(buddingTile.Bounds.Y + buddingTile.Bounds.Height / 2, 96), 96));
    }

    [Fact]
    public void BackgroundClearsSelectionButtonsPreserveItAndRemovalRetentionClearsIt()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame arranged = Arrange(adapter, itemCount: 2);
        var selection = new TileSelection();
        ElementFrame interactive = selection.Present(arranged, TwoTileIds);
        selection.Select("inbox", 0);
        ArrangedElement add = Tile(interactive, "add");

        Assert.False(selection.PointerDown(interactive, Pixel(add.Bounds.X + add.Bounds.Width / 2, 96),
            Pixel(add.Bounds.Y + add.Bounds.Height / 2, 96), 96, 0.05, preserveSelection: true));
        Assert.Equal("inbox", selection.SelectedId);
        Assert.True(selection.PointerDown(interactive, -1, -1, 96, 0.06, preserveSelection: false));
        Assert.Null(selection.SelectedId);

        ArrangedElement inbox = Tile(interactive, "inbox");
        Assert.True(selection.PointerDown(interactive,
            Pixel(inbox.Bounds.X + inbox.Bounds.Width / 2, 96),
            Pixel(inbox.Bounds.Y + inbox.Bounds.Height / 2, 96), 96, 0.1, preserveSelection: false));
        Assert.Equal("inbox", selection.PointerPressedId);
        Assert.True(selection.RetainItems(["japanese"]));
        Assert.Null(selection.PointerPressedId);
        Assert.Null(selection.SelectedId);
        Assert.False(selection.IsAnimating);
        Assert.True(selection.Select("japanese", 0.2));
        Assert.True(selection.Clear());
        Assert.Null(selection.SelectedId);
        Assert.False(selection.IsAnimating);
    }

    [Fact]
    public void SettlingPulsesKeepsSelectionAndCompletionRequestsFinalFrame()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame arranged = Arrange(adapter, itemCount: 1);
        var selection = new TileSelection();
        selection.Select("inbox", 0);
        Assert.True(selection.Advance(TileSelection.PulseDurationSeconds));
        Assert.False(selection.IsAnimating);
        Assert.False(selection.Advance(TileSelection.PulseDurationSeconds + 0.01));
        Assert.Equal("inbox", selection.SelectedId);
        Assert.Equal(Tile(arranged, "inbox").Bounds,
            Tile(selection.Present(arranged, ["inbox"]), "inbox").Bounds);

        selection.Select("inbox", 0.4);
        Assert.True(selection.Settle());
        Assert.False(selection.IsAnimating);
        Assert.Equal("inbox", selection.SelectedId);
        Assert.False(selection.Settle());
        Assert.True(selection.Clear());
        Assert.Null(selection.SelectedId);
    }

    [Fact]
    public void InvalidIDsTimesAndDuplicateActiveItemsAreRejected()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame arranged = Arrange(adapter, itemCount: 1);
        var selection = new TileSelection();

        Assert.Throws<ArgumentException>(() => selection.Select(" ", 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => selection.Select("inbox", double.NaN));
        selection.Select("inbox", 0);
        Assert.True(selection.Advance(0.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => selection.Advance(0.05));
        Assert.Throws<ArgumentOutOfRangeException>(() => selection.Select("inbox", 0.05));
        Assert.Throws<ArgumentException>(() => selection.Present(arranged, ["inbox", "inbox"]));
        Assert.Throws<ArgumentException>(() => selection.Present(arranged, ["missing"]));
    }

    private static ElementFrame Arrange(ClayLayoutAdapter adapter, bool reverseOrder = false,
        bool spacious = true, int itemCount = 6) =>
        adapter.Arrange(LayoutExperiment.BuildDescription(showRemoveButton: true, reverseOrder: reverseOrder,
            spacious: spacious, itemCount: itemCount), 1000, 420);

    private static ArrangedElement Tile(ElementFrame frame, string id) =>
        Assert.Single(frame.Elements, element => element.Id == id);

    private static RoundedRectangleCommand TileFill(ElementFrame frame, ArrangedElement tile) =>
        Assert.IsType<RoundedRectangleCommand>(frame.Commands.Zip(frame.CommandSources)
            .Where(pair => pair.Second.ElementPath == tile.Path)
            .Select(pair => pair.First)
            .First(command => command is RoundedRectangleCommand));

    private static RoundedBorderCommand SelectionOutline(ElementFrame frame, ArrangedElement tile) =>
        Assert.IsType<RoundedBorderCommand>(frame.Commands.Zip(frame.CommandSources)
            .Where(pair => pair.Second.ElementPath == tile.Path)
            .Select(pair => pair.First)
            .Last(command => command is RoundedBorderCommand));

    private static ElementFrame WithTileBounds(ElementFrame frame, ArrangedElement tile, DrawRect bounds, float radius)
    {
        ArrangedElement[] elements = frame.Elements
            .Select(element => element.Path == tile.Path ? element with { Bounds = bounds } : element)
            .ToArray();
        DrawCommand[] commands = frame.Commands
            .Select((command, index) => frame.CommandSources[index].ElementPath == tile.Path &&
                                       command is RoundedRectangleCommand fill
                ? fill with { Bounds = bounds, Radius = radius }
                : command)
            .ToArray();
        return frame with { Elements = Array.AsReadOnly(elements), Commands = Array.AsReadOnly(commands) };
    }

    private static float NormalizedRadius(RoundedRectangleCommand fill) =>
        Math.Min(fill.Radius, Math.Min(fill.Bounds.Width, fill.Bounds.Height) / 2);

    private static int Pixel(float logical, uint dpi) => (int)MathF.Round(logical * dpi / 96f);

    private static void AssertSelectionOutline(ElementFrame frame, ArrangedElement tile)
    {
        RoundedRectangleCommand fill = TileFill(frame, tile);
        RoundedBorderCommand outline = SelectionOutline(frame, tile);
        BorderGeometry geometry = Assert.IsType<BorderGeometry>(
            BorderGeometry.Create(outline.Bounds, outline.Radius, outline.Width));
        Assert.Equal(2, outline.Width);
        Assert.Equal(fill.Bounds, geometry.InnerBounds);
        Assert.Equal(NormalizedRadius(fill), geometry.InnerRadius);
    }
}