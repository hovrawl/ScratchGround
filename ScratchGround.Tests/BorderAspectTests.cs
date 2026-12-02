using ScratchGround;

namespace ScratchGround.Tests;

// Native win-x64 layout integration tests; no window or rendering device is created.
public class BorderAspectTests
{
    private static readonly DrawColor Blue = new(.2f, .4f, .8f);
    private static readonly DrawColor Ink = new(.9f, .8f, .7f, .6f);
    private static readonly TextStyle Style = new("Test font", 16);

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
    public void BorderOnlyAnonymousElementNeedsNeitherBackgroundNorInteraction()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementDescription root = new(null, new()
        {
            Layout = new() { Width = ElementSize.Fixed(80), Height = ElementSize.Fixed(40) },
            Border = new(Blue)
        }, []);

        ElementFrame frame = adapter.Arrange([root], 200, 100);

        Assert.Equal(new RoundedBorderCommand(new(0, 0, 80, 40), 0, 1, Blue), Assert.Single(frame.Commands));
        ArrangedElement element = Assert.Single(frame.Elements);
        Assert.Null(element.Id);
        Assert.Null(element.Options.Background);
        Assert.Null(element.Options.Interaction);
        Assert.Null(frame.HitTest(0, 0));
        Assert.Null(frame.HitTest(40, 20));
    }

    [Fact]
    public void TextLeafPaintsBackgroundThenTextThenBorder()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(Single(new()
        {
            Layout = new(Padding: 4),
            Background = new(Blue, 3),
            Text = new("Label", Style, Ink),
            Border = new(Ink, 2, 7)
        }), 200, 100);

        Assert.Collection(frame.Commands,
            command => Assert.Equal(new RoundedRectangleCommand(new(0, 0, 58, 28), 3, Blue), command),
            command => Assert.Equal(new TextBoxCommand("Label", Style, new(4, 4, 50, 20), false, Ink), command),
            command => Assert.Equal(new RoundedBorderCommand(new(0, 0, 58, 28), 7, 2, Ink), command));
    }

    [Fact]
    public void NestedBordersOverlayTheirOwnContentWithChildBorderBeforeParentBorder()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementDescription child = new("child", new()
        {
            Background = new(Ink),
            Text = new("Child", Style, Blue),
            Border = new(Blue, 2, 3)
        }, []);
        ElementDescription parent = new("parent", new()
        {
            Layout = new(Padding: 4),
            Background = new(Blue),
            Border = new(Ink, 4, 8)
        }, [child]);

        ElementFrame frame = adapter.Arrange([parent], 200, 100);
        DrawRect parentBounds = frame.Elements[0].Bounds;
        DrawRect childBounds = frame.Elements[1].Bounds;

        Assert.Equal(new DrawRect(0, 0, 58, 28), parentBounds);
        Assert.Equal(new DrawRect(4, 4, 50, 20), childBounds);
        Assert.Collection(frame.Commands,
            command => Assert.Equal(new RoundedRectangleCommand(parentBounds, 0, Blue), command),
            command => Assert.Equal(new RoundedRectangleCommand(childBounds, 0, Ink), command),
            command => Assert.Equal(new TextBoxCommand("Child", Style, childBounds, false, Blue), command),
            command => Assert.Equal(new RoundedBorderCommand(childBounds, 3, 2, Blue), command),
            command => Assert.Equal(new RoundedBorderCommand(parentBounds, 8, 4, Ink), command));
        Assert.Equal(new[] { "parent", "child" }, frame.Elements.Select(element => element.Id));
    }

    [Fact]
    public void FractionalDipWidthRadiusAndStraightAlphaArePreserved()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        DrawColor color = new(.125f, .375f, .625f, .25f);
        ElementFrame frame = adapter.Arrange(Single(new()
        {
            Layout = new() { Width = ElementSize.Fixed(80.5f), Height = ElementSize.Fixed(40.25f) },
            Border = new(color, .75f, 8.125f)
        }), 200, 100);

        RoundedBorderCommand border = Assert.IsType<RoundedBorderCommand>(Assert.Single(frame.Commands));
        Assert.Equal(new DrawRect(0, 0, 80.5f, 40.25f), border.Bounds);
        Assert.Equal(.75f, border.Width);
        Assert.Equal(8.125f, border.Radius);
        Assert.Equal(color, border.Color);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ZeroWidthProducesNoCommandAndLeavesOtherAspectsUnchanged(bool withContent)
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementOptions options = new()
        {
            Layout = new() { Width = ElementSize.Fixed(80), Height = ElementSize.Fixed(40) },
            Background = withContent ? new(Blue, 6) : null,
            Text = withContent ? new("Label", Style, Ink) : null,
            Interaction = new("activate", 5)
        };
        ElementFrame plain = adapter.Arrange(Single(options), 200, 100);
        ElementFrame zero = adapter.Arrange(Single(options with { Border = new(Ink, 0, 8.5f) }), 200, 100);

        Assert.DoesNotContain(zero.Commands, command => command is RoundedBorderCommand);
        Assert.Equal(plain.Commands.ToArray(), zero.Commands.ToArray());
        Assert.Equal(withContent ? 2 : 0, zero.Commands.Count);
        AssertSameLayoutAndHits(plain, zero);
    }

    [Theory]
    [InlineData(.5f, 0f)]
    [InlineData(3f, 8.25f)]
    [InlineData(100f, 100f)]
    public void BorderDoesNotReserveSpaceOrChangeIdentityOtherPaintOrHits(float width, float radius)
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame plain = adapter.Arrange(Tree(null), 200, 100);
        ElementFrame bordered = adapter.Arrange(Tree(new(Ink, width, radius)), 200, 100);

        AssertSameLayoutAndHits(plain, bordered);
        Assert.Equal(plain.Commands.ToArray(), bordered.Commands.Where(command => command is not RoundedBorderCommand).ToArray());
        Assert.Equal(2, bordered.Commands.OfType<RoundedBorderCommand>().Count());
        Assert.Equal(new DrawRect(4, 4, 50, 20), plain.Elements[1].Bounds);
        Assert.Equal(new DrawRect(60, 4, 40, 30), plain.Elements[2].Bounds);
    }

    [Theory]
    [InlineData(0f, 15f, 5f, false)]
    [InlineData(15f, 0f, 5f, false)]
    [InlineData(15f, 12f, 0f, true)]
    public void BackgroundBorderAndHitRadiiAreIndependent(float fillRadius, float borderRadius, float hitRadius, bool cornerHits)
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(Single(new()
        {
            Layout = new() { Width = ElementSize.Fixed(40), Height = ElementSize.Fixed(40) },
            Background = new(Blue, fillRadius),
            Border = new(Ink, 2, borderRadius),
            Interaction = new("activate", hitRadius)
        }), 100, 100);

        Assert.Equal(fillRadius, Assert.IsType<RoundedRectangleCommand>(frame.Commands[0]).Radius);
        Assert.Equal(borderRadius, Assert.IsType<RoundedBorderCommand>(frame.Commands[1]).Radius);
        Assert.Equal(cornerHits, frame.HitTest(0, 0) is not null);
        Assert.Same(Assert.Single(frame.Elements), frame.HitTest(20, 20));
        Assert.Null(frame.HitTest(40, 20));
    }

    [Fact]
    public void ParentBorderPaintedLastDoesNotStealInteractiveChildHit()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(Tree(new(Ink, 20, 10)), 200, 100);
        ArrangedElement parent = frame.Elements[0];
        ArrangedElement child = Assert.Single(frame.Elements, element => element.Id == "child");

        Assert.Equal(parent.Bounds, Assert.IsType<RoundedBorderCommand>(frame.Commands[^1]).Bounds);
        Assert.Same(child, frame.HitTest(child.Bounds.X + 1, child.Bounds.Y + 1));
        Assert.Same(parent, frame.HitTest(120, 20));
        Assert.Null(frame.HitTest(0, 0));
    }

    [Theory]
    [InlineData(-.5f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void InvalidWidthRejectsBeforeTextMeasurementAndAdapterRecovers(float width)
    {
        AssertRejectedBeforeMeasurementAndRecovers(new(Ink, width, 4), "border width");
    }

    [Theory]
    [InlineData(-.5f, 1f)]
    [InlineData(float.NaN, 1f)]
    [InlineData(float.PositiveInfinity, 1f)]
    [InlineData(float.NegativeInfinity, 1f)]
    [InlineData(-.5f, 0f)]
    [InlineData(float.NaN, 0f)]
    [InlineData(float.PositiveInfinity, 0f)]
    [InlineData(float.NegativeInfinity, 0f)]
    public void InvalidRadiusRejectsEvenForZeroWidthBeforeMeasurementAndAdapterRecovers(float radius, float width)
    {
        AssertRejectedBeforeMeasurementAndRecovers(new(Ink, width, radius), "border radius");
    }

    [Theory]
    [InlineData(ButtonVisual.Normal, 1000, true)]
    [InlineData(ButtonVisual.Hover, 680, false)]
    [InlineData(ButtonVisual.Pressed, 1000, false)]
    public void DemoOutlineRemovesOnlyButtonFillAndKeepsLabelBorderLayoutAndHits(ButtonVisual visual, int width, bool spacious)
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame filled = adapter.Arrange(
            LayoutExperiment.BuildDescription(spacious: spacious, buttonVisual: visual), width, 420);
        ElementFrame outline = adapter.Arrange(
            LayoutExperiment.BuildDescription(spacious: spacious, buttonVisual: visual, outlineButton: true), width, 420);
        ArrangedElement filledButton = Button(filled);
        ArrangedElement outlineButton = Button(outline);
        ArrangedElement filledResetButton = ResetButton(filled);
        RoundedRectangleCommand fill = Assert.Single(filled.Commands.OfType<RoundedRectangleCommand>(),
            command => command.Bounds == filledButton.Bounds);
        RoundedRectangleCommand resetFill = Assert.Single(filled.Commands.OfType<RoundedRectangleCommand>(),
            command => command.Bounds == filledResetButton.Bounds);

        Assert.NotNull(filledButton.Options.Background);
        Assert.Equal(filledButton.Options with { Background = null }, outlineButton.Options);
        Assert.Equal(filled.Commands.Where(command => command != fill && command != resetFill).ToArray(), outline.Commands.ToArray());
        Assert.DoesNotContain(outline.Commands.OfType<RoundedRectangleCommand>(), command =>
            command.Bounds == outlineButton.Bounds || command.Bounds == ResetButton(outline).Bounds);
        AssertSameLayoutAndHits(filled, outline);
        AssertButtonLabelHit(outline);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DemoStatesChangeBorderWidthWithoutChangingGeometryIdentityOrHitRegion(bool outline)
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame normal = adapter.Arrange(LayoutExperiment.BuildDescription(outlineButton: outline), 1000, 420);

        foreach ((ButtonVisual visual, float width) in new[]
        {
            (ButtonVisual.Normal, 1f), (ButtonVisual.Hover, 2f), (ButtonVisual.Pressed, 3f)
        })
        {
            ElementFrame frame = adapter.Arrange(
                LayoutExperiment.BuildDescription(buttonVisual: visual, outlineButton: outline), 1000, 420);
            RoundedBorderCommand border = Assert.Single(frame.Commands.OfType<RoundedBorderCommand>(),
                command => command.Bounds == Button(frame).Bounds);

            Assert.Equal(width, border.Width);
            Assert.Equal(8f, border.Radius);
            Assert.Equal(new DrawColor(.80f, .90f, 1, .85f), border.Color);
            Assert.Equal(Button(frame).Bounds, border.Bounds);
            Assert.Equal(new ElementInteraction("increment", 8), Button(frame).Options.Interaction);
            AssertSameLayoutAndHits(normal, frame);
            AssertButtonLabelHit(frame);
            TextBoxCommand label = Assert.Single(frame.Commands.OfType<TextBoxCommand>(), command => command.Text == "Add");
            Assert.True(frame.Commands.ToList().IndexOf(border) > frame.Commands.ToList().IndexOf(label));
        }
    }

    [Fact]
    public void LayoutConvenienceReturnsTheSameBorderCommandsAsArrange()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        IReadOnlyList<ElementDescription> roots = Tree(new(Ink, 1.25f, 6.5f));
        ElementFrame frame = adapter.Arrange(roots, 200, 100);
        IReadOnlyList<DrawCommand> commands = adapter.Layout(roots, 200, 100);

        Assert.NotEmpty(commands.OfType<RoundedBorderCommand>());
        Assert.Equal(frame.Commands.ToArray(), commands.ToArray());
    }

    [Fact]
    public void BorderCommandsAndHitsRemainManagedSnapshotsAfterRebuildAndDisposal()
    {
        ElementFrame original;
        DrawCommand[] commands;
        using (var adapter = new ClayLayoutAdapter(new Measuring()))
        {
            original = adapter.Arrange(Tree(new(Ink, .75f, 8)), 200, 100);
            commands = original.Commands.ToArray();
            ElementFrame rebuilt = adapter.Arrange(Tree(new(Blue, 3, 0)), 300, 100);
            Assert.NotEqual(original.Elements[0].Bounds, rebuilt.Elements[0].Bounds);
        }

        Assert.Equal(commands, original.Commands.ToArray());
        Assert.Equal(.75f, Assert.IsType<RoundedBorderCommand>(original.Commands[^1]).Width);
        Assert.Same(original.Elements[2], original.HitTest(61, 5));
    }

    private static void AssertRejectedBeforeMeasurementAndRecovers(ElementBorder border, string parameter)
    {
        var measuring = new Measuring();
        using var adapter = new ClayLayoutAdapter(measuring);
        ElementOptions options = new() { Border = border, Text = new("Label", Style, Ink) };

        ArgumentOutOfRangeException error = Assert.Throws<ArgumentOutOfRangeException>(() =>
            adapter.Arrange(Single(options), 200, 100));
        Assert.Equal(parameter, error.ParamName);
        Assert.Equal(0, measuring.Calls);

        ElementFrame recovered = adapter.Arrange(Single(options with { Border = new(Blue, 1.5f, 4) }), 200, 100);
        Assert.Equal(1, measuring.Calls);
        Assert.Equal(new DrawRect(0, 0, 50, 20), Assert.Single(recovered.Elements).Bounds);
        Assert.Collection(recovered.Commands,
            command => Assert.IsType<TextBoxCommand>(command),
            command => Assert.Equal(new RoundedBorderCommand(new(0, 0, 50, 20), 4, 1.5f, Blue), command));
    }

    private static IReadOnlyList<ElementDescription> Single(ElementOptions options) =>
        [new("box", options, [])];

    private static IReadOnlyList<ElementDescription> Tree(ElementBorder? border) =>
    [
        new("parent", new()
        {
            Layout = new(ElementDirection.Row, Padding: 4, Gap: 6)
            {
                Width = ElementSize.Grow, Height = ElementSize.Fixed(60)
            },
            Background = new(Blue, 2),
            Border = border,
            Interaction = new("parent-action", 7)
        },
        [
            new(null, new() { Text = new("Label", Style, Ink) }, []),
            new("child", new()
            {
                Layout = new() { Width = ElementSize.Fixed(40), Height = ElementSize.Fixed(30) },
                Background = new(Ink, 3),
                Border = border,
                Interaction = new("child-action")
            }, [])
        ])
    ];

    private static void AssertSameLayoutAndHits(ElementFrame expected, ElementFrame actual)
    {
        Assert.Equal(expected.Viewport, actual.Viewport);
        Assert.Equal(expected.Elements.Select(element => (element.Path, element.Id, element.Bounds, element.Options.Interaction)),
            actual.Elements.Select(element => (element.Path, element.Id, element.Bounds, element.Options.Interaction)));
        foreach (ArrangedElement element in expected.Elements)
        {
            DrawRect bounds = element.Bounds;
            foreach ((float x, float y) in new[]
            {
                (bounds.X, bounds.Y), (bounds.X + .25f, bounds.Y + .25f),
                (bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2),
                (bounds.Right - .25f, bounds.Bottom - .25f),
                (bounds.Right, bounds.Y), (bounds.X, bounds.Bottom)
            })
            {
                Assert.Equal(expected.HitTest(x, y)?.Path, actual.HitTest(x, y)?.Path);
            }
        }
        Assert.Null(actual.HitTest(-1, -1));
        Assert.Null(actual.HitTest(actual.Viewport.Right, actual.Viewport.Bottom));
    }

    private static ArrangedElement Button(ElementFrame frame) =>
        Assert.Single(frame.Elements, element => element.Options.Interaction?.Action == "increment");

    private static ArrangedElement ResetButton(ElementFrame frame) =>
        Assert.Single(frame.Elements, element => element.Options.Interaction?.Action == "reset");

    private static void AssertButtonLabelHit(ElementFrame frame)
    {
        ArrangedElement label = Assert.Single(frame.Elements, element => element.Options.Text?.Content == "Add");
        Assert.Null(label.Options.Interaction);
        Assert.Same(Button(frame), frame.HitTest(label.Bounds.X + label.Bounds.Width / 2, label.Bounds.Y + label.Bounds.Height / 2));
        Assert.Null(frame.HitTest(Button(frame).Bounds.X, Button(frame).Bounds.Y));
    }
}
