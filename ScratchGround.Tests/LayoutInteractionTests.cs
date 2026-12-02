using ScratchGround;

namespace ScratchGround.Tests;

// Native win-x64 layout integration tests; no window or rendering device is created.
public class LayoutInteractionTests
{
    private sealed class Measuring : ITextMeasurer
    {
        public int Calls { get; private set; }

        public TextSize Measure(string text, TextStyle style)
        {
            Calls++;
            return new(text.Length * 10, 20);
        }
    }

    [Fact]
    public void DemoArrangesOneRoundedInteractiveParentAtTheHeaderRight()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(LayoutExperiment.BuildDescription(), 1000, 420);
        ArrangedElement target = Target(frame);
        ArrangedElement reset = ResetTarget(frame);
        ArrangedElement header = Assert.Single(frame.Elements, element => element.Id == "header");
        ArrangedElement label = AddLabel(frame);

        Assert.Equal(new DrawRect(0, 0, 1000, 420), frame.Viewport);
        Assert.Equal("add", target.Id);
        Assert.Equal(new ElementInteraction("increment", 8), target.Options.Interaction);
        Assert.Equal(new ElementInteraction("reset", 8), reset.Options.Interaction);
        Assert.Equal(header.Bounds.Right, reset.Bounds.Right);
        Assert.Equal(reset.Bounds.X - 16, target.Bounds.Right);
        Assert.Equal(header.Bounds.Y, target.Bounds.Y);
        Assert.Equal(header.Bounds.Y, reset.Bounds.Y);
        Assert.Equal(new DrawRect(856, 32, 30, 20), label.Bounds);
        Assert.Null(label.Options.Interaction);
        Assert.True(frame.Elements.ToList().IndexOf(label) > frame.Elements.ToList().IndexOf(target));
        Assert.Same(target, HitCenter(frame, label));
        Assert.Null(frame.HitTest(target.Bounds.X, target.Bounds.Y));
        Assert.Same(target, frame.HitTest(target.Bounds.X + 8, target.Bounds.Y));
        Assert.Null(frame.HitTest(target.Bounds.Right, target.Bounds.Y + 18));
        Assert.Null(frame.HitTest(24, 100));
    }

    [Fact]
    public void ButtonAndLabelPathsStayStableAcrossReflowLabelsSpacingAndTileReordering()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame original = adapter.Arrange(LayoutExperiment.BuildDescription(), 1000, 420);
        string targetPath = Target(original).Path;
        string labelPath = AddLabel(original).Path;
        string headerPath = Assert.Single(original.Elements, element => element.Id == "header").Path;

        Assert.False(string.IsNullOrEmpty(targetPath));
        Assert.NotEqual(targetPath, labelPath);
        Assert.NotEqual(headerPath, targetPath);
        Assert.Equal(original.Elements.Count, original.Elements.Select(element => element.Path).Distinct().Count());

        foreach (int width in new[] { 680, 1000 })
        foreach (bool spacious in new[] { false, true })
        foreach (bool longLabels in new[] { false, true })
        foreach (bool reverseOrder in new[] { false, true })
        {
            ElementFrame frame = adapter.Arrange(
                LayoutExperiment.BuildDescription(longLabels, reverseOrder, spacious), width, 420);
            ArrangedElement target = Target(frame);
            ArrangedElement reset = ResetTarget(frame);
            Assert.Equal(targetPath, target.Path);
            Assert.Equal(labelPath, AddLabel(frame).Path);
            Assert.Equal(headerPath, Assert.Single(frame.Elements, element => element.Id == "header").Path);
            Assert.Equal(longLabels ? 96f : 46f, target.Bounds.Width);
            Assert.Equal(width - (spacious ? 24 : 12) - (spacious ? 16 : 8) - reset.Bounds.Width,
                target.Bounds.Right);
            Assert.Same(target, HitCenter(frame, AddLabel(frame)));
        }
    }

    [Fact]
    public void EarlierFrameKeepsItsCommandsElementsAndHitsAfterRebuildAndDisposal()
    {
        var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame original;
        DrawCommand[] commands;
        ArrangedElement[] elements;
        try
        {
            original = adapter.Arrange(LayoutExperiment.BuildDescription(), 1000, 420);
            commands = original.Commands.ToArray();
            elements = original.Elements.ToArray();
            ElementFrame rebuilt = adapter.Arrange(
                LayoutExperiment.BuildDescription(longLabels: true, reverseOrder: true, spacious: false,
                    buttonVisual: ButtonVisual.Pressed, itemCount: 6), 680, 420);

            Assert.NotEqual(Target(original).Bounds, Target(rebuilt).Bounds);
            Assert.Equal(Target(original).Path, Target(rebuilt).Path);
        }
        finally
        {
            adapter.Dispose();
        }

        Assert.Equal(commands, original.Commands.ToArray());
        Assert.Equal(elements, original.Elements.ToArray());
        Assert.Same(Target(original), HitCenter(original, AddLabel(original)));
        Assert.Equal(new DrawRect(0, 0, 1000, 420), original.Viewport);
    }

    [Fact]
    public void HoverAndPressedChangeOnlyButtonPaintNotGeometryOrIdentity()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame normal = adapter.Arrange(LayoutExperiment.BuildDescription(), 1000, 420);
        RoundedRectangleCommand normalPaint = ButtonPaint(normal);
        List<DrawColor> colors = [normalPaint.Color];

        foreach (ButtonVisual visual in new[] { ButtonVisual.Hover, ButtonVisual.Pressed })
        {
            ElementFrame frame = adapter.Arrange(
                LayoutExperiment.BuildDescription(buttonVisual: visual), 1000, 420);
            Assert.Equal(normal.Elements.Select(element => (element.Path, element.Id, element.Bounds)),
                frame.Elements.Select(element => (element.Path, element.Id, element.Bounds)));
            Assert.Equal(Target(normal).Options.Interaction, Target(frame).Options.Interaction);
            RoundedRectangleCommand paint = ButtonPaint(frame);
            Assert.Equal(normalPaint.Bounds, paint.Bounds);
            Assert.Equal(normalPaint.Radius, paint.Radius);
            colors.Add(paint.Color);
            Assert.Equal(normal.Commands.Select(CommandBounds), frame.Commands.Select(CommandBounds));
            Assert.Equal(
                normal.Commands.Where(command => command != normalPaint && command is not RoundedBorderCommand),
                frame.Commands.Where(command => command != paint && command is not RoundedBorderCommand));
            var border = Assert.Single(frame.Commands.OfType<RoundedBorderCommand>(),
                command => command.Bounds == Target(frame).Bounds);
            Assert.Equal(visual == ButtonVisual.Pressed ? 3 : 2, border.Width);
            Assert.Same(Target(frame), HitCenter(frame, AddLabel(frame)));
        }

        Assert.Equal(3, colors.Distinct().Count());
    }

    [Fact]
    public void AddAndResetVisualsChangeIndependently()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame normal = adapter.Arrange(LayoutExperiment.BuildDescription(), 1000, 420);
        ElementFrame addPressed = adapter.Arrange(
            LayoutExperiment.BuildDescription(buttonVisual: ButtonVisual.Pressed), 1000, 420);
        ElementFrame resetHovered = adapter.Arrange(
            LayoutExperiment.BuildDescription(resetButtonVisual: ButtonVisual.Hover), 1000, 420);

        Assert.Equal(ButtonPaint(normal), ButtonPaint(resetHovered));
        Assert.Equal(ButtonBorder(normal, Target(normal)), ButtonBorder(resetHovered, Target(resetHovered)));
        Assert.Equal(ResetPaint(normal), ResetPaint(addPressed));
        Assert.Equal(ResetBorder(normal, ResetTarget(normal)), ResetBorder(addPressed, ResetTarget(addPressed)));
        Assert.NotEqual(ResetPaint(normal).Color, ResetPaint(resetHovered).Color);
        Assert.Equal(1, ResetBorder(normal, ResetTarget(normal)).Width);
        Assert.Equal(2, ResetBorder(resetHovered, ResetTarget(resetHovered)).Width);
        Assert.Equal(Target(normal).Bounds, Target(resetHovered).Bounds);
        Assert.Equal(ResetTarget(normal).Bounds, ResetTarget(resetHovered).Bounds);
    }

    [Fact]
    public void ManagedInteractionDoesNotAddOrAlterDrawingCommands()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        IReadOnlyList<ElementDescription> roots = LayoutExperiment.BuildDescription();
        ElementFrame interactive = adapter.Arrange(roots, 1000, 420);
        ElementFrame paintOnly = adapter.Arrange(WithoutInteractions(roots), 1000, 420);

        Assert.NotEmpty(interactive.Commands);
        Assert.All(interactive.Commands, command =>
            Assert.True(command is RoundedRectangleCommand or RoundedBorderCommand or TextBoxCommand));
        Assert.Equal(interactive.Commands.ToArray(), paintOnly.Commands.ToArray());
        Assert.DoesNotContain(paintOnly.Elements, element => element.Options.Interaction is not null);
        Assert.Null(HitCenter(paintOnly, AddLabel(paintOnly)));
        Assert.DoesNotContain(interactive.Commands.OfType<TextBoxCommand>(), text => text.Text == "increment");
    }

    [Fact]
    public void SuccessfulDownUpPreservesItemCountAndTargetGeometry()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame before = adapter.Arrange(LayoutExperiment.BuildDescription(itemCount: 0), 1000, 420);
        var model = new ButtonModel();
        ButtonResult down = model.ButtonDown(Inside(before));
        Assert.True(down.CaptureWanted);
        Assert.False(down.Activated);
        Assert.Equal(ButtonVisual.Pressed, model.Visual);

        ButtonResult up = model.ButtonUp(Inside(before));
        Assert.True(up.Activated);
        Assert.False(up.CaptureWanted);
        Assert.False(model.IsPressed);
        Assert.Equal(ButtonVisual.Hover, model.Visual);
        int count = up.Activated ? 1 : 0;
        ElementFrame after = adapter.Arrange(
            LayoutExperiment.BuildDescription(buttonVisual: model.Visual, itemCount: count), 1000, 420);

        Assert.StartsWith("Items: 0", Footer(before).Text);
        Assert.StartsWith("Items: 1", Footer(after).Text);
        Assert.Equal(Target(before).Path, Target(after).Path);
        Assert.Equal(Target(before).Bounds, Target(after).Bounds);
        Assert.Equal(AddLabel(before).Bounds, AddLabel(after).Bounds);
        Assert.Same(Target(after), HitCenter(after, AddLabel(after)));
        Assert.False(model.ButtonUp(Inside(after)).Activated);
    }

    [Fact]
    public void DraggingOutAndReleasingCancelsActivation()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(LayoutExperiment.BuildDescription(), 1000, 420);
        var model = new ButtonModel();
        Assert.True(model.ButtonDown(Inside(frame)).CaptureWanted);
        bool outside = frame.HitTest(-1, -1) is not null;
        Assert.False(outside);
        Assert.True(model.PointerMoved(outside).Changed);
        Assert.True(model.IsPressed);
        Assert.Equal(ButtonVisual.Normal, model.Visual);
        Assert.False(model.ButtonUp(outside).Activated);
        Assert.False(model.IsPressed);
    }

    [Fact]
    public void DraggingOutAndBackUnderTheLabelActivatesOnRelease()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(LayoutExperiment.BuildDescription(), 1000, 420);
        var model = new ButtonModel();
        Assert.True(model.ButtonDown(Inside(frame)).CaptureWanted);
        model.PointerMoved(frame.HitTest(-1, -1) is not null);
        Assert.Equal(ButtonVisual.Normal, model.Visual);
        model.PointerMoved(Inside(frame));
        Assert.Equal(ButtonVisual.Pressed, model.Visual);
        Assert.True(model.ButtonUp(Inside(frame)).Activated);
        Assert.False(model.IsPressed);
    }

    [Fact]
    public void CaptureLostCancelsEvenWhenReleaseIsOverTheButton()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(LayoutExperiment.BuildDescription(), 1000, 420);
        var model = new ButtonModel();
        Assert.True(model.ButtonDown(Inside(frame)).CaptureWanted);
        ButtonResult lost = model.CaptureLost();
        Assert.True(lost.Changed);
        Assert.False(lost.Activated);
        Assert.False(lost.CaptureWanted);
        Assert.False(model.IsPressed);
        Assert.Equal(ButtonVisual.Normal, model.Visual);
        Assert.False(model.ButtonUp(Inside(frame)).Activated);
    }

    [Fact]
    public void ResetForReflowCancelsPressDespiteStableTargetIdentity()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame before = adapter.Arrange(LayoutExperiment.BuildDescription(), 1000, 420);
        var model = new ButtonModel();
        Assert.True(model.ButtonDown(Inside(before)).CaptureWanted);
        model.Reset();
        Assert.False(model.IsPressed);
        Assert.Equal(ButtonVisual.Normal, model.Visual);
        ElementFrame after = adapter.Arrange(LayoutExperiment.BuildDescription(true, true, false), 680, 420);

        Assert.Equal(Target(before).Path, Target(after).Path);
        Assert.NotEqual(Target(before).Bounds, Target(after).Bounds);
        Assert.False(model.PointerMoved(Inside(after)).Activated);
        Assert.False(model.ButtonUp(Inside(after)).Activated);
        Assert.Equal(ButtonVisual.Hover, model.Visual);
        Assert.True(model.ButtonDown(Inside(after)).CaptureWanted);
        Assert.True(model.ButtonUp(Inside(after)).Activated);
    }

    [Fact]
    public void PixelHitTestingFindsTheArrangedParentAtCommonDpiScales()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(LayoutExperiment.BuildDescription(), 1000, 420);
        DrawRect label = AddLabel(frame).Bounds;
        foreach (uint dpi in new uint[] { 96, 120, 144, 192 })
        {
            int x = (int)((label.X + label.Width / 2) * dpi / 96);
            int y = (int)((label.Y + label.Height / 2) * dpi / 96);
            Assert.Same(Target(frame), frame.HitTestPixels(x, y, dpi));
            Assert.Null(frame.HitTestPixels(-1, y, dpi));
            Assert.Null(frame.HitTestPixels((int)(1000 * dpi / 96), y, dpi));
        }
    }

    [Theory]
    [InlineData(null, "increment", 8f)]
    [InlineData("add", "", 8f)]
    [InlineData("add", "increment", -1f)]
    [InlineData("add", "increment", float.NaN)]
    public void InvalidInteractionIsRejectedBeforeMeasurementAndAdapterRecovers(string? id, string action, float radius)
    {
        var measuring = new Measuring();
        using var adapter = new ClayLayoutAdapter(measuring);
        ElementDescription invalid = new(id, new()
        {
            Interaction = new(action, radius),
            Text = new("Must not be measured", new("Test font", 16), new(1, 1, 1))
        }, []);

        if (id is null || action.Length == 0)
        {
            Assert.Throws<ArgumentException>(() => adapter.Arrange([invalid], 1000, 420));
        }
        else
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => adapter.Arrange([invalid], 1000, 420));
        }

        Assert.Equal(0, measuring.Calls);

        ElementFrame recovered = adapter.Arrange(LayoutExperiment.BuildDescription(), 1000, 420);
        Assert.True(measuring.Calls > 0);
        Assert.Equal(46, Target(recovered).Bounds.Width);
        Assert.Same(Target(recovered), HitCenter(recovered, AddLabel(recovered)));
        Assert.NotEmpty(recovered.Commands);
    }

    private static ArrangedElement Target(ElementFrame frame) =>
        Assert.Single(frame.Elements, element => element.Id == "add");

    private static ArrangedElement ResetTarget(ElementFrame frame) =>
        Assert.Single(frame.Elements, element => element.Id == "reset");

    private static ArrangedElement AddLabel(ElementFrame frame)
    {
        ArrangedElement parent = Assert.Single(frame.Elements, element => element.Id == "add");
        return Assert.Single(frame.Elements, element => element.Options.Text is not null &&
                                                        element.Path.StartsWith(parent.Path + "/",
                                                            StringComparison.Ordinal));
    }

    private static ArrangedElement? HitCenter(ElementFrame frame, ArrangedElement element) =>
        frame.HitTest(element.Bounds.X + element.Bounds.Width / 2, element.Bounds.Y + element.Bounds.Height / 2);

    private static bool Inside(ElementFrame frame) =>
        HitCenter(frame, AddLabel(frame))?.Options.Interaction?.Action == "increment";

    private static RoundedRectangleCommand ButtonPaint(ElementFrame frame) =>
        Assert.Single(frame.Commands.OfType<RoundedRectangleCommand>(), paint => paint.Bounds == Target(frame).Bounds);

    private static RoundedRectangleCommand ResetPaint(ElementFrame frame) =>
        Assert.Single(frame.Commands.OfType<RoundedRectangleCommand>(),
            paint => paint.Bounds == ResetTarget(frame).Bounds);

    private static RoundedBorderCommand ButtonBorder(ElementFrame frame, ArrangedElement target) =>
        Assert.Single(frame.Commands.OfType<RoundedBorderCommand>(), border => border.Bounds == target.Bounds);

    private static RoundedBorderCommand ResetBorder(ElementFrame frame, ArrangedElement target) =>
        Assert.Single(frame.Commands.OfType<RoundedBorderCommand>(), border => border.Bounds == target.Bounds);

    private static TextBoxCommand Footer(ElementFrame frame) =>
        Assert.Single(frame.Commands.OfType<TextBoxCommand>(),
            text => text.Text.StartsWith("Items: ", StringComparison.Ordinal));

    private static DrawRect CommandBounds(DrawCommand command) => command switch
    {
        RoundedRectangleCommand rectangle => rectangle.Bounds,
        RoundedBorderCommand border => border.Bounds,
        TextBoxCommand text => text.Bounds,
        _ => throw new InvalidOperationException("Unexpected layout drawing command.")
    };

    private static IReadOnlyList<ElementDescription> WithoutInteractions(IReadOnlyList<ElementDescription> roots) =>
        roots.Select(element => element with
        {
            Options = element.Options with { Interaction = null },
            Children = WithoutInteractions(element.Children)
        }).ToArray();
}