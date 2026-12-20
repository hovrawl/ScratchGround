using ScratchGround;
using ScratchGround.Dock;

namespace ScratchGround.Tests;

public sealed class DockInteractionTests
{
    private static readonly string[] TileIds = ["inbox", "japanese", "arabic", "greek", "cyrillic", "emoji"];

    [Fact]
    public void AddBudsIntoPlaceAndReturnsToAnIdleFrame()
    {
        var scene = new DockScene();
        using var adapter = new ClayLayoutAdapter(new Measuring());

        Assert.True(scene.Activate("add", 0));
        Assert.True(scene.HasActiveAnimations);
        ElementFrame start = Present(scene, adapter);
        float startWidth = Tile(start, "inbox").Bounds.Width;

        scene.AdvanceAnimations(0.15);
        ElementFrame middle = Present(scene, adapter);
        Assert.True(Tile(middle, "inbox").Bounds.Width > startWidth);

        scene.AdvanceAnimations(0.3);
        ElementFrame settled = Present(scene, adapter);
        Assert.False(scene.HasActiveAnimations);
        Assert.True(Tile(settled, "inbox").Bounds.Width > Tile(middle, "inbox").Bounds.Width);
    }

    [Fact]
    public void SpacingReflowUsesPresentedBoundsForHitTestingAndStopsAtTarget()
    {
        var scene = new DockScene();
        using var adapter = new ClayLayoutAdapter(new Measuring());
        for (int count = 0; count < 3; count++)
        {
            Assert.True(scene.Activate("add", 0));
        }

        scene.AdvanceAnimations(0.3);
        ElementFrame original = Present(scene, adapter);
        DrawRect originalMiddle = Tile(original, "japanese").Bounds;

        Assert.True(scene.HandleInput(Key(WindowsUiKey.P, 0.3)));
        ElementFrame reflowStart = Present(scene, adapter);
        Assert.Equal(originalMiddle, Tile(reflowStart, "japanese").Bounds);
        Assert.True(scene.HasActiveAnimations);

        scene.AdvanceAnimations(0.45);
        ElementFrame reflowing = Present(scene, adapter);
        ArrangedElement movingTile = Tile(reflowing, "japanese");
        ArrangedElement hit = Assert.IsType<ArrangedElement>(
            reflowing.HitTest(movingTile.Bounds.X + movingTile.Bounds.Width / 2,
                movingTile.Bounds.Y + movingTile.Bounds.Height / 2));
        Assert.Equal("tile:japanese", hit.Options.Interaction?.Action);

        scene.AdvanceAnimations(0.6);
        ElementFrame settled = Present(scene, adapter);
        Assert.False(scene.HasActiveAnimations);
        Assert.NotEqual(originalMiddle, Tile(settled, "japanese").Bounds);
    }

