using ScratchGround;

namespace ScratchGround.Tests;

// Native win-x64 integration: create, arrange, and dispose each adapter synchronously.
public class FitSizingEdgeTests
{
    private static readonly TextStyle Style = new("Test font", 16);
    private static readonly DrawColor Ink = new(.2f, .4f, .8f);

    [Fact]
    public void FitRowAddsBothTextWidthsLeafPaddingGapAndParentPadding()
    {
        var measuring = new Measuring((text, _) => new(text == "first" ? 30 : 50, 20));
        using var adapter = new ClayLayoutAdapter(measuring);
        var frame = adapter.Arrange([Box("row", new(ElementDirection.Row, Padding: 4, Gap: 7),
            Label("first", "first", padding: 2), Label("second", "second", padding: 3))], 300, 100);

        Assert.Equal(new DrawRect(0, 0, 105, 34), frame.Elements[0].Bounds);
        Assert.Equal(new DrawRect(4, 4, 34, 24), frame.Elements[1].Bounds);
        Assert.Equal(new DrawRect(45, 4, 56, 26), frame.Elements[2].Bounds);
        Assert.Equal(new DrawRect(6, 6, 30, 20), Text(frame, 0).Bounds);
        Assert.Equal(new DrawRect(48, 7, 50, 20), Text(frame, 1).Bounds);
        Assert.Equal(2, measuring.Calls.Count);
    }

