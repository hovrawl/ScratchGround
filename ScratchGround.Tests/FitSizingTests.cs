using ScratchGround;

namespace ScratchGround.Tests;

// Native win-x64 regression tests for measured leaves inside Clay's intrinsic sizing.
public class FitSizingTests
{
    private static readonly TextStyle Style = new("Test font", 16);
    private sealed class Measuring : ITextMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 10, 20);
    }

    [Theory]
    [InlineData(200, 58, 50)]
    [InlineData(40, 40, 32)]
    public void FitParentUsesTextPreferredWidthButCanShrink(float available, float parentWidth, float labelWidth)
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        UiBuilder ui = new();
        using (ui.OpenElement("parent", new() { Layout = new(Padding: 4) }))
        {
            using (ui.OpenElement("label", new() { Text = new("Label", Style, new(1, 1, 1)) })) { }
        }
        var frame = adapter.Arrange(ui.Complete(), available, 100);
        Assert.Equal(new DrawRect(0, 0, parentWidth, 28), frame.Elements[0].Bounds);
        Assert.Equal(new DrawRect(4, 4, labelWidth, 20), frame.Elements[1].Bounds);
        Assert.Equal("Label", Assert.IsType<TextBoxCommand>(Assert.Single(frame.Commands)).Text);
        Assert.Equal(2, frame.Elements.Count);
    }

    [Fact]
    public void IntrinsicWidthPropagatesThroughNestedFitContainersAndPadding()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        UiBuilder ui = new();
        using (ui.OpenElement("outer", new() { Layout = new(Padding: 6) }))
        using (ui.OpenElement("inner", new() { Layout = new(Padding: 4) }))
        using (ui.OpenElement("label", new()
        {
            Layout = new(Padding: 2), Text = new("Label", Style, new(1, 1, 1))
        })) { }
        var frame = adapter.Arrange(ui.Complete(), 200, 100);
        Assert.Equal(new DrawRect(0, 0, 74, 44), frame.Elements[0].Bounds);
        Assert.Equal(new DrawRect(6, 6, 62, 32), frame.Elements[1].Bounds);
        Assert.Equal(new DrawRect(10, 10, 54, 24), frame.Elements[2].Bounds);
        Assert.Equal(new DrawRect(12, 12, 50, 20), Assert.IsType<TextBoxCommand>(Assert.Single(frame.Commands)).Bounds);
    }
}