    [Theory]
    [InlineData(WindowsUiKey.P)]
    [InlineData(WindowsUiKey.R)]
    [InlineData(WindowsUiKey.L)]
    public void LayoutCommandFrameStartsReflowAndAnimationCanContinue(WindowsUiKey key)
    {
        var scene = new DockScene();
        using var adapter = new ClayLayoutAdapter(new Measuring());
        for (int count = 0; count < 3; count++)
        {
            Assert.True(scene.Activate("add", 0));
        }

        scene.AdvanceAnimations(0.3);
        ElementFrame baseline = Present(scene, adapter);
        Assert.False(scene.HasActiveAnimations);

        Assert.True(scene.HandleInput(Key(key, 0.3)));
        Assert.False(scene.HasActiveAnimations);
        ElementFrame afterLayoutCommand = Present(scene, adapter);
        if (key == WindowsUiKey.P)
        {
            Assert.True(scene.HasActiveAnimations);
            AssertRectClose(Tile(baseline, "japanese").Bounds, Tile(afterLayoutCommand, "japanese").Bounds);

            scene.AdvanceAnimations(0.45);
            ElementFrame middle = Present(scene, adapter);
            Assert.True(scene.HasActiveAnimations);
            Assert.NotEqual(Tile(afterLayoutCommand, "japanese").Bounds, Tile(middle, "japanese").Bounds);

            DrawRect beforeReverse = Tile(middle, "inbox").Bounds;
            Assert.True(scene.HandleInput(Key(WindowsUiKey.P, 0.45)));
            ElementFrame afterReverse = Present(scene, adapter);
            AssertRectClose(beforeReverse, Tile(afterReverse, "inbox").Bounds);
            Assert.True(scene.HasActiveAnimations);

            scene.AdvanceAnimations(0.6);
            Present(scene, adapter);
            scene.AdvanceAnimations(0.76);
            ElementFrame settled = Present(scene, adapter);
            Assert.False(scene.HasActiveAnimations);
            AssertRectClose(Tile(baseline, "inbox").Bounds, Tile(settled, "inbox").Bounds);
        }
        else
        {
            Assert.False(scene.HasActiveAnimations);
        }

        double now = key == WindowsUiKey.P ? 0.76 : 0.3;
        Assert.True(scene.HandleInput(Key(WindowsUiKey.O, now)));
        ElementFrame start = Present(scene, adapter);
        Assert.True(scene.HasActiveAnimations);
        scene.AdvanceAnimations(now + 0.15);
        ElementFrame moving = Present(scene, adapter);
        Assert.True(scene.HasActiveAnimations);
        Assert.NotEqual(Tile(start, "inbox").Bounds, Tile(moving, "inbox").Bounds);

        now += 0.31;
        scene.AdvanceAnimations(now);
        Present(scene, adapter);
        Assert.False(scene.HasActiveAnimations);

        Assert.True(scene.Activate("remove", now));
        Present(scene, adapter);
        Assert.True(scene.HasActiveAnimations);
        scene.AdvanceAnimations(now + 0.5);
        Present(scene, adapter);
        Assert.False(scene.HasActiveAnimations);

        now += 0.5;
        Assert.True(scene.Activate("add", now));
        Present(scene, adapter);
        Assert.True(scene.HasActiveAnimations);
        scene.AdvanceAnimations(now + 0.3);
        Present(scene, adapter);
        Assert.False(scene.HasActiveAnimations);
    }

    [Fact]
    public void RapidRemoveAddAndResetKeepLogicalItemsMatchedToTheirVisuals()
    {
        var scene = new DockScene();
        using var adapter = new ClayLayoutAdapter(new Measuring());
        double now = 0;

        for (int count = 0; count < TileIds.Length; count++)
        {
            Assert.True(scene.Activate("add", now));
            Assert.Equal(5 + (count + 1) * 2, InteractiveCount(scene, adapter));
            now += 0.01;
        }

        Assert.False(scene.Activate("add", now));

        for (int count = TileIds.Length - 1; count >= 0; count--)
        {
            Assert.True(scene.Activate("remove", now));
            Assert.Equal(5 + count * 2, InteractiveCount(scene, adapter));
            now += 0.01;
        }

        Assert.False(scene.Activate("remove", now));
        Assert.True(scene.Activate("add", now));
        Assert.True(scene.Activate("add", now + 0.01));
        now += 0.02;
        Assert.True(scene.Activate("reset", now));
        Assert.Equal(5, InteractiveCount(scene, adapter));
        Assert.True(scene.Activate("add", now + 0.01));
        Assert.True(scene.Activate("add", now + 0.02));
        Assert.True(scene.Activate("remove", now + 0.03));
        Assert.True(scene.Activate("add", now + 0.04));

        scene.AdvanceAnimations(now + 0.5);
        ElementFrame settled = Present(scene, adapter);
        Assert.Equal(new[] { "inbox", "japanese" },
            settled.Elements.Where(element => element.Options.Interaction?.Action.StartsWith("tile:",
                    StringComparison.Ordinal) == true)
                .Select(element => element.Options.Interaction!.Value.Action[5..]));
        Assert.Equal(new[] { "inbox", "japanese" },
            settled.Elements.Where(element => TileIds.Contains(element.Id, StringComparer.Ordinal) &&
                                              element.Options.Background is not null)
                .Select(element => element.Id));
        Assert.False(scene.HasActiveAnimations);
    }

