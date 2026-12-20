using ScratchGround;

namespace ScratchGround.Tests;

public class BuddingItemsTests
{
    private const float Tolerance = 1e-3f;

    private sealed class Measuring : ITextMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 10, 20);
    }

    [Fact]
    public void StartsEmptyAndHonorsItsCapacity()
    {
        var items = new BuddingItems(capacity: 2);

        Assert.Equal(0, items.Count);
        Assert.False(items.IsAnimating);
        Assert.False(items.TryRemove(0));
        Assert.True(items.TryAdd(0));
        Assert.True(items.TryAdd(0));
        Assert.False(items.TryAdd(0));
        Assert.Equal(2, items.Count);
        Assert.Equal(0, items.ProgressAt(0));
    }

    [Fact]
    public void RapidAddsOverlapAndEachNewItemStartsAtZeroProgress()
    {
        var items = new BuddingItems();

        Assert.True(items.TryAdd(0));
        Assert.True(items.TryAdd(.1));
        Assert.True(items.TryAdd(.2));

        Assert.Equal(3, items.Count);
        Assert.Equal(.5f, items.ProgressAt(0), Tolerance);
        Assert.Equal(.25f, items.ProgressAt(1), Tolerance);
        Assert.Equal(0, items.ProgressAt(2));
        Assert.True(items.IsAnimating);
    }

    [Fact]
    public void RemoveReversesFromTheCurrentProgressAndAddCanReverseRemoval()
    {
        var items = new BuddingItems();
        items.TryAdd(0);
        items.Advance(DotStrip.DurationSeconds);

        Assert.True(items.TryRemove(DotStrip.DurationSeconds));
        Assert.Equal(1, items.ProgressAt(0));
        Assert.True(items.Advance(DotStrip.DurationSeconds + .1));
        float beforeReverse = items.ProgressAt(0);
        Assert.InRange(beforeReverse, 0, 1);

        Assert.True(items.TryAdd(DotStrip.DurationSeconds + .1));
        Assert.Equal(beforeReverse, items.ProgressAt(0), Tolerance);
        Assert.Equal(1, items.ProgressAt(0) + (1 - beforeReverse), Tolerance);
        Assert.True(items.Advance(DotStrip.DurationSeconds + .5));
        Assert.Equal(1, items.ProgressAt(0), Tolerance);
        Assert.Equal(1, items.Count);
    }

    [Fact]
    public void CompletedRemovalDropsTheItemAndReturnsToIdle()
    {
        var items = new BuddingItems();
        items.TryAdd(0);
        items.Advance(DotStrip.DurationSeconds);
        Assert.True(items.TryRemove(DotStrip.DurationSeconds));

        Assert.True(items.Advance(2 * DotStrip.DurationSeconds));

        Assert.Equal(0, items.Count);
        Assert.False(items.IsAnimating);
    }

    [Fact]
    public void RemovingAnItemAtZeroProgressIsImmediate()
    {
        var items = new BuddingItems();
        items.TryAdd(0);

        Assert.True(items.TryRemove(0));

        Assert.Equal(0, items.Count);
        Assert.False(items.IsAnimating);
    }

    [Fact]
    public void ResetDuringMotionClearsItemsAndAnimationImmediately()
    {
        var items = new BuddingItems();
        items.TryAdd(0);
        items.TryAdd(.1);
        items.Advance(.2);

        Assert.True(items.Reset());

        Assert.Equal(0, items.Count);
        Assert.False(items.IsAnimating);
        Assert.False(items.Reset());
    }

    [Fact]
    public void SettlingKeepsAddsAndCompletesRemovals()
    {
        var items = new BuddingItems();
        items.TryAdd(0);
        items.TryAdd(0);
        items.Advance(DotStrip.DurationSeconds);
        items.TryRemove(DotStrip.DurationSeconds);
        items.Advance(DotStrip.DurationSeconds + .1);

        Assert.True(items.Settle());

        Assert.Equal(1, items.Count);
        Assert.Equal(1, items.ProgressAt(0));
        Assert.False(items.IsAnimating);
    }

    [Fact]
    public void EmptyDescriptionKeepsSixSlotsWithoutTileDrawing()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(LayoutExperiment.BuildDescription(itemCount: 0), 1000, 420);
        string[] tilePaths = TilePaths(frame);

        Assert.Equal(6, tilePaths.Length);
        Assert.DoesNotContain(frame.CommandSources, source => tilePaths.Any(path =>
            source.ElementPath == path || source.ElementPath.StartsWith(path + "/", StringComparison.Ordinal)));
        Assert.All(tilePaths, path => Assert.Contains(frame.Elements, element => element.Path == path));
    }

    [Fact]
    public void FirstAddAndRemovalPresentIntermediateAndFinalFramesBeforeReturningToIdle()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame empty = adapter.Arrange(
            LayoutExperiment.BuildDescription(showRemoveButton: true, itemCount: 0), 1000, 420);
        ElementFrame oneItem = adapter.Arrange(
            LayoutExperiment.BuildDescription(showRemoveButton: true, itemCount: 1), 1000, 420);
        string[] paths = TilePaths(oneItem);
        string firstPath = paths[0];
        DrawRect resting = Target(oneItem, firstPath).Bounds;
        var items = new BuddingItems();

        Assert.False(items.IsAnimating);
        Assert.True(items.TryAdd(0));
        Assert.True(items.IsAnimating);
        ElementFrame initial = items.Present(oneItem, paths);
        Assert.Equal(0, Target(initial, firstPath).Bounds.Width);
        Assert.Contains(initial.Commands, command => command is RoundedRectangleCommand rectangle &&
            rectangle.Bounds.Width == 0);

        Assert.True(items.Advance(.1));
        ElementFrame growing = items.Present(oneItem, paths);
        Assert.True(Target(growing, firstPath).Bounds.Width > 0);
        Assert.True(Target(growing, firstPath).Bounds.Width < resting.Width);
        Assert.Contains(growing.Commands, command => command is TextBoxCommand text && text.Text == "Inbox");

        Assert.True(items.Advance(DotStrip.DurationSeconds));
        Assert.False(items.IsAnimating);
        ElementFrame added = items.Present(oneItem, paths);
        Assert.Equal(resting, Target(added, firstPath).Bounds);
        Assert.Contains(added.Commands, command => command is TextBoxCommand text && text.Text == "Inbox");

        Assert.True(items.TryRemove(DotStrip.DurationSeconds));
        Assert.True(items.Advance(DotStrip.DurationSeconds + .1));
        ElementFrame shrinking = items.Present(oneItem, paths);
        Assert.True(Target(shrinking, firstPath).Bounds.Width > 0);
        Assert.NotEqual(resting.Width, Target(shrinking, firstPath).Bounds.Width);
        Assert.Contains(shrinking.Commands, command => command is TextBoxCommand text && text.Text == "Inbox");

        Assert.True(items.Advance(2 * DotStrip.DurationSeconds));
        Assert.Equal(0, items.Count);
        Assert.False(items.IsAnimating);
        ElementFrame removed = adapter.Arrange(
            LayoutExperiment.BuildDescription(showRemoveButton: true, itemCount: items.Count), 1000, 420);
        Assert.DoesNotContain(removed.CommandSources, source =>
            source.ElementPath == firstPath || source.ElementPath.StartsWith(firstPath + "/", StringComparison.Ordinal));
    }

    [Fact]
    public void PresentationStartsNewTileAtPreviousShapeAndSettlesIntoItsSlot()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(LayoutExperiment.BuildDescription(itemCount: 2), 1000, 420);
        string[] paths = TilePaths(frame);
        var items = new BuddingItems();
        items.TryAdd(0);
        items.Advance(DotStrip.DurationSeconds);
        items.TryAdd(1);

        ElementFrame budding = items.Present(frame, paths);
        DrawRect firstResting = Target(frame, paths[0]).Bounds;
        Assert.Equal(firstResting, Target(budding, paths[1]).Bounds);

        items.Advance(1 + DotStrip.DurationSeconds);
        ElementFrame settled = items.Present(frame, paths);
        Assert.Equal(Target(frame, paths[0]).Bounds, Target(settled, paths[0]).Bounds);
        Assert.Equal(Target(frame, paths[1]).Bounds, Target(settled, paths[1]).Bounds);
        Assert.Contains(settled.Commands, command => command is TextBoxCommand text && text.Text == "日本語");
    }

    [Fact]
    public void PopInOvershootsAndRowWrapBudRemainsPositiveAndReachesItsSlot()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(LayoutExperiment.BuildDescription(itemCount: 4), 1000, 420);
        DrawRect first = Tile(frame, "inbox").Bounds;
        DrawRect nextRow = Tile(frame, "greek").Bounds;
        DrawRect popped = BuddingItems.PopIn(first, .7f);
        Assert.True(popped.Width > first.Width);

        var items = new BuddingItems();
        for (int index = 0; index < 4; index++)
        {
            Assert.True(items.TryAdd(0));
        }

        items.Advance(.2);
        ElementFrame midway = items.Present(frame, TilePaths(frame));
        DrawRect rowBud = Target(midway, Tile(frame, "greek").Path).Bounds;
        Assert.True(rowBud.Width > 0);
        Assert.True(rowBud.Height > 0);

        items.Advance(DotStrip.DurationSeconds);
        ElementFrame settled = items.Present(frame, TilePaths(frame));
        Assert.Equal(nextRow, Target(settled, Tile(frame, "greek").Path).Bounds);
    }

    [Fact]
    public void RuntimeDescriptionAddsRemoveBetweenAddAndResetWhileDefaultsStayCompatible()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame original = adapter.Arrange(LayoutExperiment.BuildDescription(), 1000, 420);
        ElementFrame controls = adapter.Arrange(
            LayoutExperiment.BuildDescription(showRemoveButton: true, itemCount: 0), 1000, 420);
        string[] actions = controls.Elements
            .Where(element => element.Options.Interaction is not null)
            .Select(element => element.Options.Interaction!.Value.Action)
            .ToArray();

        Assert.Equal(new[] { "increment", "remove", "reset" }, actions);
        Assert.Equal(2, original.Elements.Count(element => element.Options.Interaction is not null));
        Assert.DoesNotContain(original.Elements, element => element.Id == "remove");
    }

    [Fact]
    public void InvalidCapacityAndAnimationTimesAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BuddingItems(0));
        var items = new BuddingItems();
        Assert.Throws<ArgumentOutOfRangeException>(() => items.TryAdd(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => items.TryRemove(-1));
    }

    private static string[] TilePaths(ElementFrame frame) =>
        new[] { "inbox", "japanese", "arabic", "greek", "cyrillic", "emoji" }
            .Select(id => Tile(frame, id).Path).ToArray();

    private static ArrangedElement Tile(ElementFrame frame, string id) =>
        Assert.Single(frame.Elements, element => element.Id == id);

    private static ArrangedElement Target(ElementFrame frame, string path) =>
        Assert.Single(frame.Elements, element => element.Path == path);
}