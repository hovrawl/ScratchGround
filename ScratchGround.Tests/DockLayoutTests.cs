using ScratchGround.Dock;

namespace ScratchGround.Tests;

public sealed class DockLayoutTests
{
    private static readonly string[] TileIds = ["inbox", "japanese", "arabic", "greek", "cyrillic", "emoji"];

    [Fact]
    public void SceneKeepsSixStableSlotsAndOnlyPaintsActiveItems()
    {
        var scene = new DockScene();
        var text = new Measuring();
        using var adapter = new ClayLayoutAdapter(text);
        Dictionary<string, DrawRect>? initialBounds = null;

        foreach (int count in new[] { 0, 1, 3, 6 })
        {
            while (scene.ItemCount < count)
            {
                Assert.True(scene.Activate("add"));
            }

            ElementFrame frame = adapter.Arrange(scene.Describe(), 1120, 620);
            ArrangedElement[] slots = frame.Elements.Where(element => TileIds.Contains(element.Id)).ToArray();
            Assert.Equal(TileIds.Length, slots.Length);
            Assert.Equal(4, frame.Elements.Count(element => element.Options.Interaction is not null));
            Assert.Equal(
                new[] { "add", "remove", "reset", "close" },
                frame.Elements.Where(element => element.Options.Interaction is not null)
                    .Select(element => element.Options.Interaction!.Action));

            foreach ((ArrangedElement slot, int index) in slots.Select((slot, index) => (slot, index)))
            {
                Assert.True(slot.Bounds.Width > 0);
                Assert.True(slot.Bounds.Height > 0);
                Assert.True(slot.Bounds.X >= frame.Viewport.X);
                Assert.True(slot.Bounds.Y >= frame.Viewport.Y);
                Assert.True(slot.Bounds.Right <= frame.Viewport.Right);
                Assert.True(slot.Bounds.Bottom <= frame.Viewport.Bottom);
                Assert.Equal(index < count, slot.Options.Background is not null);

                bool hasChildren = frame.Elements.Any(element =>
                    element.Path.StartsWith(slot.Path + "/", StringComparison.Ordinal));
                Assert.Equal(index < count, hasChildren);
            }

            Dictionary<string, DrawRect> bounds = slots.ToDictionary(slot => slot.Id!, slot => slot.Bounds);
            if (initialBounds is null)
            {
                initialBounds = bounds;
            }
            else
            {
                Assert.Equal(initialBounds, bounds);
            }
        }

        TextBoxCommand[] textCommands = adapter.Arrange(scene.Describe(), 1120, 620)
            .Commands.OfType<TextBoxCommand>().ToArray();
        Assert.Contains(textCommands, command => command.Text == "日本語");
        Assert.Contains(textCommands, command => command.Text == "مرحبا بالعالم");
        Assert.Contains(textCommands, command => command.Text == "Ελληνικά");
        Assert.Contains(textCommands, command => command.Text == "Кириллица");
        Assert.Contains(textCommands, command => command.Text == "🙂 🎉");
    }

    [Fact]
    public void AddRemoveAndResetRespectTheSixItemCapacity()
    {
        var scene = new DockScene();

        Assert.False(scene.Activate("remove"));
        Assert.False(scene.Activate("reset"));
        for (int count = 1; count <= 6; count++)
        {
            Assert.True(scene.Activate("add"));
            Assert.Equal(count, scene.ItemCount);
        }

        Assert.False(scene.Activate("add"));
        Assert.True(scene.Activate("remove"));
        Assert.Equal(5, scene.ItemCount);
        Assert.True(scene.Activate("reset"));
        Assert.Equal(0, scene.ItemCount);
        Assert.False(scene.Activate("reset"));
        Assert.False(scene.Activate("unknown"));
        Assert.Equal(0, scene.ItemCount);
    }

    [Fact]
    public void SceneInstancesKeepTheirOwnItemState()
    {
        var first = new DockScene();
        var second = new DockScene();

        Assert.True(first.Activate("add"));
        Assert.True(first.Activate("add"));

        Assert.Equal(2, first.ItemCount);
        Assert.Equal(0, second.ItemCount);
        Assert.Contains(first.Describe().SelectMany(Flatten), element => element.Id == "arabic");
        Assert.Contains(second.Describe().SelectMany(Flatten), element => element.Id == "arabic");
    }

    private static IEnumerable<ElementDescription> Flatten(ElementDescription description)
    {
        yield return description;
        foreach (ElementDescription child in description.Children)
        {
            foreach (ElementDescription descendant in Flatten(child))
            {
                yield return descendant;
            }
        }
    }

    private sealed class Measuring : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 7, 22);

        public TextSize Measure(string text, TextStyle style, TextShape shape) =>
            new(MathF.Min(text.Length * 7, shape.MaxWidth), 22);
    }
}