    [Fact]
    public void ReversingOrderMidReflowRetargetsFromTheCurrentlyPresentedBounds()
    {
        var scene = new DockScene();
        using var adapter = new ClayLayoutAdapter(new Measuring());
        for (int count = 0; count < 3; count++)
        {
            Assert.True(scene.Activate("add", 0));
        }

        scene.AdvanceAnimations(0.3);
        Present(scene, adapter);
        Assert.True(scene.HandleInput(Key(WindowsUiKey.P, 0.3)));
        Present(scene, adapter);
        scene.AdvanceAnimations(0.45);
        ElementFrame beforeReverse = Present(scene, adapter);
        Dictionary<string, DrawRect> boundsBefore = TileIds.Take(3)
            .ToDictionary(id => id, id => Tile(beforeReverse, id).Bounds, StringComparer.Ordinal);

        Assert.True(scene.HandleInput(Key(WindowsUiKey.O, 0.45)));
        ElementFrame afterReverse = Present(scene, adapter);
        foreach (string id in TileIds.Take(3))
        {
            AssertRectClose(boundsBefore[id], Tile(afterReverse, id).Bounds);
        }

        scene.AdvanceAnimations(0.75);
        ElementFrame settled = Present(scene, adapter);
        Assert.False(scene.HasActiveAnimations);
        Assert.NotEqual(boundsBefore["inbox"], Tile(settled, "inbox").Bounds);
        Assert.NotEqual(boundsBefore["arabic"], Tile(settled, "arabic").Bounds);
    }

    [Fact]
    public void ButtonHighlightClearsWhenPointerLeaves()
    {
        var scene = new DockScene();
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame resting = Present(scene, adapter);
        ArrangedElement add = resting.Elements.Single(element => element.Id == "add");
        DrawColor restingBorder = add.Options.Border!.Value.Color;

        Assert.True(scene.HandleInput(Pointer(WindowsUiInputKind.PointerMoved, resting, add.Path, 0)));
        ElementFrame hovered = adapter.Arrange(scene.Describe(), 1120, 720);
        Assert.NotEqual(restingBorder, hovered.Elements.Single(element => element.Id == "add").Options.Border!.Value.Color);

        Assert.True(scene.HandleInput(Pointer(WindowsUiInputKind.PointerLeft, hovered, null, 0.01)));
        ElementFrame left = adapter.Arrange(scene.Describe(), 1120, 720);
        Assert.Equal(restingBorder, left.Elements.Single(element => element.Id == "add").Options.Border!.Value.Color);
    }

    [Fact]
    public void TileGroupIsOneTabStopAndArrowNavigationSelectsItsFocusedTile()
    {
        var scene = new DockScene();
        using var adapter = new ClayLayoutAdapter(new Measuring());
        for (int count = 0; count < 3; count++)
        {
            Assert.True(scene.Activate("add", 0));
        }

        scene.AdvanceAnimations(0.3);
        for (int index = 0; index < 5; index++)
        {
            Assert.True(scene.HandleInput(Key(WindowsUiKey.Tab, 0.3)));
        }

        ElementFrame firstFocus = adapter.Arrange(scene.Describe(), 1120, 720);
        Assert.NotNull(Tile(firstFocus, "inbox").Options.Border);
        Assert.Null(Tile(firstFocus, "japanese").Options.Border);

        Assert.True(scene.HandleInput(Key(WindowsUiKey.Right, 0.3)));
        ElementFrame secondFocus = adapter.Arrange(scene.Describe(), 1120, 720);
        Assert.Null(Tile(secondFocus, "inbox").Options.Border);
        Assert.NotNull(Tile(secondFocus, "japanese").Options.Border);

        Assert.True(scene.HandleInput(Key(WindowsUiKey.Enter, 0.3)));
        Assert.True(scene.HasActiveAnimations);
        scene.AdvanceAnimations(0.35);
        ElementFrame selected = Present(scene, adapter);
        Assert.True(Tile(selected, "japanese").Bounds.Width < Tile(secondFocus, "japanese").Bounds.Width);

        Assert.True(scene.HandleInput(Key(WindowsUiKey.Escape, 0.4)));
        Assert.True(scene.WantsDismiss);
        Assert.False(scene.WantsClose);
    }

