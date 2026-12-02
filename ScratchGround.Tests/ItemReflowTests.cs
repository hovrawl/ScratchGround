using ScratchGround;

namespace ScratchGround.Tests;

public class ItemReflowTests
{
    private static readonly string[] AllTileIds = ["inbox", "japanese", "arabic", "greek", "cyrillic", "emoji"];

    private sealed class Measuring : ITextMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 10, 20);
    }

    [Fact]
    public void ReflowMovesStableIDsAcrossRowsAndTranslatesTheirDrawingSubtrees()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame original = Arrange(adapter, reverseOrder: false, itemCount: 6);
        ElementFrame reversed = Arrange(adapter, reverseOrder: true, itemCount: 6);
        var reflow = new ItemReflow();
        ArrangedElement inboxBefore = Tile(original, "inbox");
        ArrangedElement inboxTarget = Tile(reversed, "inbox");
        Assert.NotEqual(inboxBefore.Path, inboxTarget.Path);

        reflow.Retarget(original, reversed, AllTileIds, 0);

        Assert.True(reflow.IsAnimating);
        ElementFrame starting = reflow.Present(reversed, AllTileIds);
        Assert.Equal(inboxBefore.Bounds.X, Tile(starting, "inbox").Bounds.X);
        Assert.Equal(inboxBefore.Bounds.Y, Tile(starting, "inbox").Bounds.Y);
        Assert.Equal(AddTarget(reversed).Bounds, AddTarget(starting).Bounds);
        Assert.Equal(AddTarget(reversed).Path, starting.HitTest(
            AddTarget(starting).Bounds.X + AddTarget(starting).Bounds.Width / 2,
            AddTarget(starting).Bounds.Y + AddTarget(starting).Bounds.Height / 2)?.Path);

        Assert.True(reflow.Advance(ItemReflow.DurationSeconds / 2));
        ElementFrame midway = reflow.Present(reversed, AllTileIds);
        ArrangedElement inboxMidway = Tile(midway, "inbox");
        Assert.InRange(inboxMidway.Bounds.X,
            Math.Min(inboxBefore.Bounds.X, inboxTarget.Bounds.X), Math.Max(inboxBefore.Bounds.X, inboxTarget.Bounds.X));
        Assert.InRange(inboxMidway.Bounds.Y,
            Math.Min(inboxBefore.Bounds.Y, inboxTarget.Bounds.Y), Math.Max(inboxBefore.Bounds.Y, inboxTarget.Bounds.Y));
        Assert.NotEqual(inboxTarget.Bounds.X, inboxMidway.Bounds.X);

        TextBoxCommand midLabel =
            Assert.Single(midway.Commands.OfType<TextBoxCommand>(), command => command.Text == "Inbox");
        TextBoxCommand targetLabel =
            Assert.Single(reversed.Commands.OfType<TextBoxCommand>(), command => command.Text == "Inbox");
        Assert.Equal(inboxMidway.Bounds.X - inboxTarget.Bounds.X, midLabel.Bounds.X - targetLabel.Bounds.X, 1e-3f);

        Assert.True(reflow.Advance(ItemReflow.DurationSeconds));
        Assert.False(reflow.IsAnimating);
        ElementFrame settled = reflow.Present(reversed, AllTileIds);
        Assert.Equal(inboxTarget.Bounds, Tile(settled, "inbox").Bounds);
        Assert.Equal(targetLabel.Bounds, Assert.Single(settled.Commands.OfType<TextBoxCommand>(),
            command => command.Text == "Inbox").Bounds);
    }

    [Fact]
    public void RapidReversalStartsFromCurrentPresentedPosition()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame original = Arrange(adapter, reverseOrder: false, itemCount: 3);
        ElementFrame reversed = Arrange(adapter, reverseOrder: true, itemCount: 3);
        var reflow = new ItemReflow();
        reflow.Retarget(original, reversed, AllTileIds.Take(3).ToArray(), 0);
        reflow.Advance(.12);
        ElementFrame beforeReverse = reflow.Present(reversed, AllTileIds.Take(3).ToArray());

        reflow.Retarget(reversed, original, AllTileIds.Take(3).ToArray(), .12);
        ElementFrame afterReverse = reflow.Present(original, AllTileIds.Take(3).ToArray());

        foreach (string id in AllTileIds.Take(3))
        {
            Assert.Equal(Tile(beforeReverse, id).Bounds.X, Tile(afterReverse, id).Bounds.X, 1e-3f);
            Assert.Equal(Tile(beforeReverse, id).Bounds.Y, Tile(afterReverse, id).Bounds.Y, 1e-3f);
        }

        Assert.True(reflow.IsAnimating);
        reflow.Advance(.42);
        Assert.False(reflow.IsAnimating);
        ElementFrame settled = reflow.Present(original, AllTileIds.Take(3).ToArray());
        Assert.Equal(Tile(original, "inbox").Bounds, Tile(settled, "inbox").Bounds);
    }

    [Fact]
    public void RetargetingTheSameTargetDoesNotRestartTheActiveTransition()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame original = Arrange(adapter, reverseOrder: false, itemCount: 2);
        ElementFrame reversed = Arrange(adapter, reverseOrder: true, itemCount: 2);
        string[] ids = AllTileIds.Take(2).ToArray();
        var reflow = new ItemReflow();
        reflow.Retarget(original, reversed, ids, 0);
        reflow.Advance(.1);
        ElementFrame beforeRetarget = reflow.Present(reversed, ids);

        reflow.Retarget(reversed, reversed, ids, .1);
        ElementFrame afterRetarget = reflow.Present(reversed, ids);

        Assert.Equal(Tile(beforeRetarget, "inbox").Bounds.X, Tile(afterRetarget, "inbox").Bounds.X, 1e-3f);
        Assert.Equal(Tile(beforeRetarget, "japanese").Bounds, Tile(afterRetarget, "japanese").Bounds);
        Assert.True(reflow.Advance(ItemReflow.DurationSeconds));
        Assert.False(reflow.IsAnimating);
    }

    [Fact]
    public void BuddingCanRunAtTheSameTimeAsReflowAndResetClearsBothStates()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame original = Arrange(adapter, reverseOrder: false, itemCount: 1);
        ElementFrame reversed = Arrange(adapter, reverseOrder: true, itemCount: 1);
        string[] ids = ["inbox"];
        var reflow = new ItemReflow();
        var items = new BuddingItems();
        reflow.Retarget(original, reversed, ids, 0);
        Assert.True(items.TryAdd(0));

        Assert.True(reflow.Advance(.15));
        Assert.True(items.Advance(.15));
        ElementFrame moved = reflow.Present(reversed, ids);
        string inboxPath = Tile(reversed, "inbox").Path;
        ElementFrame budding = items.Present(moved, [inboxPath]);
        DrawRect budBounds = Tile(budding, "inbox").Bounds;
        DrawRect movedBounds = Tile(moved, "inbox").Bounds;
        Assert.True(budBounds.Width > 0);
        Assert.Equal(movedBounds.X + movedBounds.Width / 2, budBounds.X + budBounds.Width / 2, 1e-3f);
        Assert.Equal(movedBounds.Y + movedBounds.Height / 2, budBounds.Y + budBounds.Height / 2, 1e-3f);
        Assert.True(reflow.IsAnimating);
        Assert.True(items.IsAnimating);

        Assert.True(items.Reset());
        reflow.Clear();
        Assert.False(items.IsAnimating);
        Assert.False(reflow.IsAnimating);
    }

    [Fact]
    public void AddAndRemoveCanChangeTheActiveSubsetDuringReflow()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame original = Arrange(adapter, reverseOrder: false, itemCount: 2);
        ElementFrame reversedTwo = Arrange(adapter, reverseOrder: true, itemCount: 2);
        var reflow = new ItemReflow();
        var items = new BuddingItems();
        Assert.True(items.TryAdd(0));
        Assert.True(items.TryAdd(0));
        items.Advance(1);
        reflow.Retarget(original, reversedTwo, AllTileIds.Take(2).ToArray(), 1);

        Assert.True(items.TryAdd(1.05));
        ElementFrame reversedThree = Arrange(adapter, reverseOrder: true, itemCount: 3);
        ElementFrame moving = reflow.Present(reversedThree, AllTileIds.Take(3).ToArray());
        Assert.True(reflow.IsAnimating);
        ElementFrame budding = items.Present(moving, ActivePaths(moving, 3));
        Assert.Equal(Tile(budding, "japanese").Bounds, Tile(budding, "arabic").Bounds);

        Assert.True(items.TryRemove(1.16));
        Assert.True(items.Advance(1.3));
        Assert.True(reflow.Advance(1.3));
        Assert.Equal(3, items.Count);
        Assert.False(reflow.IsAnimating);
        Assert.True(items.Advance(1.6));
        Assert.Equal(2, items.Count);
        reflow.RetainItems(AllTileIds.Take(items.Count).ToArray());
        Assert.False(reflow.IsAnimating);
    }

    [Fact]
    public void EmptyAndPartialSubsetsAreSupportedAndClearStopsMotion()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame original = Arrange(adapter, reverseOrder: false, itemCount: 0);
        ElementFrame reversed = Arrange(adapter, reverseOrder: true, itemCount: 0);
        var reflow = new ItemReflow();
        reflow.Retarget(original, reversed, [], 0);
        Assert.False(reflow.IsAnimating);

        original = Arrange(adapter, reverseOrder: false, itemCount: 2);
        reversed = Arrange(adapter, reverseOrder: true, itemCount: 2);
        reflow.Retarget(original, reversed, ["inbox"], 0);
        Assert.True(reflow.IsAnimating);
        Assert.True(reflow.Clear());
        Assert.False(reflow.IsAnimating);
        Assert.False(reflow.Clear());
    }

    [Fact]
    public void ReversedDescriptionKeepsTheCanonicalActiveSubset()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame reversed = Arrange(adapter, reverseOrder: true, itemCount: 2);

        foreach (string id in AllTileIds.Take(2))
        {
            Assert.Contains(reversed.CommandSources, source => source.ElementPath == Tile(reversed, id).Path);
        }

        foreach (string id in AllTileIds.Skip(2))
        {
            Assert.DoesNotContain(reversed.CommandSources, source => source.ElementPath == Tile(reversed, id).Path);
        }
    }

    [Fact]
    public void InvalidTimesAndUnknownOrDuplicateIDsAreRejected()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = Arrange(adapter, reverseOrder: false, itemCount: 1);
        var reflow = new ItemReflow();

        Assert.Throws<ArgumentOutOfRangeException>(() => reflow.Retarget(frame, frame, ["inbox"], double.NaN));
        Assert.Throws<ArgumentException>(() => reflow.Retarget(frame, frame, ["missing"], 0));
        Assert.Throws<ArgumentException>(() => reflow.Retarget(frame, frame, ["inbox", "inbox"], 0));
        reflow.Retarget(frame, frame, ["inbox"], 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => reflow.Advance(-1));
    }

    private static ElementFrame Arrange(ClayLayoutAdapter adapter, bool reverseOrder, int itemCount) =>
        adapter.Arrange(LayoutExperiment.BuildDescription(showRemoveButton: true, reverseOrder: reverseOrder,
            itemCount: itemCount), 1000, 420);

    private static ArrangedElement Tile(ElementFrame frame, string id) =>
        Assert.Single(frame.Elements, element => element.Id == id);

    private static ArrangedElement AddTarget(ElementFrame frame) =>
        Assert.Single(frame.Elements, element => element.Id == "add");

    private static string[] ActivePaths(ElementFrame frame, int itemCount) =>
        AllTileIds.Take(itemCount).Select(id => Tile(frame, id).Path).ToArray();
}