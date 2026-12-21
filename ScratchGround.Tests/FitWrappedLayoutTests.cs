using ScratchGround;

namespace ScratchGround.Tests;

// Native win-x64 integration tests; deterministic metrics test negotiation, not font line breaking.
public class FitWrappedLayoutTests
{
    private static readonly TextStyle Style = new("Test font", 16, 700);
    private static readonly DrawColor Ink = new(.2f, .4f, .8f);

    [Theory]
    [InlineData(200, 84.5f)]
    [InlineData(84.5f, 84.5f)]
    [InlineData(44.25f, 44.25f)]
    public void FitUsesNaturalWidthPlusPaddingCappedByAvailableWidth(float available, float expectedWidth)
    {
        Measuring measuring = new();
        using var adapter = new UiLayout(measuring);

        ElementFrame frame = adapter.Arrange([Paragraph()], available, 200);

        Assert.Equal(("whole paragraph", Style), Assert.Single(measuring.NaturalCalls));
        Assert.Equal(("whole paragraph", Style, TextShape.WrappedTo(expectedWidth - 4)), Assert.Single(measuring.ShapedCalls));
        Assert.Equal(new DrawRect(0, 0, expectedWidth, 26.25f), Assert.Single(frame.Elements).Bounds);
        Assert.Equal(new TextBoxCommand("whole paragraph", Style, new(2, 2, expectedWidth - 4, 22.25f), true, Ink),
            Assert.Single(frame.Commands));
        Assert.Equal(new[] { "natural:whole paragraph", "shaped:whole paragraph" }, measuring.Events);
    }