    [Fact]
    public void PressHoldsThenReleaseAndMoveOffCompletesWithoutRearming()
    {
        var scene = new DockScene();
        using var adapter = new ClayLayoutAdapter(new Measuring());
        Assert.True(scene.Activate("add", 0));
        scene.AdvanceAnimations(0.3);
        ElementFrame resting = Present(scene, adapter);
        ArrangedElement tile = Tile(resting, "inbox");

        Assert.True(scene.HandleInput(Pointer(WindowsUiInputKind.PointerDown, resting, tile.Path, 0.4)));
        scene.AdvanceAnimations(0.55);
        ElementFrame held = Present(scene, adapter);
        Assert.False(scene.HasActiveAnimations);
        Assert.True(Tile(held, "inbox").Bounds.Width < tile.Bounds.Width);

        Assert.True(scene.HandleInput(Pointer(WindowsUiInputKind.PointerMoved, held, null, 0.55)));
        Assert.True(scene.HasActiveAnimations);
        scene.HandleInput(Pointer(WindowsUiInputKind.PointerMoved, held, tile.Path, 0.56));
        scene.AdvanceAnimations(0.86);
        ElementFrame released = Present(scene, adapter);

        Assert.False(scene.HasActiveAnimations);
        Assert.Equal(tile.Bounds.Width, Tile(released, "inbox").Bounds.Width, 3);
    }

    [Fact]
    public void RapidRemovalsFinishIndependentlyAndTheNextAddCanRecover()
    {
        var scene = new DockScene();
        using var adapter = new ClayLayoutAdapter(new Measuring());
        for (int count = 0; count < 6; count++)
        {
            Assert.True(scene.Activate("add", 0));
        }

        scene.AdvanceAnimations(0.3);
        for (int count = 0; count < 6; count++)
        {
            Assert.True(scene.Activate("remove", 0.3));
        }

        Assert.Equal(0, scene.ItemCount);
        scene.AdvanceAnimations(0.6);
        ElementFrame empty = Present(scene, adapter);
        Assert.DoesNotContain(empty.Elements, element => IsTile(element) && element.Options.Background is not null);

        Assert.True(scene.Activate("add", 0.6));
        Assert.Equal(1, scene.ItemCount);
        ElementFrame recovered = Present(scene, adapter);
        Assert.Equal(new[] { "inbox" }, recovered.Elements
            .Where(element => IsTile(element) && element.Options.Background is not null)
            .Select(element => element.Id));
    }

    [Fact]
    public void PartialOrderReversalKeepsTheSameLogicalItemsAndMovesTheirPositions()
    {
        var scene = new DockScene();
        using var adapter = new ClayLayoutAdapter(new Measuring());
        Assert.True(scene.Activate("add", 0));
        Assert.True(scene.Activate("add", 0));
        scene.AdvanceAnimations(0.3);

        ElementFrame original = Present(scene, adapter);
        Assert.True(Tile(original, "inbox").Bounds.X < Tile(original, "japanese").Bounds.X);

        Assert.True(scene.HandleInput(Key(WindowsUiKey.O, 0.3)));
        ElementFrame reversed = Present(scene, adapter);
        Assert.Equal(new[] { "inbox", "japanese" }, reversed.Elements
            .Where(element => IsTile(element) && element.Options.Background is not null)
            .Select(element => element.Id)
            .OrderBy(id => id, StringComparer.Ordinal));

        scene.AdvanceAnimations(0.6);
        reversed = Present(scene, adapter);
        Assert.True(Tile(reversed, "japanese").Bounds.X < Tile(reversed, "inbox").Bounds.X);
    }

