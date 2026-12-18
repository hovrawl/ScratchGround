using ScratchGround;

namespace ScratchGround.Tests;

// These are native win-x64 layout integration tests, not pure math or GUI tests.
public class ClayLayoutTests
{
    private static readonly DrawColor Blue = new(.2f, .4f, .8f);
    private static readonly TextStyle Style = new("Test font", 16);
    private sealed class Measuring : ITextMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 10, 20);
    }

    [Fact]
    public void NestedRowUsesPaddingGapsAndRemainingWidth()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        var commands = adapter.Layout(Row(), 300, 100);
        Assert.Equal(new DrawRect(0, 0, 300, 100), Rect(commands[0]));
        Assert.Equal(new DrawRect(10, 10, 50, 20), Rect(commands[1]));
        Assert.Equal(new DrawRect(65, 10, 225, 20), Rect(commands[2]));
    }

    [Fact]
    public void WidthRebuildChangesGrowGeometryWithoutMutatingEarlierCommands()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        var roots = Row();
        var narrow = adapter.Layout(roots, 300, 100);
        var wide = adapter.Layout(roots, 500, 100);
        Assert.Equal(225, Rect(narrow[2]).Width);
        Assert.Equal(425, Rect(wide[2]).Width);
        Assert.Equal(65, Rect(wide[2]).X);
    }

    [Fact]
    public void MeasuredLabelSizesItsPaddedFitContainerAndKeepsManagedPaint()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        UiBuilder ui = new();
        using (ui.OpenElement("label", new()
        {
            Layout = new(Padding: 4),
            Background = new(Blue, 7.5f),
            Text = new("日本語🙂", Style, new(1, 1, 1))
        })) { }
        var commands = adapter.Layout(ui.Complete(), 300, 100);
        var background = Assert.IsType<RoundedRectangleCommand>(commands[0]);
        var text = Assert.IsType<TextBoxCommand>(commands[1]);
        Assert.Equal(new DrawRect(0, 0, 58, 28), background.Bounds);
        Assert.Equal(7.5f, background.Radius);
        Assert.Equal(Blue, background.Color);
        Assert.Equal(new DrawRect(4, 4, 50, 20), text.Bounds);
        Assert.Equal("日本語🙂", text.Text);
        Assert.Equal(Style, text.Style);
        Assert.False(text.Wrap);
    }

    [Fact]
    public void GrowTextUsesAvailableWidthRatherThanLongLabelWidth()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        UiBuilder ui = new();
        using (ui.OpenElement("label", new()
        {
            Layout = new(Padding: 4) { Width = ElementSize.Grow },
            Text = new(new string('x', 200), Style, Blue)
        })) { }
        TextBoxCommand command = Assert.IsType<TextBoxCommand>(Assert.Single(adapter.Layout(ui.Complete(), 100, 80)));
        Assert.Equal(new DrawRect(4, 4, 92, 20), command.Bounds);
        Assert.Equal(200, command.Text.Length);
    }

    [Fact]
    public void DefaultFitTextShrinksToAvailableWidthForEllipsis()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        UiBuilder ui = new();
        using (ui.OpenElement("label", new()
        {
            Layout = new(Padding: 4),
            Text = new(new string('x', 200), Style, Blue)
        })) { }
        var command = Assert.IsType<TextBoxCommand>(Assert.Single(adapter.Layout(ui.Complete(), 100, 80)));
        Assert.Equal(new DrawRect(4, 4, 92, 20), command.Bounds);
    }

    [Fact]
    public void CompactDemoFitsTheMinimumSupportedWorkArea()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        var commands = adapter.Layout(LayoutExperiment.BuildDescription(true, true, false), 240, 300);
        foreach (var command in commands)
        {
            DrawRect bounds = command switch
            {
                TextBoxCommand label => label.Bounds,
                RoundedBorderCommand border => border.Bounds,
                _ => Rect(command)
            };
            Assert.InRange(bounds.Right, 0, 240.01f);
            Assert.InRange(bounds.Bottom, 0, 300.01f);
        }
    }

    [Fact]
    public void MultipleContextsCanBeInterleavedAndDisposedIndependently()
    {
        using var first = new ClayLayoutAdapter(new Measuring());
        var second = new ClayLayoutAdapter(new Measuring());
        Assert.Equal(225, Rect(first.Layout(Row(), 300, 100)[2]).Width);
        Assert.Equal(425, Rect(second.Layout(Row(), 500, 100)[2]).Width);
        second.Dispose();
        second.Dispose();
        Assert.Equal(325, Rect(first.Layout(Row(), 400, 100)[2]).Width);
        Assert.Throws<ObjectDisposedException>(() => second.Layout(Row(), 100, 100));
    }

    [Fact]
    public void AnonymousAndSeparatorContainingIdsDoNotAlias()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        UiBuilder ui = new();
        using (ui.OpenElement("a/b", new() { Background = new(Blue) })) { }
        using (ui.OpenElement("a"))
        {
            using (ui.OpenElement("b", new() { Background = new(Blue) })) { }
        }
        using (ui.OpenElement(null, new() { Background = new(Blue) })) { }
        using (ui.OpenElement(null, new() { Background = new(Blue) })) { }
        Assert.Equal(4, adapter.Layout(ui.Complete(), 100, 100).Count);
    }

    [Fact]
    public void EmptyPassAndRepeatedChangingLabelsWork()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        Assert.Empty(adapter.Layout([], 100, 100));
        for (int i = 1; i < 20; i++)
        {
            UiBuilder ui = new();
            using (ui.OpenElement("label", new() { Text = new(new string('x', i), Style, Blue) })) { }
            var command = Assert.IsType<TextBoxCommand>(Assert.Single(adapter.Layout(ui.Complete(), 300, 100)));
            Assert.Equal(i * 10, command.Bounds.Width);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void InvalidViewportIsRejected(float size)
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        Assert.Throws<ArgumentOutOfRangeException>(() => adapter.Layout([], size, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => adapter.Layout([], 100, size));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(.5f)]
    [InlineData(65536)]
    [InlineData(float.NaN)]
    public void UnsupportedSpacingIsNotSilentlyRounded(float spacing)
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        UiBuilder ui = new();
        using (ui.OpenElement("panel", new() { Layout = new(Padding: spacing) })) { }
        Assert.Throws<ArgumentOutOfRangeException>(() => adapter.Layout(ui.Complete(), 100, 100));
        Assert.Equal(3, adapter.Layout(Row(), 300, 100).Count);
    }

    [Fact]
    public void UnsupportedWrapFailsBeforeNativePassAndAdapterRemainsUsable()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        UiBuilder ui = new();
        using (ui.OpenElement("text", new() { Text = new("wrapped", Style, Blue, Wrap: true) })) { }
        Assert.Throws<NotSupportedException>(() => adapter.Layout(ui.Complete(), 100, 100));
        Assert.Equal(3, adapter.Layout(Row(), 300, 100).Count);
    }

    [Fact]
    public void DemoVariantsKeepCommandCountsAndLayoutWithinPanelAtNormalSizes()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        foreach (bool longer in new[] { false, true })
        foreach (bool reverse in new[] { false, true })
        foreach (bool spacious in new[] { false, true })
        foreach (int width in new[] { 680, 1000 })
        {
            var commands = adapter.Layout(LayoutExperiment.BuildDescription(longer, reverse, spacious), width, 420);
            Assert.Equal(29, commands.Count);
            foreach (DrawCommand command in commands)
            {
                DrawRect bounds = command switch
                {
                    RoundedRectangleCommand rect => rect.Bounds,
                    RoundedBorderCommand border => border.Bounds,
                    TextBoxCommand text => text.Bounds,
                    _ => throw new InvalidOperationException()
                };
                Assert.InRange(bounds.X, 0, width);
                Assert.InRange(bounds.Y, 0, 420);
                Assert.InRange(bounds.Right, 0, width + .01f);
                Assert.InRange(bounds.Bottom, 0, 420.01f);
            }
        }
    }

    [Fact]
    public void PersistentContextPrunesFitTextMeasurementClipsAcrossFrames()
    {
        using ClayLayoutAdapter layout = new(new Measuring());
        for (int frame = 0; frame < 4; frame++)
        {
            UiBuilder ui = new();
            using (ui.OpenElement("list", new()
            {
                Layout = new(ElementDirection.Column) { Width = ElementSize.Grow, Height = ElementSize.Grow }
            }))
            {
                // 40 distinct Fit-text IDs per frame x 4 frames = 160 total; once over native Clay's 100-entry clip array.
                for (int i = 0; i < 40; i++)
                {
                    using (ui.OpenElement($"item-{frame}-{i}", new()
                    {
                        Layout = new() { Width = ElementSize.Fit, Height = ElementSize.Fit },
                        Text = new($"Label {frame}-{i}", Style, Blue)
                    })) { }
                }
            }

            ElementFrame arranged = layout.Arrange(ui.Complete(), 400, 1200, 1f / 60f);
            Assert.Equal(41, arranged.Elements.Count);
            Assert.False(layout.HasActiveTransitions);
        }
    }

    [Fact]
    public void PersistentContextHandlesFullMaxElementSwapAcrossFrames()
    {
        using ClayLayoutAdapter layout = new(new Measuring());
        for (int frame = 0; frame < 2; frame++)
        {
            UiBuilder ui = new();
            using (ui.OpenElement($"root-{frame}", new()
            {
                Layout = new(ElementDirection.Column) { Width = ElementSize.Grow, Height = ElementSize.Grow }
            }))
            {
                // 510 children + 1 root = 511 authored elements, 100% new IDs on frame 1.
                for (int i = 0; i < 510; i++)
                {
                    using (ui.OpenElement($"box-{frame}-{i}", new()
                    {
                        Layout = new() { Width = ElementSize.Fixed(10), Height = ElementSize.Fixed(1) }
                    })) { }
                }
            }

            ElementFrame arranged = layout.Arrange(ui.Complete(), 400, 800);
            Assert.Equal(511, arranged.Elements.Count);
        }
    }

    [Fact]
    public void CompactCapacityEnforcesItsAuthoredElementCeiling()
    {
        using ClayLayoutAdapter compact = new(new Measuring(), capacity: LayoutCapacity.Compact);

        // Compact enforces its 127 authored-element ceiling.
        UiBuilder ui = new();
        using (ui.OpenElement("root", new() { Layout = new(ElementDirection.Column) { Width = ElementSize.Grow, Height = ElementSize.Grow } }))
        {
            for (int i = 0; i < 127; i++)
            {
                using (ui.OpenElement($"item-{i}", new() { Layout = new() { Width = ElementSize.Fixed(10), Height = ElementSize.Fixed(1) } })) { }
            }
        }

        ArgumentException error = Assert.Throws<ArgumentException>(() => compact.Arrange(ui.Complete(), 400, 400));
        Assert.Contains("127 authored elements", error.Message);
    }

    [Fact]
    public void DefaultCapacityHasNoElementLimit()
    {
        using ClayLayoutAdapter layout = new(new Measuring());
        Assert.Equal(LayoutCapacity.Unlimited, layout.Capacity);

        UiBuilder ui = new();
        using (ui.OpenElement("root", new() { Layout = new(ElementDirection.Column) { Width = ElementSize.Grow, Height = ElementSize.Grow } }))
        {
            for (int i = 0; i < 5000; i++)
            {
                using (ui.OpenElement($"item-{i}", new() { Layout = new() { Width = ElementSize.Fixed(10), Height = ElementSize.Fixed(1) } })) { }
            }
        }

        ElementFrame arranged = layout.Arrange(ui.Complete(), 400, 8000);
        Assert.Equal(5001, arranged.Elements.Count);
        Assert.Equal(new DrawRect(0, 4999, 10, 1), arranged.Elements[5000].Bounds);
    }

    private static DrawRect Rect(DrawCommand command) => Assert.IsType<RoundedRectangleCommand>(command).Bounds;

    private static IReadOnlyList<ElementDescription> Row()
    {
        UiBuilder ui = new();
        using (ui.OpenElement("row", new()
        {
            Layout = new(ElementDirection.Row, Padding: 10, Gap: 5)
            {
                Width = ElementSize.Grow, Height = ElementSize.Grow
            },
            Background = new(Blue)
        }))
        {
            using (ui.OpenElement("fixed", new()
            {
                Layout = new() { Width = ElementSize.Fixed(50), Height = ElementSize.Fixed(20) },
                Background = new(Blue)
            })) { }
            using (ui.OpenElement("grow", new()
            {
                Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fixed(20) },
                Background = new(Blue)
            })) { }
        }
        return ui.Complete();
    }
}
