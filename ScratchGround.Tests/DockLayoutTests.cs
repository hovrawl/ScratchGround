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

            ElementFrame frame = adapter.Arrange(scene.Describe(), 1120, 720);
            ArrangedElement[] slots = frame.Elements.Where(element => TileIds.Contains(element.Id)).ToArray();
            Assert.Equal(TileIds.Length, slots.Length);
            Assert.Equal(5 + count * 2, frame.Elements.Count(element => element.Options.Interaction is not null));
            Assert.Equal(
                new[] { "add", "remove", "reset", "close", "edit:single-line" }.Concat(
                    TileIds.Take(count).SelectMany(id => new[] { $"tile:{id}", $"edit:{id}" })),
                frame.Elements.Where(element => element.Options.Interaction is not null)
                    .Select(element => element.Options.Interaction!.Value.Action));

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

        TextBoxCommand[] textCommands = adapter.Arrange(scene.Describe(), 1120, 720)
            .Commands.OfType<TextBoxCommand>().ToArray();
        Assert.Contains(textCommands, command => command.Text == "日本語");
        Assert.Contains(textCommands, command => command.Text == "مرحبا بالعالم");
        Assert.Contains(textCommands, command => command.Text == "Ελληνικά");
        Assert.Contains(textCommands, command => command.Text == "Кириллица");
        Assert.Contains(textCommands, command => command.Text == "🙂 🎉");
    }

    [Fact]
    public void DockOffersSingleLineAndVisibleMultilineEditors()
    {
        var scene = new DockScene();
        using var adapter = new ClayLayoutAdapter(new Measuring());

        ElementFrame empty = adapter.Arrange(scene.Describe(), 1120, 720);
        Assert.Collection(empty.Elements.Where(element => element.Options.EditableText is not null),
            editor => Assert.Equal("single-line", editor.Options.Interaction?.Action?[5..]));

        Assert.True(scene.Activate("add"));
        ElementFrame oneItem = adapter.Arrange(scene.Describe(), 1120, 720);
        Assert.Equal(
            new[] { "single-line", "inbox" },
            oneItem.Elements.Where(element => element.Options.EditableText is not null)
                .Select(element => element.Options.Interaction!.Value.Action![5..]));
        Assert.Contains(oneItem.Commands.OfType<TextEditorCommand>(), command => !command.Snapshot.MultiLine);
        Assert.Contains(oneItem.Commands.OfType<TextEditorCommand>(), command => command.Snapshot.MultiLine);
    }

    [Fact]
    public void GridSpacingButtonInsetsAndBordersMatchTheDockDesign()
    {
        var scene = new DockScene();
        Assert.True(scene.Activate("add"));
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(scene.Describe(), 1120, 720);
        ArrangedElement inbox = frame.Elements.Single(element => element.Id == "inbox");
        ArrangedElement japanese = frame.Elements.Single(element => element.Id == "japanese");
        ArrangedElement greek = frame.Elements.Single(element => element.Id == "greek");
        Assert.Equal(16, japanese.Bounds.X - inbox.Bounds.Right, 2);
        Assert.Equal(16, greek.Bounds.Y - inbox.Bounds.Bottom, 2);

        ArrangedElement add = frame.Elements.Single(element => element.Id == "add");
        ArrangedElement addLabelElement = frame.Elements.Single(element => element.Id == "label" &&
                                                                           element.Path.StartsWith(add.Path + "/",
                                                                               StringComparison.Ordinal));
        TextBoxCommand addLabel = CommandFor(frame, addLabelElement, "Add");
        Assert.True(addLabel.Bounds.X >= add.Bounds.X + 7.9f);
        Assert.True(addLabel.Bounds.Y >= add.Bounds.Y + 7.9f);
        Assert.True(addLabel.Bounds.Right <= add.Bounds.Right - 7.9f);
        Assert.True(addLabel.Bounds.Bottom <= add.Bounds.Bottom - 7.9f);
        Assert.Equal(addLabel.Bounds.Width + 16, add.Bounds.Width, 2);

        ArrangedElement inboxLabel = frame.Elements.Single(element => element.Id == "label" &&
                                                                      element.Path.StartsWith(inbox.Path + "/",
                                                                          StringComparison.Ordinal));
        TextBoxCommand tileLabel = CommandFor(frame, inboxLabel, "Inbox");
        Assert.True(tileLabel.Bounds.X >= inbox.Bounds.X + 15.9f);
        Assert.True(tileLabel.Bounds.Y >= inbox.Bounds.Y + 15.9f);

        Assert.Equal("Add", addLabel.Text);
        Assert.Equal("Remove", ButtonLabelCommand(frame, "remove", "Remove").Text);
        Assert.Equal("Reset", ButtonLabelCommand(frame, "reset", "Reset").Text);
        Assert.Equal("Close", ButtonLabelCommand(frame, "close", "Close").Text);
        Assert.DoesNotContain(frame.Commands.Zip(frame.CommandSources), pair =>
            pair.First is RoundedBorderCommand { Color: var color } &&
            color == new DrawColor(0.25f, 0.88f, 0.88f) && pair.Second.ElementPath == add.Path);

        Assert.True(scene.HandleInput(new(
            WindowsUiInputKind.KeyDown, null, null, WindowsUiKey.Tab, 0, 0, 96, 0)));
        ElementFrame focusedFrame = adapter.Arrange(scene.Describe(), 1120, 720);
        ArrangedElement focusedAdd = focusedFrame.Elements.Single(element => element.Id == "add");
        Assert.Contains(focusedFrame.Commands.Zip(focusedFrame.CommandSources), pair =>
            pair.First is RoundedBorderCommand { Color: var color } &&
            color == new DrawColor(0.25f, 0.88f, 0.88f) && pair.Second.ElementPath == focusedAdd.Path);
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

    private static TextBoxCommand CommandFor(ElementFrame frame, ArrangedElement element, string text) =>
        frame.Commands.Zip(frame.CommandSources)
            .Where(pair => pair.Second.ElementPath == element.Path)
            .Select(pair => pair.First)
            .OfType<TextBoxCommand>()
            .Single(command => command.Text == text);

    private static TextBoxCommand ButtonLabelCommand(ElementFrame frame, string id, string text)
    {
        ArrangedElement button = frame.Elements.Single(element => element.Id == id);
        ArrangedElement label = frame.Elements.Single(element => element.Id == "label" &&
                                                                 element.Path.StartsWith(button.Path + "/",
                                                                     StringComparison.Ordinal));
        return CommandFor(frame, label, text);
    }

    private sealed class Measuring : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 7, 22);

        public TextSize Measure(string text, TextStyle style, TextShape shape) =>
            new(MathF.Min(text.Length * 7, shape.MaxWidth), 22);
    }
}