    [Theory]
    [InlineData("日本語🙂 e\u0301 العربية\nsecond\r\nthird")]
    [InlineData("  \t\n  ")]
    [InlineData("one-very-long-unbroken-string-without-word-boundaries")]
    public void BothMeasurementsReceiveOriginalWholeStringAndPaintPreservesAspects(string content)
    {
        Measuring measuring = new();
        using var adapter = new UiLayout(measuring);
        ElementDescription paragraph = Paragraph(content: content);
        paragraph = paragraph with
        {
            Options = paragraph.Options with
            {
                Background = new(Ink, 3.5f), Border = new(Ink, 1.5f, 3.5f), Interaction = new("paragraph")
            }
        };

        ElementFrame frame = adapter.Arrange([paragraph], 44.25f, 200);

        Assert.Equal((content, Style), Assert.Single(measuring.NaturalCalls));
        Assert.Equal((content, Style, TextShape.WrappedTo(40.25f)), Assert.Single(measuring.ShapedCalls));
        ArrangedElement element = Assert.Single(frame.Elements);
        Assert.Equal("/n9:paragraph", element.Path);
        Assert.Equal(paragraph.Options, element.Options);
        Assert.Equal(new DrawRect(0, 0, 44.25f, 26.25f), element.Bounds);
        Assert.Same(element, frame.HitTest(3, 3));
        Assert.Collection(frame.Commands,
            command => Assert.Equal(new RoundedRectangleCommand(element.Bounds, 3.5f, Ink), command),
            command => Assert.Equal(new TextBoxCommand(content, Style, new(2, 2, 40.25f, 22.25f), true, Ink), command),
            command => Assert.Equal(new RoundedBorderCommand(element.Bounds, 3.5f, 1.5f, Ink), command));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ViewportOrFixedColumnWidthRemeasuresHeightMovesSiblingAndPreservesSnapshots(bool fixedParent)
    {
        Measuring measuring = new()
        {
            NaturalMetrics = (_, _) => new(160, 9),
            ShapedMetrics = (_, _, shape) => new(shape.MaxWidth, MathF.Ceiling(160 / shape.MaxWidth) * 10)
        };
        ElementDescription Tree(float width) => Column("parent", fixedParent ? ElementSize.Fixed(width) : ElementSize.Grow,
            3, 5, Paragraph(), Box("after", 12, 7));
        ElementFrame wide;
        ElementFrame narrow;
        using (var adapter = new UiLayout(measuring))
        {
            wide = adapter.Arrange([Tree(90)], fixedParent ? 300 : 90, 300);
            narrow = adapter.Arrange([Tree(50)], fixedParent ? 300 : 50, 300);
            ElementFrame repeated = adapter.Arrange([Tree(90)], fixedParent ? 300 : 90, 300);
            Assert.Equal(wide.Elements.ToArray(), repeated.Elements.ToArray());
            Assert.Equal(wide.Commands.ToArray(), repeated.Commands.ToArray());
            Assert.Empty(adapter.Arrange([], 300, 300).Elements);
        }

        Assert.Equal(new DrawRect(0, 0, 90, 42), Bounds(wide, "parent"));
        Assert.Equal(new DrawRect(3, 3, 84, 24), Bounds(wide, "paragraph"));
        Assert.Equal(new DrawRect(3, 32, 12, 7), Bounds(wide, "after"));
        Assert.Equal(new DrawRect(5, 5, 80, 20), Text(wide).Bounds);
        Assert.Equal(new DrawRect(0, 0, 50, 62), Bounds(narrow, "parent"));
        Assert.Equal(new DrawRect(3, 3, 44, 44), Bounds(narrow, "paragraph"));
        Assert.Equal(new DrawRect(3, 52, 12, 7), Bounds(narrow, "after"));
        Assert.Equal(new DrawRect(5, 5, 40, 40), Text(narrow).Bounds);
        Assert.Equal(3, wide.Elements.Count);
        Assert.Equal(3, narrow.Elements.Count);
        Assert.Equal(3, measuring.NaturalCalls.Count);
        Assert.Equal(new[] { 80f, 40f, 80f }, measuring.ShapedCalls.Select(call => call.Shape.MaxWidth));
    }

    [Fact]
    public void NestedFixedAndGrowColumnsApplyPaddingGapsAndIndependentNaturalWidths()
    {
        Measuring measuring = new()
        {
            NaturalMetrics = (content, _) => new(content == "first" ? 160 : 30.25f, 9),
            ShapedMetrics = (content, _, shape) => new(shape.MaxWidth, content == "first" ? 20 : 30)
        };
        using var adapter = new UiLayout(measuring);
        ElementDescription tree = Column("outer", ElementSize.Fixed(100.5f), 3, 7,
            Column("inner", ElementSize.Grow, 4, 5,
                Paragraph("first", "first"), Paragraph("second", "second", padding: 3), Box("inner-after", 9, 6)),
            Box("outer-after", 11, 8));

        ElementFrame frame = adapter.Arrange([tree], 300, 400);

        Assert.Equal(new DrawRect(0, 0, 100.5f, 105), Bounds(frame, "outer"));
        Assert.Equal(new DrawRect(3, 3, 94.5f, 84), Bounds(frame, "inner"));
        Assert.Equal(new DrawRect(7, 7, 86.5f, 24), Bounds(frame, "first"));
        Assert.Equal(new DrawRect(7, 36, 36.25f, 36), Bounds(frame, "second"));
        Assert.Equal(new DrawRect(7, 77, 9, 6), Bounds(frame, "inner-after"));
        Assert.Equal(new DrawRect(3, 94, 11, 8), Bounds(frame, "outer-after"));
        Assert.Equal(new[] { ("first", Style), ("second", Style) }, measuring.NaturalCalls);
        Assert.Collection(measuring.ShapedCalls,
            call => Assert.Equal(("first", Style, TextShape.WrappedTo(82.5f)), call),
            call => Assert.Equal(("second", Style, TextShape.WrappedTo(30.25f)), call));
        Assert.Equal(new[] { "natural:first", "natural:second", "shaped:first", "shaped:second" }, measuring.Events);
        Assert.Equal(6, frame.Elements.Count);
        Assert.Equal(2, frame.Commands.Count);
    }

    [Theory]
    [InlineData(ElementSizeMode.Fit, 26.25f)]
    [InlineData(ElementSizeMode.Fixed, 30)]
    [InlineData(ElementSizeMode.Grow, 98)]
    public void OnlyFitHeightUsesShapedHeightRatherThanNaturalMeasurementHeight(ElementSizeMode mode, float expectedHeight)
    {
        Measuring measuring = new() { NaturalMetrics = (_, _) => new(80.5f, 73) };
        using var adapter = new UiLayout(measuring);
        ElementDescription parent = Column("parent", ElementSize.Fixed(200), 5, 5,
            Paragraph(height: new(mode, 30)), Box("after", 12, 7));
        parent = parent with { Options = parent.Options with { Layout = parent.Options.Layout with { Height = ElementSize.Fixed(120) } } };

        ElementFrame frame = adapter.Arrange([parent], 300, 300);

        Assert.Equal(new DrawRect(5, 5, 84.5f, expectedHeight), Bounds(frame, "paragraph"));
        Assert.Equal(new DrawRect(7, 7, 80.5f, expectedHeight - 4), Text(frame).Bounds);
        Assert.Equal(new DrawRect(5, 10 + expectedHeight, 12, 7), Bounds(frame, "after"));
        Assert.Single(measuring.NaturalCalls);
        // Only a Fit height needs the wrapped text measured.
        if (mode == ElementSizeMode.Fit)
        {
            Assert.Equal(TextShape.WrappedTo(Text(frame).Bounds.Width), Assert.Single(measuring.ShapedCalls).Shape);
        }
        else
        {
            Assert.Empty(measuring.ShapedCalls);
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 12.5f)]
    [InlineData(200, 0)]
    public void ShapedMetricsDoNotReplaceResolvedFitWidth(float width, float height)
    {
        Measuring measuring = new() { ShapedMetrics = (_, _, _) => new(width, height) };
        using var adapter = new UiLayout(measuring);

        ElementFrame frame = adapter.Arrange([Paragraph()], 44.25f, 300);

        Assert.Equal(new DrawRect(0, 0, 44.25f, height + 4), Assert.Single(frame.Elements).Bounds);
        Assert.Equal(new DrawRect(2, 2, 40.25f, height), Text(frame).Bounds);
        Assert.Equal(TextShape.WrappedTo(Text(frame).Bounds.Width), Assert.Single(measuring.ShapedCalls).Shape);
    }

    [Fact]
    public void SameIdentityRemeasuresChangedContentStyleAndNaturalMetrics()
    {
        Measuring measuring = new();
        using var adapter = new UiLayout(measuring);
        ElementDescription original = Paragraph();
        ElementFrame first = adapter.Arrange([original], 200, 300);
        TextStyle changedStyle = new("Other font", 18, 400);
        ElementDescription changed = original with { Options = original.Options with { Text = new("changed\n🙂", changedStyle, Ink, Wrap: true) } };
        measuring.NaturalMetrics = (_, _) => new(30.25f, 0);
        measuring.ShapedMetrics = (_, _, _) => new(1, 40.5f);

        ElementFrame second = adapter.Arrange([changed], 200, 300);

        Assert.Equal(new DrawRect(0, 0, 84.5f, 26.25f), Assert.Single(first.Elements).Bounds);
        Assert.Equal(new DrawRect(0, 0, 34.25f, 44.5f), Assert.Single(second.Elements).Bounds);
        Assert.Equal(first.Elements[0].Path, second.Elements[0].Path);
        Assert.Equal(("changed\n🙂", changedStyle), measuring.NaturalCalls[1]);
        Assert.Equal(("changed\n🙂", changedStyle, TextShape.WrappedTo(30.25f)), measuring.ShapedCalls[1]);
        Assert.Equal(new TextBoxCommand("changed\n🙂", changedStyle, new(2, 2, 30.25f, 40.5f), true, Ink), Text(second));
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
    public void WrappedTextLaysOutUnderRowsAndFitWidthAncestors(
        ElementDirection direction, ElementSizeMode widthMode, bool nested)
    {
        // Since 0.3.0 the pass measures wrapped text once its width is settled, so any ancestor works (SGUI001 retired).
        Measuring measuring = new();
        using var adapter = new UiLayout(measuring);
        ElementDescription child = nested ? Column("intervening", ElementSize.Fixed(80), 0, 0, Paragraph()) : Paragraph();
        ElementDescription parent = new("parent", new() { Layout = new(direction) { Width = new(widthMode, 100) } }, [child]);

        ElementFrame frame = adapter.Arrange([Paragraph("earlier"), parent], 300, 300);

        Assert.Equal(2, measuring.ShapedCalls.Count);
        Assert.All(frame.Commands.OfType<TextBoxCommand>(), text => Assert.True(text.Wrap && text.Bounds.Height > 0));
        AssertRecovered(adapter, measuring);
    }

    [Fact]
    public void LeafAndUnrelatedSiblingMayBeRowsWithFitWidth()
    {
        Measuring measuring = new();
        using var adapter = new UiLayout(measuring);
        ElementDescription leaf = Paragraph();
        leaf = leaf with { Options = leaf.Options with { Layout = leaf.Options.Layout with { Direction = ElementDirection.Row } } };
        ElementDescription row = new("row", new() { Layout = new(ElementDirection.Row, Gap: 3) },
            [Box("left", 10, 7), Box("right", 12, 8)]);

        ElementFrame frame = adapter.Arrange([leaf, row], 200, 300);

        Assert.Equal(new DrawRect(0, 0, 84.5f, 26.25f), Bounds(frame, "paragraph"));
        Assert.Equal(new DrawRect(0, 26.25f, 25, 8), Bounds(frame, "row"));
        Assert.Equal(TextShape.WrappedTo(80.5f), Assert.Single(measuring.ShapedCalls).Shape);
        Assert.Single(measuring.NaturalCalls);
    }

    [Fact]
    public void PlainMeasurerRejectsWrappedFitBeforeMeasurementButStillSupportsSingleLineFit()
    {
        PlainMeasuring measuring = new();
        using var adapter = new UiLayout(measuring);

        Assert.Throws<NotSupportedException>(() => adapter.Arrange([Paragraph()], 200, 200));
        Assert.Equal(0, measuring.Calls);
        ElementFrame recovered = adapter.Arrange([SingleLine("plain", "plain")], 200, 200);
        Assert.Equal(1, measuring.Calls);
        Assert.Equal(new TextBoxCommand("plain", Style, new(2, 2, 13, 9), false, Ink), Text(recovered));
    }

    [Theory]
    [InlineData(3.5f)]
    [InlineData(4)]
    public void NoContentWidthLeftGivesTheTextNoLinesWithoutShaping(float available)
    {
        // A narrow window is not a mistake in the description, so it lays out instead of throwing.
        Measuring measuring = new();
        using var adapter = new UiLayout(measuring);

        ElementFrame frame = adapter.Arrange([Paragraph()], available, 200);

        Assert.Single(measuring.NaturalCalls);
        Assert.Empty(measuring.ShapedCalls);
        Assert.Equal(0, Text(frame).Bounds.Height);
        AssertRecovered(adapter, measuring);
    }

    public static TheoryData<float, float> InvalidMetrics => new()
    {
        { -1, 20 }, { 20, -1 }, { float.NaN, 20 }, { 20, float.NaN },
        { float.PositiveInfinity, 20 }, { 20, float.PositiveInfinity },
        { float.NegativeInfinity, 20 }, { 20, float.NegativeInfinity }
    };

    [Theory]
    [MemberData(nameof(InvalidMetrics))]
    public void InvalidNaturalWidthOrHeightRejectsBeforeShapingAndAllowsRecovery(float width, float height)
    {
        Measuring measuring = new() { NaturalMetrics = (_, _) => new(width, height) };
        using var adapter = new UiLayout(measuring);

        Assert.Throws<ArgumentOutOfRangeException>(() => adapter.Arrange([Paragraph()], 200, 200));
        Assert.Single(measuring.NaturalCalls);
        Assert.Empty(measuring.ShapedCalls);
        AssertRecovered(adapter, measuring);
    }

    [Theory]
    [InlineData("whole paragraph")]
    [InlineData("")]
    public void ZeroNaturalWidthLaysOutWithoutShaping(string content)
    {
        Measuring measuring = new() { NaturalMetrics = (_, _) => new(0, 9) };
        using var adapter = new UiLayout(measuring);

        adapter.Arrange([Paragraph(content: content)], 200, 200);
        Assert.Equal((content, Style), Assert.Single(measuring.NaturalCalls));
        Assert.Empty(measuring.ShapedCalls);
        AssertRecovered(adapter, measuring);
    }

    [Theory]
    [MemberData(nameof(InvalidMetrics))]
    public void InvalidShapedWidthOrHeightRejectsAndAllowsRecovery(float width, float height)
    {
        Measuring measuring = new() { ShapedMetrics = (_, _, _) => new(width, height) };
        using var adapter = new UiLayout(measuring);

        Assert.Throws<ArgumentOutOfRangeException>(() => adapter.Arrange([Paragraph()], 44.25f, 200));
        Assert.Single(measuring.NaturalCalls);
        Assert.Equal(TextShape.WrappedTo(40.25f), Assert.Single(measuring.ShapedCalls).Shape);
        AssertRecovered(adapter, measuring);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LaterParagraphMeasurementExceptionPropagatesUnchangedAndAllowsRecovery(bool shapedFailure)
    {
        var failure = new InvalidOperationException("fake paragraph measurement failed");
        Measuring measuring = new()
        {
            NaturalMetrics = (content, _) => !shapedFailure && content == "bad" ? throw failure : new(80.5f, 9),
            ShapedMetrics = (content, _, _) => shapedFailure && content == "bad" ? throw failure : new(13.5f, 22.25f)
        };
        using var adapter = new UiLayout(measuring);

        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => adapter.Arrange(
            [Column("parent", ElementSize.Grow, 3, 5, Paragraph("good", "good"), Paragraph("bad", "bad"))], 90, 300)));
        Assert.Equal(new[] { "good", "bad" }, measuring.NaturalCalls.Select(call => call.Content));
        if (shapedFailure)
            Assert.Equal(new[] { "good", "bad" }, measuring.ShapedCalls.Select(call => call.Content));
        else
            Assert.Empty(measuring.ShapedCalls);
        Assert.Empty(adapter.Arrange([], 50, 200).Elements);
        AssertRecovered(adapter, measuring);
    }

    [Fact]
    public void MixedSingleLineFitAndFixedGrowFitWrappedKeepTheirMeasurementPathsAndFlow()
    {
        Measuring measuring = new() { NaturalMetrics = (content, _) => new(content == "plain" ? 13 : 80.5f, 9) };
        using var adapter = new UiLayout(measuring);
        ElementDescription tree = Column("parent", ElementSize.Fixed(100), 3, 5,
            SingleLine("single", "plain"), Paragraph("fit", "fit"),
            Paragraph("grow", "grow", width: ElementSize.Grow), Paragraph("fixed", "fixed", width: ElementSize.Fixed(44)));

        ElementFrame frame = adapter.Arrange([tree], 300, 300);

        Assert.Equal(new[] { ("plain", Style), ("fit", Style) }, measuring.NaturalCalls);
        Assert.Equal(3, measuring.ShapedCalls.Count);
        Assert.Contains(("fit", Style, TextShape.WrappedTo(80.5f)), measuring.ShapedCalls);
        Assert.Contains(("grow", Style, TextShape.WrappedTo(90)), measuring.ShapedCalls);
        Assert.Contains(("fixed", Style, TextShape.WrappedTo(40)), measuring.ShapedCalls);
        Assert.Equal(new DrawRect(3, 3, 17, 13), Bounds(frame, "single"));
        Assert.Equal(new DrawRect(3, 21, 84.5f, 26.25f), Bounds(frame, "fit"));
        Assert.Equal(new DrawRect(3, 52.25f, 94, 26.25f), Bounds(frame, "grow"));
        Assert.Equal(new DrawRect(3, 83.5f, 44, 26.25f), Bounds(frame, "fixed"));
        Assert.Equal(new DrawRect(0, 0, 100, 112.75f), Bounds(frame, "parent"));
        Assert.Equal(5, frame.Elements.Count);
        Assert.Equal(new[] { false, true, true, true }, frame.Commands.OfType<TextBoxCommand>().Select(command => command.Wrap));
    }

    [Theory]
    [InlineData(100)]
    [InlineData(50)]
    [InlineData(0)]
    public void WrappedFitSingleLineGrowAndFixedLabelsNeedNoClipBudget(int wrappedCount)
    {
        Measuring measuring = new();
        using var adapter = new UiLayout(measuring);
        foreach (var pass in new[] { (Prefix: "wide", Width: 200f), (Prefix: "narrow", Width: 44.25f), (Prefix: "again", Width: 200f) })
        {
            ElementDescription[] roots = Enumerable.Range(0, wrappedCount)
                .Select(index => Paragraph($"{pass.Prefix}-fit{index}", "fit"))
                .Concat(Enumerable.Range(0, 100 - wrappedCount).Select(index => SingleLine($"{pass.Prefix}-plain{index}", "plain")))
                .Concat(Enumerable.Range(0, 101).Select(index => Paragraph($"{pass.Prefix}-grow{index}", "grow", width: ElementSize.Grow)))
                .Concat(Enumerable.Range(0, 101).Select(index => Paragraph($"{pass.Prefix}-fixed{index}", "fixed", width: ElementSize.Fixed(44))))
                .ToArray();
            measuring.ClearCalls();

            ElementFrame frame = adapter.Arrange(roots, pass.Width, 20000);

            Assert.Equal(302, frame.Elements.Count);
            Assert.Equal(302, frame.Commands.Count);
            Assert.Equal(100, measuring.NaturalCalls.Count);
            Assert.Equal(202 + wrappedCount, measuring.ShapedCalls.Count);
            Assert.Equal(wrappedCount, measuring.ShapedCalls.Count(call => call.Content == "fit"));
            Assert.Equal(101, measuring.ShapedCalls.Count(call => call.Content == "grow"));
            Assert.Equal(101, measuring.ShapedCalls.Count(call => call.Content == "fixed"));
            Assert.All(measuring.ShapedCalls.Where(call => call.Content == "fit"),
                call => Assert.Equal(TextShape.WrappedTo(Math.Min(84.5f, pass.Width) - 4), call.Shape));
            Assert.All(measuring.ShapedCalls.Where(call => call.Content == "grow"),
                call => Assert.Equal(TextShape.WrappedTo(pass.Width - 4), call.Shape));
            Assert.All(measuring.ShapedCalls.Where(call => call.Content == "fixed"),
                call => Assert.Equal(TextShape.WrappedTo(40), call.Shape));
            // Once over native Clay's 100-entry clip table; Fit text no longer takes a clip.
            Assert.Equal(303, adapter.Arrange([.. roots, Paragraph($"{pass.Prefix}-extra")], pass.Width, 20000).Elements.Count);
            measuring.ClearCalls();
            ElementFrame recovered = adapter.Arrange(roots, pass.Width, 20000);
            Assert.Equal(frame.Elements.ToArray(), recovered.Elements.ToArray());
            Assert.Equal(frame.Commands.ToArray(), recovered.Commands.ToArray());
            Assert.Equal(100, measuring.NaturalCalls.Count);
            Assert.Equal(202 + wrappedCount, measuring.ShapedCalls.Count);
            Assert.Empty(adapter.Arrange([], pass.Width, 20000).Elements);
        }
    }

    public static IEnumerable<object[]> FitWrappedDemoCases()
    {
        foreach (var (width, height, spacious) in new[]
        {
            (240, 300, false),
            (680, 420, false), (680, 420, true),
            (1000, 420, false), (1000, 420, true)
        })
        foreach (bool longLabels in new[] { false, true })
        {
            yield return [width, height, spacious, longLabels];
        }
    }

    [Theory]
    [MemberData(nameof(FitWrappedDemoCases))]
    public void FitWrappedDemoUsesCappedNaturalWidthAndKeepsParagraphFlowContainmentAndAddAction(
        int width, int height, bool spacious, bool longLabels)
    {
        DemoMeasuring measuring = new();
        using var adapter = new UiLayout(measuring);
        var roots = LayoutExperiment.BuildDescription(longLabels: longLabels, spacious: spacious, fitWrapped: true);

        ElementFrame frame = adapter.Arrange(roots, width, height);

        AssertDemoLayout(frame, measuring, ElementSizeMode.Fit, spacious, longLabels);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void DemoGrowFitFixedCyclesAcrossWidthsPreserveSnapshotsAndIsolateNativeContexts(bool spacious, bool longLabels)
    {
        DemoMeasuring measuring = new();
        List<(ElementFrame Frame, DrawCommand[] Commands, ArrangedElement[] Elements)> snapshots = [];
        using (var adapter = new UiLayout(measuring))
        {
            DemoMeasuring otherMeasuring = new();
            using (var other = new UiLayout(otherMeasuring))
            {
                foreach (var pass in new[]
                {
                    (Mode: ElementSizeMode.Grow, Width: 680),
                    (Mode: ElementSizeMode.Fit, Width: 1000),
                    (Mode: ElementSizeMode.Fixed, Width: 680),
                    (Mode: ElementSizeMode.Grow, Width: 1000),
                    (Mode: ElementSizeMode.Fit, Width: 680),
                    (Mode: ElementSizeMode.Fixed, Width: 1000),
                    (Mode: ElementSizeMode.Grow, Width: 680),
                    (Mode: ElementSizeMode.Fit, Width: 1000)
                })
                {
                    measuring.ClearCalls();
                    var roots = LayoutExperiment.BuildDescription(longLabels: longLabels, spacious: spacious,
                        wrappedWidth: pass.Mode == ElementSizeMode.Fixed ? 320 : null,
                        growWrapped: pass.Mode == ElementSizeMode.Grow, fitWrapped: pass.Mode == ElementSizeMode.Fit);
                    ElementFrame frame = adapter.Arrange(roots, pass.Width, 420);
                    AssertDemoLayout(frame, measuring, pass.Mode, spacious, longLabels);
                    snapshots.Add((frame, frame.Commands.ToArray(), frame.Elements.ToArray()));

                    otherMeasuring.ClearCalls();
                    ElementFrame interleaved = other.Arrange(LayoutExperiment.BuildDescription(
                        longLabels: !longLabels, spacious: !spacious, fitWrapped: true), 680, 420);
                    AssertDemoLayout(interleaved, otherMeasuring, ElementSizeMode.Fit, !spacious, !longLabels);
                    Assert.Single(measuring.ShapedCalls);
                    AssertSnapshotsUnchanged();
                }
            }

            // Disposing the interleaved context must not invalidate this adapter's next pass.
            measuring.ClearCalls();
            ElementFrame restored = adapter.Arrange(LayoutExperiment.BuildDescription(
                longLabels: longLabels, spacious: spacious, fitWrapped: true), 1000, 420);
            AssertDemoLayout(restored, measuring, ElementSizeMode.Fit, spacious, longLabels);
            Assert.Equal(snapshots[1].Commands, restored.Commands.ToArray());
            Assert.Equal(snapshots[1].Elements, restored.Elements.ToArray());
        }

        Assert.Equal(snapshots[0].Commands, snapshots[6].Commands);
        Assert.Equal(snapshots[0].Elements, snapshots[6].Elements);
        Assert.Equal(snapshots[1].Commands, snapshots[7].Commands);
        Assert.Equal(snapshots[1].Elements, snapshots[7].Elements);
        Assert.Equal(Bounds(snapshots[2].Frame, "paragraph"), Bounds(snapshots[5].Frame, "paragraph"));
        Assert.True(Bounds(snapshots[4].Frame, "paragraph").Width <= Bounds(snapshots[1].Frame, "paragraph").Width);
        if (!longLabels)
            Assert.True(Bounds(snapshots[1].Frame, "paragraph").Width < Bounds(snapshots[3].Frame, "paragraph").Width);
        AssertSnapshotsUnchanged();

        void AssertSnapshotsUnchanged()
        {
            foreach (var snapshot in snapshots)
            {
                Assert.Equal(snapshot.Commands, snapshot.Frame.Commands.ToArray());
                Assert.Equal(snapshot.Elements, snapshot.Frame.Elements.ToArray());
            }
        }
    }

    private static void AssertDemoLayout(ElementFrame frame, DemoMeasuring measuring,
        ElementSizeMode mode, bool spacious, bool longLabels)
    {
        ArrangedElement paragraph = Assert.Single(frame.Elements, element => element.Id == "paragraph");
        ArrangedElement after = Assert.Single(frame.Elements, element => element.Id == "after-paragraph");
        ArrangedElement tiles = Assert.Single(frame.Elements, element => element.Id == "tiles");
        ElementText authored = Assert.IsType<ElementText>(paragraph.Options.Text);
        TextBoxCommand wrapped = Assert.Single(frame.Commands.OfType<TextBoxCommand>(), command => command.Wrap);
        float naturalWidth = DemoMeasuring.NaturalSize(authored.Content).Width;
        float expectedWidth = mode switch
        {
            ElementSizeMode.Fit => Math.Min(naturalWidth + 16, tiles.Bounds.Width),
            ElementSizeMode.Grow => tiles.Bounds.Width,
            ElementSizeMode.Fixed => 320,
            _ => throw new InvalidOperationException("Unexpected demo sizing mode.")
        };
        float contentWidth = expectedWidth - 16;
        float measuredHeight = DemoMeasuring.WrappedSize(authored.Content, contentWidth).Height;

        Assert.Equal(mode, paragraph.Options.Layout.Width.Mode);
        Assert.Equal(ElementSizeMode.Fit, paragraph.Options.Layout.Height.Mode);
        Assert.Equal(8, paragraph.Options.Layout.Padding);
        Assert.Equal(frame.Viewport.Width - 2 * (spacious ? 24 : 12), tiles.Bounds.Width);
        Assert.Equal(tiles.Bounds.X, paragraph.Bounds.X);
        Assert.Equal(tiles.Bounds.Y, paragraph.Bounds.Y);
        Assert.Equal(expectedWidth, paragraph.Bounds.Width);
        Assert.Equal(measuredHeight + 16, paragraph.Bounds.Height);
        Assert.True(authored.Wrap);
        Assert.Contains("\n", authored.Content);
        Assert.Equal((authored.Content, authored.Style, TextShape.WrappedTo(contentWidth)), Assert.Single(measuring.ShapedCalls));
        var naturalCalls = measuring.NaturalCalls.Where(call => call.Content == authored.Content).ToArray();
        if (mode == ElementSizeMode.Fit)
            Assert.Equal((authored.Content, authored.Style), Assert.Single(naturalCalls));
        else
            Assert.Empty(naturalCalls);
        Assert.Equal(new TextBoxCommand(authored.Content, authored.Style,
            new(paragraph.Bounds.X + 8, paragraph.Bounds.Y + 8, contentWidth, measuredHeight), true, authored.Color), wrapped);
        Assert.Equal(spacious ? 16 : 8, tiles.Options.Layout.Gap);
        Assert.Equal(paragraph.Bounds.Bottom + tiles.Options.Layout.Gap, after.Bounds.Y);
        Assert.Equal(14, after.Bounds.Height);
        Assert.False(Assert.Single(frame.Commands.OfType<TextBoxCommand>(), command => command.Text == after.Options.Text!.Value.Content).Wrap);
        Assert.InRange(paragraph.Bounds.Right, tiles.Bounds.X, tiles.Bounds.Right);
        Assert.InRange(after.Bounds.Bottom, tiles.Bounds.Y, tiles.Bounds.Bottom);

        ArrangedElement add = Assert.Single(frame.Elements, element => element.Id == "add");
        Assert.Equal("/n5:panel/n6:header/n3:add", add.Path);
        Assert.Equal("increment", add.Options.Interaction?.Action);
        Assert.Same(add, frame.HitTest(add.Bounds.X + add.Bounds.Width / 2, add.Bounds.Y + add.Bounds.Height / 2));
        Assert.Contains(frame.Commands.OfType<TextBoxCommand>(),
            command => command.Text == (longLabels ? "Add item" : "Add") && !command.Wrap);

        foreach (ArrangedElement element in frame.Elements)
            AssertWithinViewport(element.Bounds);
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

        void AssertWithinViewport(DrawRect bounds)
        {
            Assert.InRange(bounds.X, 0, frame.Viewport.Width);
            Assert.InRange(bounds.Y, 0, frame.Viewport.Height);
            Assert.InRange(bounds.Width, 0, frame.Viewport.Width);
            Assert.InRange(bounds.Height, 0, frame.Viewport.Height);
            Assert.InRange(bounds.Right, 0, frame.Viewport.Right + .01f);
            Assert.InRange(bounds.Bottom, 0, frame.Viewport.Bottom + .01f);
        }
    }

    private static ElementDescription Paragraph(string id = "paragraph", string content = "whole paragraph",
        float padding = 2, ElementSize? width = null, ElementSize? height = null) =>
        new(id, new()
        {
            Layout = new(Padding: padding) { Width = width ?? ElementSize.Fit, Height = height ?? ElementSize.Fit },
            Text = new(content, Style, Ink, Wrap: true)
        }, []);

    private static ElementDescription SingleLine(string id, string content)
    {
        ElementDescription paragraph = Paragraph(id, content);
        return paragraph with { Options = paragraph.Options with { Text = new(content, Style, Ink) } };
    }

    private static ElementDescription Column(string id, ElementSize width, float padding, float gap,
        params ElementDescription[] children) =>
        new(id, new() { Layout = new(Padding: padding, Gap: gap) { Width = width } }, children);

    private static ElementDescription Box(string id, float width, float height) =>
        new(id, new() { Layout = new() { Width = ElementSize.Fixed(width), Height = ElementSize.Fixed(height) } }, []);

    private static DrawRect Bounds(ElementFrame frame, string id) => Assert.Single(frame.Elements, element => element.Id == id).Bounds;
    private static TextBoxCommand Text(ElementFrame frame) => Assert.IsType<TextBoxCommand>(Assert.Single(frame.Commands));

    private static void AssertRecovered(UiLayout adapter, Measuring measuring)
    {
        measuring.NaturalMetrics = (_, _) => new(80.5f, 9);
        measuring.ShapedMetrics = (_, _, _) => new(13.5f, 22.25f);
        measuring.ClearCalls();
        ElementFrame recovered = adapter.Arrange([Paragraph()], 200, 200);
        Assert.Equal(new DrawRect(0, 0, 84.5f, 26.25f), Assert.Single(recovered.Elements).Bounds);
        Assert.Equal(new DrawRect(2, 2, 80.5f, 22.25f), Text(recovered).Bounds);
        Assert.Equal(("whole paragraph", Style), Assert.Single(measuring.NaturalCalls));
        Assert.Equal(TextShape.WrappedTo(80.5f), Assert.Single(measuring.ShapedCalls).Shape);
    }

    private sealed class DemoMeasuring : ITextLayoutMeasurer
    {
        public List<(string Content, TextStyle Style)> NaturalCalls { get; } = [];
        public List<(string Content, TextStyle Style, TextShape Shape)> ShapedCalls { get; } = [];

        public TextSize Measure(string text, TextStyle style)
        {
            NaturalCalls.Add((text, style));
            return NaturalSize(text);
        }

        public TextSize Measure(string text, TextStyle style, TextShape shape)
        {
            ShapedCalls.Add((text, style, shape));
            return WrappedSize(text, shape.MaxWidth);
        }

        public static TextSize NaturalSize(string text) => new(Lines(text).Max(line => line.Length) * 5, 14);

        public static TextSize WrappedSize(string text, float width)
        {
            string[] lines = Lines(text);
            float lineCount = lines.Sum(line => Math.Max(1, MathF.Ceiling(line.Length * 5 / width)));
            return new(Math.Min(width, lines.Max(line => line.Length) * 5), lineCount * 14);
        }

        private static string[] Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        public void ClearCalls()
        {
            NaturalCalls.Clear();
            ShapedCalls.Clear();
        }
    }

    private sealed class Measuring : ITextLayoutMeasurer
    {
        public List<(string Content, TextStyle Style)> NaturalCalls { get; } = [];
        public List<(string Content, TextStyle Style, TextShape Shape)> ShapedCalls { get; } = [];
        public List<string> Events { get; } = [];
        public Func<string, TextStyle, TextSize> NaturalMetrics { get; set; } = (_, _) => new(80.5f, 9);
        public Func<string, TextStyle, TextShape, TextSize> ShapedMetrics { get; set; } = (_, _, _) => new(13.5f, 22.25f);

        public TextSize Measure(string text, TextStyle style)
        {
            NaturalCalls.Add((text, style));
            Events.Add("natural:" + text);
            return NaturalMetrics(text, style);
        }

        public TextSize Measure(string text, TextStyle style, TextShape shape)
        {
            ShapedCalls.Add((text, style, shape));
            Events.Add("shaped:" + text);
            return ShapedMetrics(text, style, shape);
        }

        public void ClearCalls()
        {
            NaturalCalls.Clear();
            ShapedCalls.Clear();
            Events.Clear();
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
