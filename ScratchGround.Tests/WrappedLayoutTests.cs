using ScratchGround;

namespace ScratchGround.Tests;

// Native win-x64 integration tests; fake metrics deliberately avoid installed fonts and DirectWrite.
public class WrappedLayoutTests
{
    private static readonly TextStyle Style = new("Test font", 16, 700);
    private static readonly DrawColor Ink = new(.2f, .4f, .8f);

    [Theory]
    [InlineData("日本語🙂 e\u0301 العربية\nsecond\r\nthird")]
    [InlineData("")]
    [InlineData("  \t\n  ")]
    public void MeasuresWholeStringOnceAtFractionalContentWidthAndPreservesPaint(string content)
    {
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);
        ElementDescription label = Wrapped(84.5f, content: content);
        label = label with
        {
            Options = label.Options with
            {
                Background = new(Ink, 3.5f),
                Border = new(Ink, 1.5f, 3.5f)
            }
        };

        ElementFrame frame = adapter.Arrange([label], 200, 200);

        Assert.Equal((content, Style, TextShape.WrappedTo(80.5f)), Assert.Single(measuring.ShapedCalls));
        Assert.Empty(measuring.SingleLineCalls);
        ArrangedElement element = Assert.Single(frame.Elements);
        Assert.Equal("label", element.Id);
        Assert.Equal(label.Options, element.Options);
        Assert.Equal(new DrawRect(0, 0, 84.5f, 26.25f), element.Bounds);
        Assert.Collection(frame.Commands,
            command => Assert.Equal(new RoundedRectangleCommand(element.Bounds, 3.5f, Ink),
                Assert.IsType<RoundedRectangleCommand>(command)),
            command => Assert.Equal(new TextBoxCommand(content, Style,
                    new(2, 2, 80.5f, 22.25f), true, Ink),
                Assert.IsType<TextBoxCommand>(command)),
            command => Assert.Equal(new RoundedBorderCommand(element.Bounds, 3.5f, 1.5f, Ink),
                Assert.IsType<RoundedBorderCommand>(command)));
    }

    [Fact]
    public void ChangedFixedWidthRemeasuresFitHeightMovesSiblingAndLeavesOwnedSnapshotsIntact()
    {
        Measuring measuring = new()
        {
            Metrics = (_, _, shape) => new(shape.MaxWidth, MathF.Ceiling(160 / shape.MaxWidth) * 10)
        };
        ElementFrame wide;
        ElementFrame narrow;
        using (var adapter = new ClayLayoutAdapter(measuring))
        {
            wide = adapter.Arrange(Column(84), 300, 300);
            narrow = adapter.Arrange(Column(44), 300, 300);
            Assert.Empty(adapter.Arrange([], 300, 300).Elements);
        }

        Assert.Equal(new DrawRect(0, 0, 300, 300), wide.Viewport);
        Assert.Equal(new DrawRect(0, 0, 90, 42), wide.Elements[0].Bounds);
        Assert.Equal(new DrawRect(3, 3, 84, 24), wide.Elements[1].Bounds);
        Assert.Equal(new DrawRect(3, 32, 12, 7), wide.Elements[2].Bounds);
        Assert.Equal(new DrawRect(5, 5, 80, 20), Text(wide).Bounds);
        Assert.Equal(new DrawRect(0, 0, 50, 62), narrow.Elements[0].Bounds);
        Assert.Equal(new DrawRect(3, 3, 44, 44), narrow.Elements[1].Bounds);
        Assert.Equal(new DrawRect(3, 52, 12, 7), narrow.Elements[2].Bounds);
        Assert.Equal(new DrawRect(5, 5, 40, 40), Text(narrow).Bounds);
        Assert.Equal(wide.Elements.Select(element => element.Path), narrow.Elements.Select(element => element.Path));
        Assert.Equal(3, wide.Elements.Count);
        Assert.Equal(3, narrow.Elements.Count);
        Assert.True(Text(wide).Wrap);
        Assert.True(Text(narrow).Wrap);
        Assert.Collection(measuring.ShapedCalls,
            call => Assert.Equal(TextShape.WrappedTo(80), call.Shape),
            call => Assert.Equal(TextShape.WrappedTo(40), call.Shape));
        Assert.Empty(measuring.SingleLineCalls);
    }

    [Theory]
    [InlineData(false, 30, 26)]
    [InlineData(true, 110, 106)]
    public void ExplicitFixedAndGrowHeightsDoNotBecomeMeasuredFitHeight(bool grow, float boxHeight, float textHeight)
    {
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);
        ElementDescription parent = new("parent", new()
        {
            Layout = new(Padding: 5)
            {
                Width = ElementSize.Fixed(200), Height = ElementSize.Fixed(120)
            }
        }, [Wrapped(64, height: grow ? ElementSize.Grow : ElementSize.Fixed(30))]);

        ElementFrame frame = adapter.Arrange([parent], 300, 300);

        Assert.Equal(new DrawRect(5, 5, 64, boxHeight), frame.Elements[1].Bounds);
        Assert.Equal(new DrawRect(7, 7, 60, textHeight), Text(frame).Bounds);
        Assert.True(Text(frame).Wrap);
        Assert.Equal(TextShape.WrappedTo(60), Assert.Single(measuring.ShapedCalls).Shape);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 12.5f)]
    [InlineData(200, 0)]
    public void FiniteNonnegativeMetricsAreAcceptedWithoutReplacingFixedWidth(float measuredWidth, float measuredHeight)
    {
        Measuring measuring = new() { Metrics = (_, _, _) => new(measuredWidth, measuredHeight) };
        using var adapter = new ClayLayoutAdapter(measuring);

        ElementFrame frame = adapter.Arrange([Wrapped(44)], 300, 300);

        Assert.Equal(new DrawRect(0, 0, 44, measuredHeight + 4), Assert.Single(frame.Elements).Bounds);
        Assert.Equal(new DrawRect(2, 2, 40, measuredHeight), Text(frame).Bounds);
    }

    [Theory]
    [InlineData(ElementSizeMode.Fit)]
    public void WrappedFitUnderFitWidthParentStillRejectsAndAllowsRecovery(ElementSizeMode mode)
    {
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);
        ElementDescription label = Wrapped();
        label = label with
        {
            Options = label.Options with { Layout = label.Options.Layout with { Width = new(mode) } }
        };

        ElementDescription parent = new("parent", new(), [label]);
        Assert.Throws<NotSupportedException>(() => adapter.Arrange([parent], 300, 300));
        Assert.Empty(measuring.ShapedCalls);
        AssertRecovered(adapter);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(3.5f)]
    [InlineData(4)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void FixedWidthMustLeaveFinitePositiveContentWidth(float width)
    {
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);

        Assert.Throws<ArgumentOutOfRangeException>(() => adapter.Arrange([Wrapped(width)], 300, 300));
        Assert.Empty(measuring.ShapedCalls);
        AssertRecovered(adapter);
    }

    [Fact]
    public void PlainMeasurerRejectsFixedWrappedTextButStillSupportsSingleLine()
    {
        PlainMeasuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);
        Assert.Throws<NotSupportedException>(() => adapter.Arrange([Wrapped()], 300, 300));
        Assert.Equal(0, measuring.Calls);

        ElementDescription label = Wrapped();
        label = label with { Options = label.Options with { Text = new("plain", Style, Ink) } };
        ElementFrame frame = adapter.Arrange([label], 300, 300);
        Assert.Equal(1, measuring.Calls);
        Assert.Equal(new TextBoxCommand("plain", Style, new(2, 2, 80, 9), false, Ink), Text(frame));
    }

    [Fact]
    public void SingleLineWithShapedMeasurerStillUsesOriginalMeasurementOverloadAndFitSizing()
    {
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);
        ElementDescription label = new("plain", new()
        {
            Layout = new(Padding: 2), Text = new("unwrapped", Style, Ink)
        }, []);

        ElementFrame frame = adapter.Arrange([label], 300, 300);

        Assert.Equal(("unwrapped", Style), Assert.Single(measuring.SingleLineCalls));
        Assert.Empty(measuring.ShapedCalls);
        Assert.Equal(new DrawRect(0, 0, 17, 13), Assert.Single(frame.Elements).Bounds);
        Assert.Equal(new TextBoxCommand("unwrapped", Style, new(2, 2, 13, 9), false, Ink), Text(frame));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TextWithChildrenRemainsUnsupported(bool wrap)
    {
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);
        ElementDescription label = Wrapped();
        label = label with
        {
            Options = label.Options with { Text = new("parent text", Style, Ink, wrap) },
            Children = [new("child", new(), [])]
        };

        Assert.Throws<NotSupportedException>(() => adapter.Arrange([label], 300, 300));
        Assert.Empty(measuring.ShapedCalls);
        Assert.Empty(measuring.SingleLineCalls);
        AssertRecovered(adapter);
    }

    [Theory]
    [InlineData(-1, 20)]
    [InlineData(20, -1)]
    [InlineData(float.NaN, 20)]
    [InlineData(20, float.NaN)]
    [InlineData(float.PositiveInfinity, 20)]
    [InlineData(20, float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity, 20)]
    [InlineData(20, float.NegativeInfinity)]
    public void InvalidShapedMetricsRejectBeforeNativeLayoutAndAllowRecovery(float width, float height)
    {
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);
        AssertRecovered(adapter);
        measuring.Metrics = (_, _, _) => new(width, height);

        Assert.Throws<ArgumentOutOfRangeException>(() => adapter.Arrange([Wrapped()], 300, 300));

        measuring.Metrics = (_, _, _) => new(13.5f, 22.25f);
        AssertRecovered(adapter);
    }

    [Fact]
    public void MeasurementExceptionPropagatesUnchangedAndAdapterCanBeReused()
    {
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);
        AssertRecovered(adapter);
        var failure = new InvalidOperationException("fake shaping failed");
        measuring.Metrics = (_, _, _) => throw failure;

        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => adapter.Arrange(Column(84), 300, 300)));

        measuring.Metrics = (_, _, _) => new(13.5f, 22.25f);
        AssertRecovered(adapter);
    }

    [Fact]
    public void WrappedFixedLeavesDoNotConsumeHundredFitOnlyMeasurementClipBudget()
    {
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);
        ElementDescription[] roots = Enumerable.Range(0, 100).Select(index =>
            new ElementDescription($"plain{index}", new() { Text = new("x", Style, Ink) }, []))
            .Concat(Enumerable.Range(0, 101).Select(index => Wrapped(44) with { Id = $"wrapped{index}" }))
            .ToArray();

        ElementFrame frame = adapter.Arrange(roots, 300, 10000);

        Assert.Equal(201, frame.Elements.Count);
        Assert.Equal(201, frame.Commands.Count);
        Assert.Equal(100, measuring.SingleLineCalls.Count);
        Assert.Equal(101, measuring.ShapedCalls.Count);
        Assert.All(frame.Commands.Take(100), command => Assert.False(Assert.IsType<TextBoxCommand>(command).Wrap));
        Assert.All(frame.Commands.Skip(100), command => Assert.True(Assert.IsType<TextBoxCommand>(command).Wrap));
        Assert.All(measuring.ShapedCalls, call => Assert.Equal(TextShape.WrappedTo(40), call.Shape));
    }

    public static IEnumerable<object[]> WrappedDemoCases()
    {
        foreach (var (width, height, spacious) in new[]
        {
            (240, 300, false),
            (680, 420, false), (680, 420, true),
            (1000, 420, false), (1000, 420, true)
        })
        foreach (bool longLabels in new[] { false, true })
        foreach (int wrappedWidth in new[] { 180, 320 })
        {
            yield return [width, height, spacious, longLabels, wrappedWidth];
        }
    }

    [Theory]
    [MemberData(nameof(WrappedDemoCases))]
    public void WrappedDemoFitsViewportAndKeepsParagraphFlowAndAddAction(
        int width, int height, bool spacious, bool longLabels, int requestedWidth)
    {
        DemoMeasuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);
        // Match Run's viewport clamp rather than asking a fixed paragraph to shrink itself.
        float wrappedWidth = Math.Min(requestedWidth, width - 2 * (spacious ? 24 : 12));
        var roots = LayoutExperiment.BuildDescription(longLabels: longLabels, spacious: spacious,
            wrappedWidth: wrappedWidth);

        ElementFrame frame = adapter.Arrange(roots, width, height);

        foreach (ArrangedElement element in frame.Elements)
        {
            AssertWithinViewport(element.Bounds);
        }
        foreach (DrawCommand command in frame.Commands)
        {
            AssertWithinViewport(command switch
            {
                RoundedRectangleCommand rectangle => rectangle.Bounds,
                RoundedBorderCommand border => border.Bounds,
                TextBoxCommand text => text.Bounds,
                _ => throw new InvalidOperationException("Unexpected demo drawing command.")
            });
        }

        ArrangedElement paragraph = Assert.Single(frame.Elements, element => element.Id == "paragraph");
        ArrangedElement after = Assert.Single(frame.Elements, element => element.Id == "after-paragraph");
        ArrangedElement tiles = Assert.Single(frame.Elements, element => element.Id == "tiles");
        ElementText authoredText = Assert.IsType<ElementText>(paragraph.Options.Text);
        TextBoxCommand wrapped = Assert.Single(frame.Commands.OfType<TextBoxCommand>(), command => command.Wrap);
        Assert.True(authoredText.Wrap);
        Assert.Contains("\n", authoredText.Content);
        Assert.Equal(authoredText.Content, wrapped.Text);
        Assert.Equal(authoredText.Style, wrapped.Style);
        Assert.Equal(authoredText.Color, wrapped.Color);
        Assert.Equal(wrappedWidth, paragraph.Bounds.Width);
        Assert.Equal((authoredText.Content, TextShape.WrappedTo(wrappedWidth - 16)),
            Assert.Single(measuring.ShapedCalls));
        float measuredHeight = DemoMeasuring.WrappedSize(authoredText.Content, wrappedWidth - 16).Height;
        Assert.Equal(measuredHeight + 16, paragraph.Bounds.Height);
        Assert.Equal(new DrawRect(paragraph.Bounds.X + 8, paragraph.Bounds.Y + 8,
            wrappedWidth - 16, measuredHeight), wrapped.Bounds);
        Assert.Equal(paragraph.Bounds.Bottom + tiles.Options.Layout.Gap, after.Bounds.Y);
        Assert.Equal(14f, after.Bounds.Height);
        Assert.False(Assert.Single(frame.Commands.OfType<TextBoxCommand>(),
            command => command.Text == after.Options.Text!.Value.Content).Wrap);

        ArrangedElement add = Assert.Single(frame.Elements, element => element.Id == "add");
        Assert.Equal("/n5:panel/n6:header/n3:add", add.Path);
        Assert.Equal("increment", add.Options.Interaction?.Action);
        Assert.Same(add, frame.HitTest(add.Bounds.X + add.Bounds.Width / 2,
            add.Bounds.Y + add.Bounds.Height / 2));
        Assert.Contains(frame.Commands.OfType<TextBoxCommand>(),
            command => command.Text == (longLabels ? "Add item" : "Add") && !command.Wrap);

        void AssertWithinViewport(DrawRect bounds)
        {
            Assert.InRange(bounds.X, 0, width);
            Assert.InRange(bounds.Y, 0, height);
            Assert.InRange(bounds.Width, 0, width);
            Assert.InRange(bounds.Height, 0, height);
            Assert.InRange(bounds.Right, 0, width + .01f);
            Assert.InRange(bounds.Bottom, 0, height + .01f);
        }
    }

    private static ElementDescription Wrapped(float width = 84, float padding = 2,
        string content = "wrapped text", ElementSize? height = null) => new("label", new()
        {
            Layout = new(Padding: padding) { Width = ElementSize.Fixed(width), Height = height ?? ElementSize.Fit },
            Text = new(content, Style, Ink, Wrap: true)
        }, []);

    private static IReadOnlyList<ElementDescription> Column(float width) =>
    [
        new("parent", new() { Layout = new(Padding: 3, Gap: 5) },
        [
            Wrapped(width),
            new("sibling", new()
            {
                Layout = new() { Width = ElementSize.Fixed(12), Height = ElementSize.Fixed(7) }
            }, [])
        ])
    ];

    private static TextBoxCommand Text(ElementFrame frame) => Assert.IsType<TextBoxCommand>(Assert.Single(frame.Commands));

    private static void AssertRecovered(ClayLayoutAdapter adapter)
    {
        ElementFrame frame = adapter.Arrange([Wrapped()], 300, 300);
        Assert.Equal(new DrawRect(0, 0, 84, 26.25f), Assert.Single(frame.Elements).Bounds);
        Assert.Equal(new TextBoxCommand("wrapped text", Style, new(2, 2, 80, 22.25f), true, Ink), Text(frame));
    }

    private sealed class Measuring : ITextLayoutMeasurer
    {
        public List<(string Text, TextStyle Style, TextShape Shape)> ShapedCalls { get; } = [];
        public List<(string Text, TextStyle Style)> SingleLineCalls { get; } = [];
        public Func<string, TextStyle, TextShape, TextSize> Metrics { get; set; } = (_, _, _) => new(13.5f, 22.25f);

        public TextSize Measure(string text, TextStyle style)
        {
            SingleLineCalls.Add((text, style));
            return new(13, 9);
        }

        public TextSize Measure(string text, TextStyle style, TextShape shape)
        {
            ShapedCalls.Add((text, style, shape));
            return Metrics(text, style, shape);
        }
    }

    private sealed class DemoMeasuring : ITextLayoutMeasurer
    {
        public List<(string Text, TextShape Shape)> ShapedCalls { get; } = [];

        public TextSize Measure(string text, TextStyle style) => new(text.Length * 5, 14);

        public TextSize Measure(string text, TextStyle style, TextShape shape)
        {
            ShapedCalls.Add((text, shape));
            return WrappedSize(text, shape.MaxWidth);
        }

        public static TextSize WrappedSize(string text, float width)
        {
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            int charactersPerLine = Math.Max(1, (int)MathF.Floor(width / 5));
            int lineCount = lines.Sum(line => Math.Max(1, (line.Length + charactersPerLine - 1) / charactersPerLine));
            return new(Math.Min(width, lines.Max(line => line.Length) * 5), lineCount * 14);
        }
    }

    private sealed class PlainMeasuring : ITextMeasurer
    {
        public int Calls { get; private set; }

        public TextSize Measure(string text, TextStyle style)
        {
            Calls++;
            return new(13, 9);
        }
    }
}
