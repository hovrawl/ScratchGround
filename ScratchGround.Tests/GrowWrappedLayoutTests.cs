using ScratchGround;

namespace ScratchGround.Tests;

// Native win-x64 integration tests; deterministic metrics test reflow, not font line breaking.
public class GrowWrappedLayoutTests
{
    private static readonly TextStyle Style = new("Test font", 16, 700);
    private static readonly DrawColor Ink = new(.2f, .4f, .8f);

    [Theory]
    [InlineData("日本語🙂 e\u0301 العربية\nsecond\r\nthird")]
    [InlineData("")]
    [InlineData("  \t\n  ")]
    [InlineData("one-very-long-unbroken-string-without-word-boundaries")]
    public void TopLevelGrowMeasuresOriginalStringOnceAtFractionalResolvedWidth(string content)
    {
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);
        ElementDescription paragraph = Paragraph(content: content) with
        {
            Options = Paragraph(content: content).Options with
            {
                Background = new(Ink, 3.5f),
                Border = new(Ink, 1.5f, 3.5f),
                Interaction = new("paragraph")
            }
        };

        ElementFrame frame = adapter.Arrange([paragraph], 84.5f, 200);

        Assert.Equal((content, Style, TextShape.WrappedTo(80.5f)), Assert.Single(measuring.ShapedCalls));
        Assert.Empty(measuring.SingleLineCalls);
        ArrangedElement element = Assert.Single(frame.Elements);
        Assert.Equal("paragraph", element.Id);
        Assert.Equal(paragraph.Options, element.Options);
        Assert.Equal(new DrawRect(0, 0, 84.5f, 26.25f), element.Bounds);
        Assert.Equal(element, frame.HitTest(3, 3));
        Assert.Collection(frame.Commands,
            command => Assert.Equal(new RoundedRectangleCommand(element.Bounds, 3.5f, Ink), command),
            command => Assert.Equal(new TextBoxCommand(content, Style, new(2, 2, 80.5f, 22.25f), true, Ink), command),
            command => Assert.Equal(new RoundedBorderCommand(element.Bounds, 3.5f, 1.5f, Ink), command));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ViewportOrFixedParentWidthRemeasuresHeightAndMovesFollowingSiblings(bool fixedParent)
    {
        Measuring measuring = new() { Metrics = (_, _, shape) => Reflow(shape, 160) };
        using var adapter = new ClayLayoutAdapter(measuring);
        ElementDescription Tree(float width) => Column("parent",
            fixedParent ? ElementSize.Fixed(width) : ElementSize.Grow, 3, 5,
            Paragraph(), Box("after", 12, 7));

        ElementFrame wide = adapter.Arrange([Tree(90)], fixedParent ? 300 : 90, 300);
        ElementFrame narrow = adapter.Arrange([Tree(50)], fixedParent ? 300 : 50, 300);
        ElementFrame wideAgain = adapter.Arrange([Tree(90)], fixedParent ? 300 : 90, 300);

        Assert.Equal(new DrawRect(0, 0, 90, 42), Bounds(wide, "parent"));
        Assert.Equal(new DrawRect(3, 3, 84, 24), Bounds(wide, "paragraph"));
        Assert.Equal(new DrawRect(3, 32, 12, 7), Bounds(wide, "after"));
        Assert.Equal(new DrawRect(5, 5, 80, 20), Text(wide).Bounds);
        Assert.Equal(new DrawRect(0, 0, 50, 62), Bounds(narrow, "parent"));
        Assert.Equal(new DrawRect(3, 3, 44, 44), Bounds(narrow, "paragraph"));
        Assert.Equal(new DrawRect(3, 52, 12, 7), Bounds(narrow, "after"));
        Assert.Equal(new DrawRect(5, 5, 40, 40), Text(narrow).Bounds);
        Assert.Equal(wide.Elements.ToArray(), wideAgain.Elements.ToArray());
        Assert.Equal(wide.Commands.ToArray(), wideAgain.Commands.ToArray());
        Assert.Collection(measuring.ShapedCalls,
            call => Assert.Equal(TextShape.WrappedTo(80), call.Shape),
            call => Assert.Equal(TextShape.WrappedTo(40), call.Shape),
            call => Assert.Equal(TextShape.WrappedTo(80), call.Shape));
        Assert.Empty(measuring.SingleLineCalls);
    }