    [Fact]
    public void NestedFitColumnsUseMaximumChildWidthRatherThanSum()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring((text, _) => new(text.Length * 10, 10)));
        var frame = adapter.Arrange([Box("outer", new(Padding: 3, Gap: 4),
            Box("inner", new(Padding: 2, Gap: 5), Label("wide", "123456"), Label("short", "12")),
            Label("sibling", "1234"))], 300, 200);

        Assert.Equal(new DrawRect(0, 0, 70, 49), frame.Elements[0].Bounds);
        Assert.Equal(new DrawRect(3, 3, 64, 29), frame.Elements[1].Bounds);
        Assert.Equal(new DrawRect(5, 5, 60, 10), frame.Elements[2].Bounds);
        Assert.Equal(new DrawRect(5, 20, 20, 10), frame.Elements[3].Bounds);
        Assert.Equal(new DrawRect(3, 36, 40, 10), frame.Elements[4].Bounds);
    }

    [Theory]
    [InlineData(120)]
    [InlineData(60)]
    [InlineData(24)] // Still enough room for all padding and the gap.
    public void ConstrainedRowShrinksBothLabelsWithoutChangingMeasuredHeights(float width)
    {
        using var adapter = new ClayLayoutAdapter(new Measuring((text, _) => new(80, text == "a" ? 12.5f : 21.25f)));
        var frame = adapter.Arrange([Box("row", new(ElementDirection.Row, Padding: 4, Gap: 6),
            Label("a", "a", padding: 2), Label("b", "b", padding: 2))], width, 100);
        var row = frame.Elements[0].Bounds;
        var first = frame.Elements[1].Bounds;
        var second = frame.Elements[2].Bounds;

        Assert.Equal(new DrawRect(0, 0, width, 33.25f), row);
        Assert.Equal(16.5f, first.Height);
        Assert.Equal(25.25f, second.Height);
        Assert.Equal(4, first.X);
        Assert.Equal(first.Right + 6, second.X);
        Assert.Equal(width - 4, second.Right);
        Assert.All(frame.Elements.Skip(1), element =>
        {
            Assert.InRange(element.Bounds.Width, 4, 84);
            Assert.InRange(element.Bounds.Right, 4, row.Right - 4);
            Assert.InRange(element.Bounds.Bottom, 4, row.Bottom - 4);
        });
        Assert.Equal(12.5f, Text(frame, 0).Bounds.Height);
        Assert.Equal(21.25f, Text(frame, 1).Bounds.Height);
        Assert.All(frame.Commands, command => Assert.InRange(Assert.IsType<TextBoxCommand>(command).Bounds.Width, 0, 80));
    }

    [Fact]
    public void FractionalMetricsSurviveNestedRowAndColumnWithoutRounding()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring((text, _) =>
            text == "a" ? new(10.25f, 7.5f) : new(20.5f, 11.25f)));
        var frame = adapter.Arrange([Box("outer", new(Padding: 3),
            Box("row", new(ElementDirection.Row, Padding: 2, Gap: 5),
                Label("a", "a", padding: 1), Label("b", "b", padding: 1)))], 200, 100);

        Assert.Equal(new DrawRect(0, 0, 49.75f, 23.25f), frame.Elements[0].Bounds);
        Assert.Equal(new DrawRect(3, 3, 43.75f, 17.25f), frame.Elements[1].Bounds);
        Assert.Equal(new DrawRect(5, 5, 12.25f, 9.5f), frame.Elements[2].Bounds);
        Assert.Equal(new DrawRect(22.25f, 5, 22.5f, 13.25f), frame.Elements[3].Bounds);
        Assert.Equal(new DrawRect(6, 6, 10.25f, 7.5f), Text(frame, 0).Bounds);
        Assert.Equal(new DrawRect(23.25f, 6, 20.5f, 11.25f), Text(frame, 1).Bounds);
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("", 12.5f)]
    [InlineData("zero-width glyph", 9.25f)]
    public void EmptyAndZeroWidthTextKeepMeasuredHeightAndPadding(string content, float height)
    {
        var measuring = new Measuring((_, _) => new(0, height));
        using var adapter = new ClayLayoutAdapter(measuring);
        var frame = adapter.Arrange([Box("parent", new(Padding: 3), Label("label", content, padding: 2))], 100, 100);

        Assert.Equal(new DrawRect(0, 0, 10, height + 10), frame.Elements[0].Bounds);
        Assert.Equal(new DrawRect(3, 3, 4, height + 4), frame.Elements[1].Bounds);
        Assert.Equal(new DrawRect(5, 5, 0, height), Text(frame, 0).Bounds);
        Assert.Equal(content, Text(frame, 0).Text);
        Assert.Equal((content, Style), Assert.Single(measuring.Calls));
    }

    [Fact]
    public void SameIdentityRemeasuresChangedLabelsStylesAndMutableFontMetricsEveryPass()
    {
        float scale = 1;
        var measuring = new Measuring((text, style) => new(text.Length * style.Size * scale, style.Size * scale));
        using var adapter = new ClayLayoutAdapter(measuring);
        var first = adapter.Arrange([Label("label", "ab")], 500, 200);
        var changedStyle = new TextStyle("Other font", 12.5f, 700);
        var second = adapter.Arrange([Label("label", "longer", style: changedStyle)], 500, 200);
        scale = 2;
        var third = adapter.Arrange([Label("label", "longer", style: changedStyle)], 500, 200);

        Assert.Equal(new DrawRect(0, 0, 32, 16), first.Elements[0].Bounds);
        Assert.Equal(new DrawRect(0, 0, 75, 12.5f), second.Elements[0].Bounds);
        Assert.Equal(new DrawRect(0, 0, 150, 25), third.Elements[0].Bounds);
        Assert.Equal("ab", Text(first, 0).Text);
        Assert.Equal(changedStyle, Text(third, 0).Style);
        Assert.Equal(new[] { ("ab", Style), ("longer", changedStyle), ("longer", changedStyle) }, measuring.Calls);
    }

    [Fact]
    public void InterleavedContextsKeepIndependentMetricsAndOwnedSnapshotsAfterDisposal()
    {
        ElementFrame firstFrame;
        ElementFrame secondFrame;
        using (var first = new ClayLayoutAdapter(new Measuring((_, _) => new(40.25f, 10.5f))))
        {
            using (var second = new ClayLayoutAdapter(new Measuring((_, _) => new(80.5f, 21.25f))))
            {
                firstFrame = first.Arrange([Label("same", "first", interactive: true)], 200, 100);
                secondFrame = second.Arrange([Label("same", "second", interactive: true)], 50, 100);
                Assert.Equal(20, first.Arrange([Label("same", "changed")], 20, 100).Elements[0].Bounds.Width);
            }
            Assert.Equal(40.25f, first.Arrange([Label("same", "again")], 200, 100).Elements[0].Bounds.Width);
        }

        Assert.Equal(new DrawRect(0, 0, 40.25f, 10.5f), Assert.Single(firstFrame.Elements).Bounds);
        Assert.Equal(new DrawRect(0, 0, 50, 21.25f), Assert.Single(secondFrame.Elements).Bounds);
        Assert.Equal("first", Text(firstFrame, 0).Text);
        Assert.Equal("second", Text(secondFrame, 0).Text);
        Assert.Same(firstFrame.Elements[0], firstFrame.HitTest(40, 10));
        Assert.Same(secondFrame.Elements[0], secondFrame.HitTest(49, 21));
        Assert.Null(firstFrame.HitTest(41, 10));
    }

    [Fact]
    public void TenDisjointHundredClipSetsWithEmptyAndReversedPassesDoNotAccumulateClipRecords()
    {
        var measuring = new Measuring((_, _) => new(10.25f, 2.5f));
        using var adapter = new ClayLayoutAdapter(measuring);
        ElementFrame? snapshot = null;
        for (int pass = 0; pass < 10; pass++)
        {
            var labels = Enumerable.Range(0, 100).Select(i => Label($"pass{pass}-label{i}", $"{pass}:{i}")).ToArray();
            var frame = adapter.Arrange(labels, 100, 400);
            snapshot ??= frame;
            AssertHundred(frame, labels);
            var empty = adapter.Arrange([], 100, 400);
            Assert.Empty(empty.Elements);
            Assert.Empty(empty.Commands);
            Array.Reverse(labels);
            AssertHundred(adapter.Arrange(labels, 100, 400), labels);
        }

        Assert.Equal(2000, measuring.Calls.Count);
        Assert.NotNull(snapshot);
        Assert.Equal("pass0-label0", snapshot.Elements[0].Id);
        Assert.Equal("0:99", Text(snapshot, 99).Text);
        Assert.Equal(new DrawRect(0, 247.5f, 10.25f, 2.5f), snapshot.Elements[99].Bounds);
    }

    [Fact]
    public void MoreThanOneHundredFitLabelsAreAccepted()
    {
        // Fit text no longer uses a clip per label (FitShrink in the managed port), so Clay's old
        // 100-entry clip table no longer limits how many Fit labels a pass may hold.
        var measuring = new Measuring((_, _) => new(10.25f, 2.5f));
        using var adapter = new ClayLayoutAdapter(measuring);
        var hundred = Enumerable.Range(0, 100).Select(i => Label($"label{i}", $"text{i}")).ToArray();
        AssertHundred(adapter.Arrange(hundred, 100, 400), hundred);
        var more = Enumerable.Range(0, 300).Select(i => Label($"label{i}", $"text{i}")).ToArray();

        var frame = adapter.Arrange(more, 100, 1000);
        Assert.Equal(300, frame.Elements.Count);
        Assert.Equal(400, measuring.Calls.Count);
        AssertHundred(adapter.Arrange(hundred, 100, 400), hundred);
    }

    [Fact]
    public void MoreThanOneHundredMixedExplicitGrowAndFixedLabelsDoNotConsumeFitClipBudget()
    {
        var measuring = new Measuring((_, _) => new(10, 10));
        using var adapter = new ClayLayoutAdapter(measuring);
        var labels = Enumerable.Range(0, 100).Select(i => Label($"fit{i}", "fit", padding: 2))
            .Concat(Enumerable.Range(0, 120).Select(i => Label($"fixed{i}", "fixed", padding: 2, width: ElementSize.Fixed(33))))
            .Concat(Enumerable.Range(0, 120).Select(i => Label($"grow{i}", "grow", padding: 2, width: ElementSize.Grow)))
            .ToArray();
        var frame = adapter.Arrange(labels, 200, 6000);

        Assert.Equal(340, frame.Elements.Count);
        Assert.Equal(340, frame.Commands.Count);
        Assert.Equal(340, measuring.Calls.Count);
        for (int i = 0; i < labels.Length; i++)
        {
            float expectedWidth = i < 100 ? 14 : i < 220 ? 33 : 200;
            Assert.Equal(new DrawRect(0, i * 14, expectedWidth, 14), frame.Elements[i].Bounds);
            Assert.Equal(new DrawRect(2, i * 14 + 2, expectedWidth - 4, 10), Text(frame, i).Bounds);
        }
    }

    [Fact]
    public void FiveHundredElevenAuthoredNodesAllowAdditionalMeasurementChildrenButFiveHundredTwelveRejects()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring((_, _) => new(10, 1)), capacity: LayoutCapacity.Standard);
        var nodes = Enumerable.Range(0, 100).Select(i => Label($"label{i}", "text"))
            .Concat(Enumerable.Range(0, 411).Select(i => Box($"box{i}", new()
            {
                Width = ElementSize.Fixed(1), Height = ElementSize.Fixed(1)
            }))).ToArray();
        var frame = adapter.Arrange(nodes, 100, 1000);

        Assert.Equal(511, frame.Elements.Count);
        Assert.Equal(100, frame.Commands.Count);
        Assert.Equal(511, frame.Elements.Select(element => element.Path).Distinct().Count());
        Assert.Equal(new DrawRect(0, 510, 1, 1), frame.Elements[510].Bounds);
        var error = Assert.Throws<ArgumentException>(() => adapter.Arrange(
            nodes.Append(Box("extra", new())).ToArray(), 100, 1000));
        Assert.Contains("511 authored elements", error.Message);
        var recovered = adapter.Arrange(nodes, 100, 1000);
        Assert.Equal(frame.Elements.ToArray(), recovered.Elements.ToArray());
        Assert.Equal(frame.Commands.ToArray(), recovered.Commands.ToArray());
    }

    [Fact]
    public void MeasurementInternalsNeverAppearInFramesCommandsOrHitsAndUnicodeIsMeasuredWholeOnce()
    {
        const string content = "日本語 e\u0301 👩🏽‍💻 العربية \0 end";
        var measuring = new Measuring((_, _) => new(80.25f, 17.5f));
        using var adapter = new ClayLayoutAdapter(measuring);
        var label = Label("measure-width/日本語", content, padding: 2, interactive: true);
        label = label with { Options = label.Options with { Background = new(Ink), Border = new(Ink, 1) } };
        var parent = Box("parent", new(Padding: 3), label);
        parent = parent with { Options = parent.Options with { Interaction = new("parent-action") } };
        var frame = adapter.Arrange([parent], 40, 100);

        Assert.Equal((content, Style), Assert.Single(measuring.Calls));
        Assert.Equal(new[] { "parent", "measure-width/日本語" }, frame.Elements.Select(element => element.Id));
        Assert.Equal(2, frame.Elements.Select(element => element.Path).Distinct().Count());
        Assert.Equal(3, frame.Commands.Count);
        Assert.IsType<RoundedRectangleCommand>(frame.Commands[0]);
        var command = Assert.IsType<TextBoxCommand>(frame.Commands[1]);
        Assert.IsType<RoundedBorderCommand>(frame.Commands[2]);
        Assert.Equal(content, command.Text);
        Assert.Equal(Style, command.Style);
        Assert.Equal(Ink, command.Color);
        Assert.False(command.Wrap);
        Assert.Equal(new DrawRect(5, 5, 30, 17.5f), command.Bounds);
        Assert.Same(frame.Elements[0], frame.HitTest(1, 1));
        Assert.Same(frame.Elements[1], frame.HitTest(5, 5));
        Assert.Same(frame.Elements[0], frame.HitTest(38, 5));
        Assert.Null(frame.HitTest(40, 5));
        Assert.Null(frame.HitTest(80, 5));
    }

    [Fact]
    public void ManagedMeasurementFailurePropagatesBeforeNativePassAndAllowsFullBudgetRecovery()
    {
        var failure = new InvalidOperationException("measurement failed");
        var measuring = new Measuring((text, _) => text == "fail" ? throw failure : new(10.25f, 2.5f));
        using var adapter = new ClayLayoutAdapter(measuring);
        var allowed = Enumerable.Range(0, 100).Select(i => Label($"label{i}", $"text{i}")).ToArray();
        var before = adapter.Arrange(allowed, 100, 400);
        var failing = new[] { Label("ok", "ok"), Label("bad", "fail"), Label("unreached", "unreached") };

        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => adapter.Arrange(failing, 100, 400)));
        Assert.Equal(102, measuring.Calls.Count);
        Assert.DoesNotContain(measuring.Calls, call => call.Content == "unreached");
        var recovered = adapter.Arrange(allowed, 100, 400);
        AssertHundred(recovered, allowed);
        Assert.Equal(before.Elements.ToArray(), recovered.Elements.ToArray());
        Assert.Equal(before.Commands.ToArray(), recovered.Commands.ToArray());
        Assert.Equal(202, measuring.Calls.Count);
    }

    private static void AssertHundred(ElementFrame frame, IReadOnlyList<ElementDescription> labels)
    {
        Assert.Equal(100, frame.Elements.Count);
        Assert.Equal(100, frame.Commands.Count);
        for (int i = 0; i < 100; i++)
        {
            Assert.Equal(labels[i].Id, frame.Elements[i].Id);
            Assert.Equal(new DrawRect(0, i * 2.5f, 10.25f, 2.5f), frame.Elements[i].Bounds);
            Assert.Equal(labels[i].Options.Text!.Value.Content, Text(frame, i).Text);
            Assert.Equal(frame.Elements[i].Bounds, Text(frame, i).Bounds);
        }
    }

    private static TextBoxCommand Text(ElementFrame frame, int index) => Assert.IsType<TextBoxCommand>(frame.Commands[index]);

    private static ElementDescription Box(string id, ElementLayout layout, params ElementDescription[] children) =>
        new(id, new() { Layout = layout }, children);

    private static ElementDescription Label(string id, string content, float padding = 0,
        ElementSize? width = null, TextStyle? style = null, bool interactive = false) =>
        new(id, new()
        {
            Layout = new(Padding: padding) { Width = width ?? ElementSize.Fit },
            Text = new(content, style ?? Style, Ink),
            Interaction = interactive ? new("activate") : null
        }, []);

    private sealed class Measuring(Func<string, TextStyle, TextSize> measure) : ITextMeasurer
    {
        public List<(string Content, TextStyle Style)> Calls { get; } = [];

        public TextSize Measure(string text, TextStyle style)
        {
            Calls.Add((text, style));
            return measure(text, style);
        }
    }
}
