using ScratchGround.Dock;

namespace ScratchGround.Tests;

public sealed class DockLayoutTests
{
    [Theory]
    [InlineData(120, 200)]
    [InlineData(260, 300)]
    public void DockDescriptionArrangesWrappedTextAndKeepsActionsSeparate(
        float measuredCounterTextWidth, float expectedCounterWidth)
    {
        Measuring text = new(measuredCounterTextWidth);
        IReadOnlyList<ElementDescription> description = Program.Describe(text);
        using var adapter = new ClayLayoutAdapter(text);

        ElementFrame frame = adapter.Arrange(description, 680, 260);

        ArrangedElement paragraph = Assert.Single(frame.Elements, element => element.Id == "description");
        Assert.Equal(680 - 2 * 22 - 20 - expectedCounterWidth, paragraph.Bounds.Width);
        Assert.Contains(text.WrappedWidths, width => MathF.Abs(width - paragraph.Bounds.Width) < 0.01f);

        ArrangedElement counter = Assert.Single(frame.Elements, element => element.Id == "counter");
        ArrangedElement close = Assert.Single(frame.Elements, element => element.Id == "close");
        Assert.Equal(expectedCounterWidth, counter.Bounds.Width);
        Assert.Equal("increment", counter.Options.Interaction?.Action);
        Assert.Equal("close", close.Options.Interaction?.Action);
        Assert.NotEqual(counter.Bounds, close.Bounds);
    }

    private sealed class Measuring(float counterTextWidth) : ITextLayoutMeasurer
    {
        public List<float> WrappedWidths { get; } = [];

        public TextSize Measure(string text, TextStyle style) =>
            text.StartsWith("Clicks: ", StringComparison.Ordinal)
                ? new(counterTextWidth, 20)
                : new(text.Length * 6, 20);

        public TextSize Measure(string text, TextStyle style, TextShape shape)
        {
            WrappedWidths.Add(shape.MaxWidth);
            return new(shape.MaxWidth, 60);
        }
    }
}