    [Fact]
    public void ReflowDoesNotCompoundAnActivePressScale()
    {
        var scene = new DockScene();
        using var adapter = new ClayLayoutAdapter(new Measuring());
        Assert.True(scene.Activate("add", 0));
        Assert.True(scene.Activate("add", 0));
        scene.AdvanceAnimations(0.3);
        ElementFrame resting = Present(scene, adapter);
        ArrangedElement tile = Tile(resting, "japanese");

        Assert.True(scene.HandleInput(Pointer(WindowsUiInputKind.PointerDown, resting, tile.Path, 0.3)));
        scene.AdvanceAnimations(0.45);
        ElementFrame pressed = Present(scene, adapter);
        DrawRect pressedBounds = Tile(pressed, "japanese").Bounds;

        Assert.True(scene.HandleInput(Key(WindowsUiKey.O, 0.45)));
        ElementFrame reflowStart = Present(scene, adapter);
        Assert.Equal(pressedBounds, Tile(reflowStart, "japanese").Bounds);
    }

    [Fact]
    public void EscapeRequestsDismissalAndFocusLossReleasesHeldTilePress()
    {
        var scene = new DockScene();
        using var adapter = new ClayLayoutAdapter(new Measuring());
        Assert.True(scene.Activate("add", 0));
        scene.AdvanceAnimations(0.3);
        ElementFrame resting = Present(scene, adapter);
        ArrangedElement tile = Tile(resting, "inbox");

        Assert.True(scene.HandleInput(Pointer(WindowsUiInputKind.PointerDown, resting, tile.Path, 0.3)));
        scene.AdvanceAnimations(0.45);
        Assert.False(scene.HasActiveAnimations);

        Assert.True(scene.HandleInput(Key(WindowsUiKey.Escape, 0.45)));
        Assert.True(scene.WantsDismiss);
        Assert.False(scene.WantsClose);
        Assert.True(scene.HandleInput(Pointer(WindowsUiInputKind.FocusLost, resting, null, 0.46)));
        Assert.True(scene.HasActiveAnimations);

        scene.ClearDismissRequest();
        scene.AdvanceAnimations(0.76);
        Assert.False(scene.WantsDismiss);
        Assert.False(scene.WantsClose);
        Assert.False(scene.HasActiveAnimations);
    }

    private static ElementFrame Present(DockScene scene, ClayLayoutAdapter adapter) =>
        scene.PresentFrame(adapter.Arrange(scene.Describe(), 1120, 720));

    private static int InteractiveCount(DockScene scene, ClayLayoutAdapter adapter) =>
        adapter.Arrange(scene.Describe(), 1120, 720)
            .Elements.Count(element => element.Options.Interaction is not null);

    private static void AssertRectClose(DrawRect expected, DrawRect actual)
    {
        Assert.Equal(expected.X, actual.X, 2);
        Assert.Equal(expected.Y, actual.Y, 2);
        Assert.Equal(expected.Width, actual.Width, 2);
        Assert.Equal(expected.Height, actual.Height, 2);
    }

    private static ArrangedElement Tile(ElementFrame frame, string id) =>
        Assert.Single(frame.Elements, element => element.Id == id && element.Options.Background is not null);

    private static bool IsTile(ArrangedElement element) => TileIds.Contains(element.Id, StringComparer.Ordinal);

    private static WindowsUiInputEvent Key(WindowsUiKey key, double timeSeconds) => new(
        WindowsUiInputKind.KeyDown, null, null, key, 0, 0, 96, timeSeconds);

    private static WindowsUiInputEvent Pointer(
        WindowsUiInputKind kind,
        ElementFrame frame,
        string? path,
        double timeSeconds) => new(kind, frame, path, null, 0, 0, 96, timeSeconds);

    private sealed class Measuring : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 7, 22);

        public TextSize Measure(string text, TextStyle style, TextShape shape) =>
            new(MathF.Min(text.Length * 7, shape.MaxWidth), 22);
    }
}