    [Fact]
    public void NestedFixedAndGrowColumnsPropagatePaddingGapsAndMultipleParagraphHeights()
    {
        Measuring measuring = new()
        {
            Metrics = (content, _, shape) => Reflow(shape, content == "first" ? 160 : 240)
        };
        using var adapter = new ClayLayoutAdapter(measuring);
        ElementDescription tree = Column("outer", ElementSize.Fixed(100.5f), 3, 7,
            Column("inner", ElementSize.Grow, 4, 5,
                Paragraph("first", "first", padding: 2),
                Paragraph("second", "second", padding: 3),
                Box("inner-after", 9, 6)),
            Box("outer-after", 11, 8));

        ElementFrame frame = adapter.Arrange([tree], 300, 400);

        Assert.Equal(new DrawRect(0, 0, 100.5f, 105), Bounds(frame, "outer"));
        Assert.Equal(new DrawRect(3, 3, 94.5f, 84), Bounds(frame, "inner"));
        Assert.Equal(new DrawRect(7, 7, 86.5f, 24), Bounds(frame, "first"));
        Assert.Equal(new DrawRect(7, 36, 86.5f, 36), Bounds(frame, "second"));
        Assert.Equal(new DrawRect(7, 77, 9, 6), Bounds(frame, "inner-after"));
        Assert.Equal(new DrawRect(3, 94, 11, 8), Bounds(frame, "outer-after"));
        Assert.Collection(frame.Commands,
            command => Assert.Equal(new TextBoxCommand("first", Style, new(9, 9, 82.5f, 20), true, Ink), command),
            command => Assert.Equal(new TextBoxCommand("second", Style, new(10, 39, 80.5f, 30), true, Ink), command));
        Assert.Collection(measuring.ShapedCalls,
            call => Assert.Equal(("first", Style, TextShape.WrappedTo(82.5f)), call),
            call => Assert.Equal(("second", Style, TextShape.WrappedTo(80.5f)), call));
        Assert.Equal(6, frame.Elements.Count);
        Assert.Empty(measuring.SingleLineCalls);
    }

    [Theory]
    [InlineData(ElementSizeMode.Fit, 26.25f)]
    [InlineData(ElementSizeMode.Fixed, 30)]
    [InlineData(ElementSizeMode.Grow, 98)]
    public void OnlyFitHeightIsReplacedByMeasuredNaturalHeight(ElementSizeMode mode, float expectedHeight)
    {
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);
        ElementDescription parent = Column("parent", ElementSize.Fixed(200), 5, 5,
            Paragraph(height: new ElementSize(mode, 30)), Box("after", 12, 7));
        parent = parent with { Options = parent.Options with { Layout = parent.Options.Layout with { Height = ElementSize.Fixed(120) } } };

        ElementFrame frame = adapter.Arrange([parent], 300, 300);

