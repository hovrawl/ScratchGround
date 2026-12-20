using ScratchGround;

namespace ScratchGround.Tests;

public class ElementPresentationTests
{
    private const float TranslationY = 48;
    private static readonly DrawColor Ink = new(.9f, .8f, .7f, .6f);

    private sealed class Measuring : ITextMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 10, 20);
    }

    private sealed class Fixture : IDisposable
    {
        private readonly ClayLayoutAdapter adapter = new(new Measuring());

        public ElementFrame Arrange() => adapter.Arrange(LayoutExperiment.BuildDescription(), 1000, 420);

        public ElementFrame Present(ElementFrame frame) =>
            ElementPresentation.TranslateSubtree(frame, AddPath(frame), 0, TranslationY);

        public void Dispose() => adapter.Dispose();
    }

    [Fact]
    public void AddTranslationMovesItsBackgroundTextBorderAndInteractiveBoundsOnlyInPresentation()
    {
        using var fixture = new Fixture();
        ElementFrame resting = fixture.Arrange();
        string addPath = AddPath(resting);
        ElementFrame presented = fixture.Present(resting);
        ArrangedElement restingAdd = Assert.Single(resting.Elements, element => element.Path == addPath);
        ArrangedElement presentedAdd = Assert.Single(presented.Elements, element => element.Path == addPath);

        Assert.Equal(restingAdd.Bounds with { Y = restingAdd.Bounds.Y + TranslationY }, presentedAdd.Bounds);
        DrawCommand[] expectedCommands = resting.Commands.Select((command, index) =>
            IsInSubtree(resting.CommandSources[index].ElementPath, addPath)
                ? TranslateCommand(command, 0, TranslationY)
                : command).ToArray();
        Assert.Equal(expectedCommands, presented.Commands);

        DrawCommand[] addCommands = resting.Commands
            .Where((_, index) => IsInSubtree(resting.CommandSources[index].ElementPath, addPath))
            .ToArray();
        Assert.Contains(addCommands, command => command is RoundedRectangleCommand);
        Assert.Contains(addCommands, command => command is TextBoxCommand);
        Assert.Contains(addCommands, command => command is RoundedBorderCommand);
        Assert.Equal(restingAdd.Bounds, Assert.Single(resting.Elements, element => element.Path == addPath).Bounds);
        Assert.NotSame(resting, presented);
    }

    [Fact]
    public void TranslatingParentMovesItsSubtreeButNotSiblings()
    {
        using var fixture = new Fixture();
        ElementFrame resting = fixture.Arrange();
        string addPath = AddPath(resting);
        string headerPath = addPath[..addPath.LastIndexOf('/')];

        ElementFrame presented = ElementPresentation.TranslateSubtree(resting, headerPath, -3.25f, .5f);

        foreach (ArrangedElement element in resting.Elements)
        {
            bool inSubtree = IsInSubtree(element.Path, headerPath);
            DrawRect expected = inSubtree
                ? element.Bounds with { X = element.Bounds.X - 3.25f, Y = element.Bounds.Y + .5f }
                : element.Bounds;
            Assert.Equal(expected, Assert.Single(presented.Elements, item => item.Path == element.Path).Bounds);
        }

        Assert.Equal(resting.Viewport, presented.Viewport);
        Assert.Equal(resting.Elements.Select(element => element.Path),
            presented.Elements.Select(element => element.Path));
    }

    [Fact]
    public void MappingSubtreeToBoundsResizesCommandsAndDescendantsButNotSiblings()
    {
        var style = new TextStyle("Segoe UI", 12);
        ArrangedElement root = Interactive("panel/tile", new(10, 20, 100, 50)) with
        {
            Options = new() { Interaction = new("root", 8) }
        };
        ArrangedElement label = Interactive("panel/tile/label", new(20, 30, 30, 10)) with
        {
            Options = new() { Interaction = new("label", 4) }
        };
        ArrangedElement sibling = Interactive("panel/other", new(300, 40, 40, 25));
        DrawCommand[] commands =
        [
            new RoundedRectangleCommand(root.Bounds, 10, Ink),
            new RoundedBorderCommand(label.Bounds, 6, 2, Ink),
            new TextBoxCommand("label", style, new(22, 32, 28, 8), false, Ink),
            new RoundedRectangleCommand(sibling.Bounds, 4, Ink)
        ];
        var frame = new ElementFrame(new(0, 0, 400, 100), commands, [root, label, sibling])
        {
            CommandSources =
            [
                new("panel/tile"),
                new("panel/tile/label"),
                new("panel/tile/label"),
                new("panel/other")
            ]
        };

        ElementFrame presented = ElementPresentation.MapSubtreeToBounds(frame, root.Path, new(30, 40, 200, 25));

        Assert.Equal(new DrawRect(30, 40, 200, 25), presented.Elements[0].Bounds);
        Assert.Equal(4, presented.Elements[0].Options.Interaction!.Value.Radius);
        Assert.Equal(new DrawRect(50, 45, 60, 5), presented.Elements[1].Bounds);
        Assert.Equal(2, presented.Elements[1].Options.Interaction!.Value.Radius);
        Assert.Equal(new RoundedRectangleCommand(new(30, 40, 200, 25), 5, Ink), presented.Commands[0]);
        Assert.Equal(new RoundedBorderCommand(new(50, 45, 60, 5), 3, 1, Ink), presented.Commands[1]);
        Assert.Equal(new TextBoxCommand("label", style, new(54, 46, 56, 4), false, Ink),
            presented.Commands[2]);
        Assert.Same(sibling, presented.Elements[2]);
        Assert.Same(commands[3], presented.Commands[3]);
        Assert.Equal(frame.Viewport, presented.Viewport);
        Assert.Equal(commands, frame.Commands);
        Assert.Equal(new[] { root, label, sibling }, frame.Elements);
        Assert.NotSame(frame, presented);
    }

    [Fact]
    public void SubtreeMatchingRequiresAPathBoundary()
    {
        ElementFrame frame = FrameWithOwnedElements(
            ("panel/button", new(1, 2, 10, 10)),
            ("panel/button/label", new(2, 3, 5, 5)),
            ("panel/button-extra", new(20, 2, 10, 10)));

        ElementFrame presented = ElementPresentation.TranslateSubtree(frame, "panel/button", -2.25f, 4.5f);

        Assert.Equal(new DrawRect(-1.25f, 6.5f, 10, 10), presented.Elements[0].Bounds);
        Assert.Equal(new DrawRect(-.25f, 7.5f, 5, 5), presented.Elements[1].Bounds);
        Assert.Equal(new DrawRect(20, 2, 10, 10), presented.Elements[2].Bounds);
    }

    [Fact]
    public void TranslationKeepsViewportClippingAndPreservesPaintOrderHitTesting()
    {
        ArrangedElement first = Interactive("first", new(10, 10, 20, 20));
        ArrangedElement last = Interactive("last", new(40, 90, 20, 20));
        ElementFrame frame = new(new(0, 0, 100, 100), [], [first, last]);

        ElementFrame presented = ElementPresentation.TranslateSubtree(frame, "first", 30, 80);

        Assert.Equal(frame.Viewport, presented.Viewport);
        Assert.Same(last, frame.HitTest(45, 95));
        Assert.Equal("last", presented.HitTest(45, 95)?.Path);
        Assert.Null(presented.HitTest(45, 105));
        Assert.Null(presented.HitTest(15, 15));
    }

    [Fact]
    public void MissingPathNonfiniteOffsetsAndOverflowAreRejected()
    {
        ElementFrame frame = FrameWithOwnedElements(("target", new(1, 2, 10, 10)));

        Assert.Throws<ArgumentException>(() => ElementPresentation.TranslateSubtree(frame, "missing", 0, 0));
        Assert.Throws<ArgumentException>(() => ElementPresentation.TranslateSubtree(frame, "", 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ElementPresentation.TranslateSubtree(frame, "target", float.NaN, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ElementPresentation.TranslateSubtree(frame, "target", 0, float.PositiveInfinity));

        ElementFrame nearLimit = FrameWithOwnedElements(("target", new(1, 0, float.MaxValue, 10)));
        Assert.Throws<InvalidOperationException>(() =>
            ElementPresentation.TranslateSubtree(nearLimit, "target", float.MaxValue, 0));
    }

    [Fact]
    public void CommandsWithoutAlignedProvenanceCannotBeTranslated()
    {
        ElementFrame frame = new(new(0, 0, 100, 100),
            [new RoundedRectangleCommand(new(1, 2, 10, 10), 0, Ink)],
            [Interactive("target", new(1, 2, 10, 10))]);

        Assert.Throws<InvalidOperationException>(() => ElementPresentation.TranslateSubtree(frame, "target", 0, 10));
        Assert.Throws<InvalidOperationException>(() =>
            ElementPresentation.MapSubtreeToBounds(frame, "target", new(1, 2, 10, 10)));
    }

    [Fact]
    public void BoundsMappingRejectsMissingPathsInvalidTargetsAndZeroSourceDimensions()
    {
        ElementFrame frame = FrameWithOwnedElements(("target", new(1, 2, 10, 10)));

        Assert.Throws<ArgumentException>(() =>
            ElementPresentation.MapSubtreeToBounds(frame, "missing", new(0, 0, 10, 10)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ElementPresentation.MapSubtreeToBounds(frame, "target", new(float.NaN, 0, 10, 10)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ElementPresentation.MapSubtreeToBounds(frame, "target", new(0, 0, -1, 10)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ElementPresentation.MapSubtreeToBounds(frame, "target", new(float.MaxValue, 0, float.MaxValue, 10)));

        ElementFrame zeroWidth = FrameWithOwnedElements(("target", new(1, 2, 0, 10)));
        Assert.Throws<ArgumentException>(() =>
            ElementPresentation.MapSubtreeToBounds(zeroWidth, "target", new(0, 0, 10, 10)));
    }

    [Theory]
    [InlineData(96)]
    [InlineData(120)]
    [InlineData(144)]
    [InlineData(192)]
    public void HitTestingUsesTranslatedBoundsAtMultipleDpis(uint dpi)
    {
        using var fixture = new Fixture();
        ElementFrame resting = fixture.Arrange();
        ElementFrame presented = fixture.Present(resting);
        ArrangedElement add = Assert.Single(presented.Elements,
            element => element.Id == "add" && element.Options.Interaction is not null);
        int x = (int)((add.Bounds.X + add.Bounds.Width / 2) * dpi / 96f);
        int y = (int)((add.Bounds.Y + add.Bounds.Height / 2) * dpi / 96f);
        ArrangedElement restingAdd = Assert.Single(resting.Elements, element => element.Path == add.Path);
        int oldX = (int)((restingAdd.Bounds.X + restingAdd.Bounds.Width / 2) * dpi / 96f);
        int oldY = (int)((restingAdd.Bounds.Y + restingAdd.Bounds.Height / 2) * dpi / 96f);

        Assert.Equal(add.Path, presented.HitTestPixels(x, y, dpi)?.Path);
        Assert.Null(presented.HitTestPixels(oldX, oldY, dpi));
    }

    [Fact]
    public void PointerCaptureUsesPresentedTargetAcrossRebuiltFrames()
    {
        using var fixture = new Fixture();
        ElementFrame first = fixture.Present(fixture.Arrange());
        string addPath = AddPath(first);
        ArrangedElement add = Assert.Single(first.Elements, element => element.Path == addPath);
        (int addX, int addY) = Center(add);
        ArrangedElement reset = Assert.Single(first.Elements,
            element => element.Id == "reset" && element.Options.Interaction is not null);
        (int resetX, int resetY) = Center(reset);
        var addButton = new ButtonModel();
        var resetButton = new ButtonModel();
        var pointer = new LayoutPointerState(new Dictionary<string, ButtonModel>
        {
            [addPath] = addButton,
            [reset.Path] = resetButton
        });

        Assert.True(pointer.ButtonDown(first, addX, addY, 96).CaptureWanted);
        pointer.PointerMoved(first, resetX, resetY, 96);
        ElementFrame rebuilt = fixture.Present(fixture.Arrange());
        LayoutPointerResult released = pointer.ButtonUp(rebuilt, addX, addY, 96);

        Assert.Equal(addPath, released.ActivatedPath);
        Assert.False(addButton.IsPressed);
        Assert.False(resetButton.IsPressed);
    }

    [Fact]
    public void CrossTargetReleaseAndPresentationToggleCancelDoNotActivate()
    {
        using var fixture = new Fixture();
        ElementFrame first = fixture.Present(fixture.Arrange());
        string addPath = AddPath(first);
        ArrangedElement add = Assert.Single(first.Elements, element => element.Path == addPath);
        ArrangedElement reset = Assert.Single(first.Elements,
            element => element.Id == "reset" && element.Options.Interaction is not null);
        (int addX, int addY) = Center(add);
        (int resetX, int resetY) = Center(reset);
        var addButton = new ButtonModel();
        var resetButton = new ButtonModel();
        var pointer = new LayoutPointerState(new Dictionary<string, ButtonModel>
        {
            [addPath] = addButton,
            [reset.Path] = resetButton
        });

        Assert.True(pointer.ButtonDown(first, addX, addY, 96).CaptureWanted);
        Assert.Null(pointer.ButtonUp(first, resetX, resetY, 96).ActivatedPath);
        Assert.True(pointer.ButtonDown(first, addX, addY, 96).CaptureWanted);
        pointer.Reset();
        ElementFrame toggled = fixture.Arrange();
        toggled = ElementPresentation.TranslateSubtree(toggled, addPath, 0, TranslationY);

        Assert.Null(pointer.ButtonUp(toggled, addX, addY, 96).ActivatedPath);
        Assert.False(addButton.IsPressed);
        Assert.False(resetButton.IsPressed);
    }

    private static ElementFrame FrameWithOwnedElements(params (string Path, DrawRect Bounds)[] entries)
    {
        ArrangedElement[] elements = entries.Select(entry => Interactive(entry.Path, entry.Bounds)).ToArray();
        DrawCommand[] commands = entries.Select(entry => (DrawCommand)new RoundedRectangleCommand(entry.Bounds, 0, Ink))
            .ToArray();
        DrawCommandSource[] sources = entries.Select(entry => new DrawCommandSource(entry.Path)).ToArray();
        return new ElementFrame(new(0, 0, 100, 100), commands, elements) { CommandSources = sources };
    }

    private static ArrangedElement Interactive(string path, DrawRect bounds) =>
        new(path, path, bounds, new() { Interaction = new("activate") });

    private static string AddPath(ElementFrame frame) =>
        Assert.Single(frame.Elements, element => element.Id == "add" && element.Options.Interaction is not null).Path;

    private static (int X, int Y) Center(ArrangedElement element) =>
        ((int)(element.Bounds.X + element.Bounds.Width / 2), (int)(element.Bounds.Y + element.Bounds.Height / 2));

    private static bool IsInSubtree(string path, string rootPath) =>
        path == rootPath || path.StartsWith(rootPath + "/", StringComparison.Ordinal);

    private static DrawCommand TranslateCommand(DrawCommand command, float offsetX, float offsetY) => command switch
    {
        RoundedRectangleCommand rectangle => rectangle with
        {
            Bounds = rectangle.Bounds with { X = rectangle.Bounds.X + offsetX, Y = rectangle.Bounds.Y + offsetY }
        },
        RoundedBorderCommand border => border with
        {
            Bounds = border.Bounds with { X = border.Bounds.X + offsetX, Y = border.Bounds.Y + offsetY }
        },
        TextBoxCommand text => text with
        {
            Bounds = text.Bounds with { X = text.Bounds.X + offsetX, Y = text.Bounds.Y + offsetY }
        },
        _ => throw new NotSupportedException()
    };
}