        Assert.Equal(new DrawRect(5, 5, 190, expectedHeight), Bounds(frame, "paragraph"));
        Assert.Equal(new DrawRect(7, 7, 186, expectedHeight - 4), Text(frame).Bounds);
        Assert.Equal(new DrawRect(5, 10 + expectedHeight, 12, 7), Bounds(frame, "after"));
        Assert.Equal(TextShape.WrappedTo(186), Assert.Single(measuring.ShapedCalls).Shape);
        Assert.Empty(measuring.SingleLineCalls);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 12.5f)]
    [InlineData(200, 0)]
    public void FiniteNonnegativeMetricsDoNotReplaceResolvedGrowWidth(float measuredWidth, float measuredHeight)
    {
        Measuring measuring = new() { Metrics = (_, _, _) => new(measuredWidth, measuredHeight) };
        using var adapter = new ClayLayoutAdapter(measuring);

        ElementFrame frame = adapter.Arrange([Paragraph()], 44.5f, 300);

        Assert.Equal(new DrawRect(0, 0, 44.5f, measuredHeight + 4), Assert.Single(frame.Elements).Bounds);
        Assert.Equal(new DrawRect(2, 2, 40.5f, measuredHeight), Text(frame).Bounds);
        Assert.Equal(TextShape.WrappedTo(Text(frame).Bounds.Width), Assert.Single(measuring.ShapedCalls).Shape);
    }

    [Theory]
    [InlineData(ElementDirection.Row, ElementSizeMode.Fixed, false)]
    [InlineData(ElementDirection.Row, ElementSizeMode.Grow, false)]
    [InlineData(ElementDirection.Row, ElementSizeMode.Fit, false)]
    [InlineData(ElementDirection.Column, ElementSizeMode.Fit, false)]
    [InlineData(ElementDirection.Row, ElementSizeMode.Fixed, true)]
    [InlineData(ElementDirection.Row, ElementSizeMode.Grow, true)]
    [InlineData(ElementDirection.Row, ElementSizeMode.Fit, true)]
    [InlineData(ElementDirection.Column, ElementSizeMode.Fit, true)]
    public void EveryAncestorMustBeColumnWithFixedOrGrowWidthAndFailureAllowsRecovery(
        ElementDirection direction, ElementSizeMode widthMode, bool nested)
    {
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);
        ElementDescription child = nested
            ? Column("intervening", ElementSize.Fixed(80), 0, 0, Paragraph())
            : Paragraph();
        ElementDescription invalid = new("invalid", new()
        {
            Layout = new(direction) { Width = new(widthMode, 100) }
        }, [child]);

        // Even a preceding supported deferred paragraph must not be shaped on a rejected tree.
        Assert.Throws<NotSupportedException>(() => adapter.Arrange([Paragraph("earlier"), invalid], 300, 300));
        Assert.Empty(measuring.ShapedCalls);
        Assert.Empty(measuring.SingleLineCalls);
        AssertRecovered(adapter, measuring);
    }

    [Fact]
    public void LeafDirectionIsNotAnAncestorRestrictionForGrowOrFitWrapping()
    {
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);
        ElementDescription rowLeaf = Paragraph();
        rowLeaf = rowLeaf with { Options = rowLeaf.Options with { Layout = rowLeaf.Options.Layout with { Direction = ElementDirection.Row } } };
        Assert.Equal(80, Text(adapter.Arrange([rowLeaf], 84, 200)).Bounds.Width);
        measuring.ShapedCalls.Clear();
        ElementDescription fit = rowLeaf with
        {
            Options = rowLeaf.Options with { Layout = rowLeaf.Options.Layout with { Width = ElementSize.Fit } }
        };
        ElementFrame frame = adapter.Arrange([fit], 300, 300);
        Assert.Equal(13, Text(frame).Bounds.Width);
        Assert.Equal(TextShape.WrappedTo(13), Assert.Single(measuring.ShapedCalls).Shape);
        Assert.Single(measuring.SingleLineCalls);
    }

    [Fact]
    public void PlainMeasurerIsRejectedBeforeWidthResolutionAndStillSupportsSingleLineGrow()
    {
        PlainMeasuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);

        // Width resolution would leave no content width; lack of shaped measurement must win first.
        Assert.Throws<NotSupportedException>(() => adapter.Arrange([Paragraph(padding: 10)], 10, 200));
        Assert.Equal(0, measuring.Calls);
        ElementDescription single = Paragraph();
        single = single with { Options = single.Options with { Text = new("plain", Style, Ink) } };
        ElementFrame frame = adapter.Arrange([single], 84, 200);
        Assert.Equal(1, measuring.Calls);
        Assert.Equal(new TextBoxCommand("plain", Style, new(2, 2, 80, 9), false, Ink), Text(frame));
    }

    [Theory]
    [InlineData(3.5f)]
    [InlineData(4)]
    public void ResolvedWidthMustLeavePositiveContentWidthBeforeShaping(float viewportWidth)
    {
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);

        Assert.Throws<ArgumentOutOfRangeException>(() => adapter.Arrange([Paragraph()], viewportWidth, 300));
        Assert.Empty(measuring.ShapedCalls);
        Assert.Empty(measuring.SingleLineCalls);
        AssertRecovered(adapter, measuring);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(0)]
    [InlineData(-1)]
    public void InvalidViewportWidthRejectsWithoutMeasurementAndAllowsRecovery(float width)
    {
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);

        Assert.Throws<ArgumentOutOfRangeException>(() => adapter.Arrange([Paragraph()], width, 300));
        Assert.Empty(measuring.ShapedCalls);
        Assert.Empty(measuring.SingleLineCalls);
        AssertRecovered(adapter, measuring);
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
    public void InvalidDeferredMetricsRejectAndAllowRecovery(float width, float height)
    {
        Measuring measuring = new() { Metrics = (_, _, _) => new(width, height) };
        using var adapter = new ClayLayoutAdapter(measuring);

        Assert.Throws<ArgumentOutOfRangeException>(() => adapter.Arrange([Paragraph()], 84, 200));
        Assert.Equal(TextShape.WrappedTo(80), Assert.Single(measuring.ShapedCalls).Shape);
        Assert.Empty(measuring.SingleLineCalls);
        measuring.Metrics = (_, _, _) => new(13.5f, 22.25f);
        AssertRecovered(adapter, measuring);
    }

    [Fact]
    public void LaterParagraphMeasurementExceptionPropagatesUnchangedAndAllowsChangedTreeRecovery()
    {
        var failure = new InvalidOperationException("fake deferred shaping failed");
        Measuring measuring = new()
        {
            Metrics = (content, _, _) => content == "bad" ? throw failure : new(13.5f, 22.25f)
        };
        using var adapter = new ClayLayoutAdapter(measuring);

        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => adapter.Arrange(
            [Column("parent", ElementSize.Grow, 3, 5, Paragraph("good", "good"), Paragraph("bad", "bad"))], 90, 300)));
        Assert.Equal(new[] { "good", "bad" }, measuring.ShapedCalls.Select(call => call.Content));
        Assert.Empty(measuring.SingleLineCalls);
        Assert.Empty(adapter.Arrange([], 50, 200).Elements);
        AssertRecovered(adapter, measuring);
    }

    [Fact]
    public void MixedSingleLineFixedWrappedAndGrowWrappedKeepTheirOwnMeasurementPaths()
    {
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);
        ElementDescription single = Paragraph("single", "unwrapped", width: ElementSize.Fit);
        single = single with { Options = single.Options with { Text = new("unwrapped", Style, Ink) } };

        ElementFrame frame = adapter.Arrange([
            Column("parent", ElementSize.Fixed(100), 3, 5,
                single, Paragraph("fixed", "fixed", width: ElementSize.Fixed(44)), Paragraph("grow", "grow"))
        ], 300, 300);

        Assert.Equal(("unwrapped", Style), Assert.Single(measuring.SingleLineCalls));
        Assert.Equal(2, measuring.ShapedCalls.Count);
        Assert.Contains(("fixed", Style, TextShape.WrappedTo(40)), measuring.ShapedCalls);
        Assert.Contains(("grow", Style, TextShape.WrappedTo(90)), measuring.ShapedCalls);
        Assert.Equal(new DrawRect(3, 3, 17, 13), Bounds(frame, "single"));
        Assert.Equal(new DrawRect(3, 21, 44, 26.25f), Bounds(frame, "fixed"));
        Assert.Equal(new DrawRect(3, 52.25f, 94, 26.25f), Bounds(frame, "grow"));
        Assert.Equal(4, frame.Elements.Count);
        Assert.Equal(3, frame.Commands.Count);
    }

    [Fact]
    public void FixedWrappedTextStillSupportsRowAndFitWidthAncestors()
    {
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);
        ElementDescription row = new("row", new()
        {
            Layout = new(ElementDirection.Row, Padding: 3, Gap: 5)
        }, [Paragraph(width: ElementSize.Fixed(44)), Box("after", 12, 7)]);

        ElementFrame frame = adapter.Arrange([row], 300, 300);

        Assert.Equal(new DrawRect(0, 0, 67, 32.25f), Bounds(frame, "row"));
        Assert.Equal(new DrawRect(3, 3, 44, 26.25f), Bounds(frame, "paragraph"));
        Assert.Equal(new DrawRect(52, 3, 12, 7), Bounds(frame, "after"));
        Assert.Equal(new DrawRect(5, 5, 40, 22.25f), Text(frame).Bounds);
        Assert.Equal(TextShape.WrappedTo(40), Assert.Single(measuring.ShapedCalls).Shape);
        Assert.Empty(measuring.SingleLineCalls);
    }

    [Fact]
    public void InterleavedAdaptersAndDisposalDoNotMutateOwnedFramesOrLeakFirstPassGeometry()
    {
        Measuring firstMetrics = new() { Metrics = (_, _, shape) => Reflow(shape, 160) };
        Measuring secondMetrics = new() { Metrics = (_, _, _) => new(1, 73.5f) };
        ElementFrame first;
        ElementFrame second;
        DrawCommand[] savedCommands;
        ArrangedElement[] savedElements;
        using (var firstAdapter = new ClayLayoutAdapter(firstMetrics))
        using (var secondAdapter = new ClayLayoutAdapter(secondMetrics))
        {
            first = firstAdapter.Arrange([Paragraph(), Box("after", 12, 7)], 84, 300);
            savedCommands = first.Commands.ToArray();
            savedElements = first.Elements.ToArray();
            second = secondAdapter.Arrange([Paragraph(), Box("after", 12, 7)], 44, 300);
            ElementFrame changed = firstAdapter.Arrange([Paragraph(), Box("after", 12, 7)], 44, 300);
            Assert.Equal(new DrawRect(0, 44, 12, 7), Bounds(changed, "after"));
            Assert.Empty(secondAdapter.Arrange([], 90, 300).Elements);
            Assert.Empty(firstAdapter.Arrange([], 90, 300).Elements);
        }

        Assert.Equal(savedCommands, first.Commands.ToArray());
        Assert.Equal(savedElements, first.Elements.ToArray());
        Assert.Equal(new DrawRect(0, 0, 84, 24), Bounds(first, "paragraph"));
        Assert.Equal(new DrawRect(0, 24, 12, 7), Bounds(first, "after"));
        Assert.Equal(new DrawRect(0, 0, 44, 77.5f), Bounds(second, "paragraph"));
        Assert.Equal(new DrawRect(0, 77.5f, 12, 7), Bounds(second, "after"));
        Assert.Equal(new DrawRect(2, 2, 40, 73.5f), Text(second).Bounds);
        Assert.Equal(2, firstMetrics.ShapedCalls.Count);
        Assert.Single(secondMetrics.ShapedCalls);
    }

    [Fact]
    public void DeferredMeasurementCanArrangeAnotherAdapterWithoutCorruptingEitherContext()
    {
        Measuring innerMetrics = new() { Metrics = (_, _, _) => new(1, 17) };
        using var inner = new ClayLayoutAdapter(innerMetrics);
        List<ElementFrame> nestedFrames = [];
        Measuring outerMetrics = new()
        {
            Metrics = (_, _, shape) =>
            {
                nestedFrames.Add(inner.Arrange([Paragraph(), Box("after", 9, 6)], 64, 300));
                return Reflow(shape, 160);
            }
        };
        using var outer = new ClayLayoutAdapter(outerMetrics);

        ElementFrame frame = outer.Arrange([
            Column("parent", ElementSize.Grow, 3, 5, Paragraph(), Box("after", 12, 7))
        ], 50, 300);

        Assert.Equal(new DrawRect(3, 3, 44, 44), Bounds(frame, "paragraph"));
        Assert.Equal(new DrawRect(3, 52, 12, 7), Bounds(frame, "after"));
        ElementFrame nested = Assert.Single(nestedFrames);
        Assert.Equal(new DrawRect(0, 0, 64, 21), Bounds(nested, "paragraph"));
        Assert.Equal(new DrawRect(0, 21, 9, 6), Bounds(nested, "after"));
        Assert.Equal(TextShape.WrappedTo(40), Assert.Single(outerMetrics.ShapedCalls).Shape);
        Assert.Equal(TextShape.WrappedTo(60), Assert.Single(innerMetrics.ShapedCalls).Shape);
    }

    [Fact]
    public void DeferredMeasurementRunsOutsideNativeGateSoAnotherThreadCanCompleteNativeLayout()
    {
        Measuring measuring = new()
        {
            Metrics = (_, _, _) =>
            {
                // A same-thread callback alone would not detect holding a reentrant Monitor lock.
                Task<ElementFrame> nested = Task.Run(() =>
                {
                    using var other = new ClayLayoutAdapter(new PlainMeasuring());
                    return other.Arrange([Box("other", 12, 7)], 50, 100);
                });
                Assert.True(nested.Wait(TimeSpan.FromSeconds(10)), "Deferred measurement retained the process-global native gate.");
                Assert.Equal(new DrawRect(0, 0, 12, 7), Assert.Single(nested.Result.Elements).Bounds);
                return new(13.5f, 22.25f);
            }
        };
        using var adapter = new ClayLayoutAdapter(measuring);

        ElementFrame frame = adapter.Arrange([Paragraph()], 84, 200);

        Assert.Equal(new DrawRect(0, 0, 84, 26.25f), Assert.Single(frame.Elements).Bounds);
        Assert.Single(measuring.ShapedCalls);
    }

    [Fact]
    public void GrowParagraphsDoNotConsumeFitTextMeasurementClipBudget()
    {
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);
        ElementDescription[] roots = Enumerable.Range(0, 100).Select(index =>
            new ElementDescription($"plain{index}", new() { Text = new("x", Style, Ink) }, []))
            .Concat(Enumerable.Range(0, 101).Select(index => Paragraph($"grow{index}")))
            .ToArray();

        ElementFrame frame = adapter.Arrange(roots, 84, 10000);

        Assert.Equal(201, frame.Elements.Count);
        Assert.Equal(201, frame.Commands.Count);
        Assert.Equal(100, measuring.SingleLineCalls.Count);
        Assert.Equal(101, measuring.ShapedCalls.Count);
        Assert.All(measuring.ShapedCalls, call => Assert.Equal(TextShape.WrappedTo(80), call.Shape));
        Assert.All(frame.Elements.Skip(100), element => Assert.Equal(26.25f, element.Bounds.Height));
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
        foreach (bool growWrapped in new[] { false, true })
        {
            yield return [width, height, spacious, longLabels, growWrapped];
        }
    }

    [Theory]
    [MemberData(nameof(WrappedDemoCases))]
    public void WrappedDemoSizingVariantsFitViewportAndKeepParagraphFlowAndAddAction(
        int width, int height, bool spacious, bool longLabels, bool growWrapped)
    {
        DemoMeasuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);
        float fixedWidth = Math.Min(320, width - 2 * (spacious ? 24 : 12));
        var roots = LayoutExperiment.BuildDescription(longLabels: longLabels, spacious: spacious,
            wrappedWidth: growWrapped ? null : fixedWidth, growWrapped: growWrapped);

        ElementFrame frame = adapter.Arrange(roots, width, height);

        AssertDemoWithinViewport(frame);
        ArrangedElement paragraph = Assert.Single(frame.Elements, element => element.Id == "paragraph");
        ArrangedElement after = Assert.Single(frame.Elements, element => element.Id == "after-paragraph");
        ArrangedElement tiles = Assert.Single(frame.Elements, element => element.Id == "tiles");
        ElementText authored = Assert.IsType<ElementText>(paragraph.Options.Text);
        TextBoxCommand wrapped = Assert.Single(frame.Commands.OfType<TextBoxCommand>(), command => command.Wrap);
        float expectedWidth = growWrapped ? tiles.Bounds.Width : fixedWidth;
        float padding = paragraph.Options.Layout.Padding;
        float contentWidth = expectedWidth - 2 * padding;
        float measuredHeight = DemoMeasuring.WrappedSize(authored.Content, contentWidth).Height;
        Assert.Equal(growWrapped ? ElementSizeMode.Grow : ElementSizeMode.Fixed, paragraph.Options.Layout.Width.Mode);
        Assert.Equal(ElementSizeMode.Fit, paragraph.Options.Layout.Height.Mode);
        Assert.Equal(width - 2 * (spacious ? 24 : 12), tiles.Bounds.Width);
        Assert.Equal(tiles.Bounds.X, paragraph.Bounds.X);
        Assert.Equal(expectedWidth, paragraph.Bounds.Width);
        Assert.True(authored.Wrap);
        Assert.Contains("\n", authored.Content);
        Assert.Equal((authored.Content, authored.Style, TextShape.WrappedTo(contentWidth)), Assert.Single(measuring.ShapedCalls));
        Assert.Equal(measuredHeight + 2 * padding, paragraph.Bounds.Height);
        Assert.Equal(new TextBoxCommand(authored.Content, authored.Style,
            new(paragraph.Bounds.X + padding, paragraph.Bounds.Y + padding, contentWidth, measuredHeight), true, authored.Color), wrapped);
        Assert.Equal(paragraph.Bounds.Bottom + tiles.Options.Layout.Gap, after.Bounds.Y);
        Assert.Equal(14, after.Bounds.Height);
        Assert.False(Assert.Single(frame.Commands.OfType<TextBoxCommand>(),
            command => command.Text == after.Options.Text!.Value.Content).Wrap);
        AssertDemoAddAction(frame, longLabels);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DemoWidthAndSizingTogglesRemeasureMoveFollowingLabelAndPreserveAddAction(bool spacious)
    {
        DemoMeasuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);
        var growRoots = LayoutExperiment.BuildDescription(longLabels: true, spacious: spacious, growWrapped: true);
        ElementFrame narrow = adapter.Arrange(growRoots, 680, 420);
        DrawCommand[] savedCommands = narrow.Commands.ToArray();
        ArrangedElement[] savedElements = narrow.Elements.ToArray();
        ElementFrame wide = adapter.Arrange(growRoots, 1000, 420);
        var fixedRoots = LayoutExperiment.BuildDescription(longLabels: true, spacious: spacious, wrappedWidth: 320);
        ElementFrame fixedWide = adapter.Arrange(fixedRoots, 1000, 420);
        ElementFrame fixedNarrow = adapter.Arrange(fixedRoots, 680, 420);
        ElementFrame restored = adapter.Arrange(growRoots, 680, 420);

        Assert.Equal(320, Bounds(fixedWide, "paragraph").Width);
        Assert.Equal(Bounds(fixedWide, "paragraph"), Bounds(fixedNarrow, "paragraph"));
        Assert.Equal(Bounds(narrow, "paragraph").Height - 14, Bounds(wide, "paragraph").Height);
        Assert.Equal(Bounds(narrow, "after-paragraph").Y - 14, Bounds(wide, "after-paragraph").Y);
        Assert.True(Bounds(fixedWide, "paragraph").Height > Bounds(narrow, "paragraph").Height);
        Assert.Equal(savedCommands, narrow.Commands.ToArray());
        Assert.Equal(savedElements, narrow.Elements.ToArray());
        Assert.Equal(savedCommands, restored.Commands.ToArray());
        Assert.Equal(savedElements, restored.Elements.ToArray());
        Assert.Collection(measuring.ShapedCalls,
            call => Assert.Equal(TextShape.WrappedTo(Bounds(narrow, "paragraph").Width - 16), call.Shape),
            call => Assert.Equal(TextShape.WrappedTo(Bounds(wide, "paragraph").Width - 16), call.Shape),
            call => Assert.Equal(TextShape.WrappedTo(304), call.Shape),
            call => Assert.Equal(TextShape.WrappedTo(304), call.Shape),
            call => Assert.Equal(TextShape.WrappedTo(Bounds(restored, "paragraph").Width - 16), call.Shape));
        foreach (ElementFrame frame in new[] { narrow, wide, fixedWide, fixedNarrow, restored })
        {
            AssertDemoWithinViewport(frame);
            AssertDemoAddAction(frame, longLabels: true);
            Assert.Equal(Bounds(frame, "paragraph").Bottom + (spacious ? 16 : 8), Bounds(frame, "after-paragraph").Y);
        }
    }

    [Fact]
    public void MixedFitSingleLineFixedWrappedAndGrowWrappedReuseFullClipBudgetAcrossWidthChanges()
    {
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);
        ElementDescription[] roots = Enumerable.Range(0, 100).Select(index =>
            new ElementDescription($"plain{index}", new() { Text = new("plain", Style, Ink) }, []))
            .Concat(Enumerable.Range(0, 101).Select(index => Paragraph($"fixed{index}", "fixed", width: ElementSize.Fixed(44))))
            .Concat(Enumerable.Range(0, 101).Select(index => Paragraph($"grow{index}", "grow")))
            .ToArray();

        foreach (float width in new[] { 84, 44, 84 })
        {
            measuring.SingleLineCalls.Clear();
            measuring.ShapedCalls.Clear();
            ElementFrame frame = adapter.Arrange(roots, width, 10000);

            Assert.Equal(302, frame.Elements.Count);
            Assert.Equal(302, frame.Commands.Count);
            Assert.Equal(100, measuring.SingleLineCalls.Count);
            Assert.Equal(202, measuring.ShapedCalls.Count);
            Assert.All(measuring.ShapedCalls.Where(call => call.Content == "fixed"),
                call => Assert.Equal(TextShape.WrappedTo(40), call.Shape));
            Assert.All(measuring.ShapedCalls.Where(call => call.Content == "grow"),
                call => Assert.Equal(TextShape.WrappedTo(width - 4), call.Shape));
            Assert.Equal(101, measuring.ShapedCalls.Count(call => call.Content == "fixed"));
            Assert.Equal(101, measuring.ShapedCalls.Count(call => call.Content == "grow"));
            Assert.Equal(new DrawRect(0, 900, 44, 26.25f), Bounds(frame, "fixed0"));
            Assert.Equal(new DrawRect(0, 3551.25f, width, 26.25f), Bounds(frame, "grow0"));
            Assert.Equal(new DrawRect(0, 6176.25f, width, 26.25f), Bounds(frame, "grow100"));
        }
    }

    private static void AssertDemoWithinViewport(ElementFrame frame)
    {
        foreach (ArrangedElement element in frame.Elements)
        {
            AssertWithin(element.Bounds);
        }
        foreach (DrawCommand command in frame.Commands)
        {
            AssertWithin(command switch
            {
                RoundedRectangleCommand rectangle => rectangle.Bounds,
                RoundedBorderCommand border => border.Bounds,
                TextBoxCommand text => text.Bounds,
                _ => throw new InvalidOperationException("Unexpected demo drawing command.")
            });
        }

        void AssertWithin(DrawRect bounds)
        {
            Assert.InRange(bounds.X, 0, frame.Viewport.Width);
            Assert.InRange(bounds.Y, 0, frame.Viewport.Height);
            Assert.InRange(bounds.Width, 0, frame.Viewport.Width);
            Assert.InRange(bounds.Height, 0, frame.Viewport.Height);
            Assert.InRange(bounds.Right, 0, frame.Viewport.Right + .01f);
            Assert.InRange(bounds.Bottom, 0, frame.Viewport.Bottom + .01f);
        }
    }

    private static void AssertDemoAddAction(ElementFrame frame, bool longLabels)
    {
        ArrangedElement add = Assert.Single(frame.Elements, element => element.Id == "add");
        Assert.Equal("/n5:panel/n6:header/n3:add", add.Path);
        Assert.Equal("increment", add.Options.Interaction?.Action);
        Assert.Same(add, frame.HitTest(add.Bounds.X + add.Bounds.Width / 2, add.Bounds.Y + add.Bounds.Height / 2));
        Assert.Contains(frame.Commands.OfType<TextBoxCommand>(),
            command => command.Text == (longLabels ? "Add item" : "Add") && !command.Wrap);
    }

    private static TextSize Reflow(TextShape shape, float extent) =>
        new(shape.MaxWidth, MathF.Ceiling(extent / shape.MaxWidth) * 10);

    private static ElementDescription Paragraph(string id = "paragraph", string content = "whole paragraph",
        float padding = 2, ElementSize? width = null, ElementSize? height = null) =>
        new(id, new()
        {
            Layout = new(Padding: padding) { Width = width ?? ElementSize.Grow, Height = height ?? ElementSize.Fit },
            Text = new(content, Style, Ink, Wrap: true)
        }, []);

    private static ElementDescription Column(string id, ElementSize width, float padding, float gap,
        params ElementDescription[] children) =>
        new(id, new() { Layout = new(Padding: padding, Gap: gap) { Width = width } }, children);

    private static ElementDescription Box(string id, float width, float height) =>
        new(id, new() { Layout = new() { Width = ElementSize.Fixed(width), Height = ElementSize.Fixed(height) } }, []);

    private static DrawRect Bounds(ElementFrame frame, string id) => Assert.Single(frame.Elements, element => element.Id == id).Bounds;
    private static TextBoxCommand Text(ElementFrame frame) => Assert.IsType<TextBoxCommand>(Assert.Single(frame.Commands));

    private static void AssertRecovered(ClayLayoutAdapter adapter, Measuring measuring)
    {
        measuring.ShapedCalls.Clear();
        ElementFrame recovered = adapter.Arrange([Paragraph()], 84, 200);
        Assert.Equal(new DrawRect(0, 0, 84, 26.25f), Assert.Single(recovered.Elements).Bounds);
        Assert.Equal(new DrawRect(2, 2, 80, 22.25f), Text(recovered).Bounds);
        Assert.Equal(TextShape.WrappedTo(80), Assert.Single(measuring.ShapedCalls).Shape);
    }

    private sealed class DemoMeasuring : ITextLayoutMeasurer
    {
        public List<(string Content, TextStyle Style, TextShape Shape)> ShapedCalls { get; } = [];

        public TextSize Measure(string text, TextStyle style) => new(text.Length * 5, 14);

        public TextSize Measure(string text, TextStyle style, TextShape shape)
        {
            ShapedCalls.Add((text, style, shape));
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

    private sealed class Measuring : ITextLayoutMeasurer
    {
        public List<(string Content, TextStyle Style, TextShape Shape)> ShapedCalls { get; } = [];
        public List<(string Content, TextStyle Style)> SingleLineCalls { get; } = [];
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
