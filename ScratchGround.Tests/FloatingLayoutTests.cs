using ScratchGround;

namespace ScratchGround.Tests;

// Native win-x64 layout integration tests for floating elements (Clay's floating config).
public class FloatingLayoutTests
{
    private static readonly DrawColor Fill = new(.2f, .4f, .8f);

    private sealed class Measuring : ITextMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 10, 20);
    }

    private static IReadOnlyList<ElementDescription> Scene(ElementFloating floating)
    {
        UiBuilder ui = new();
        using (ui.OpenElement("root", new() { Layout = new(ElementDirection.Row) { Width = ElementSize.Grow, Height = ElementSize.Grow } }))
        {
            using (ui.OpenElement("content", new()
                   {
                       Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Grow },
                       Interaction = new("content")
                   }))
            {
                using (ui.OpenElement("overlay", new()
                       {
                           Layout = new() { Width = ElementSize.Fixed(80), Height = ElementSize.Fixed(40) },
                           Background = new(Fill),
                           Floating = floating
                       }))
                {
                    using (ui.OpenElement("button", new()
                           {
                               Layout = new() { Width = ElementSize.Fixed(20), Height = ElementSize.Fixed(20) },
                               Interaction = new("button")
                           }))
                    {
                    }
                }
            }

            using (ui.OpenElement("after", new()
                   {
                       Layout = new() { Width = ElementSize.Fixed(50), Height = ElementSize.Grow },
                       Interaction = new("after")
                   }))
            {
            }
        }

        return ui.Complete();
    }

    [Fact]
    public void FloatingTakesNoFlowSpaceAndIsPlacedByItsAnchors()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(Scene(new(ElementPoint: ElementAnchor.RightBottom, ParentPoint: ElementAnchor.RightBottom, OffsetX: -10, OffsetY: -5)), 300, 100);

        ArrangedElement content = frame.Elements.Single(e => e.Id == "content");
        ArrangedElement overlay = frame.Elements.Single(e => e.Id == "overlay");
        Assert.Equal(new DrawRect(0, 0, 250, 100), content.Bounds);
        Assert.Equal(new DrawRect(160, 55, 80, 40), overlay.Bounds);
    }

    [Fact]
    public void FloatingIsPaintedAndListedAfterEverythingInFlow()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(Scene(new()), 300, 100);

        Assert.Equal(["root", "content", "after", "overlay", "button"], frame.Elements.Select(e => e.Id));
        var background = Assert.IsType<RoundedRectangleCommand>(Assert.Single(frame.Commands));
        Assert.Equal(new DrawRect(0, 0, 80, 40), background.Bounds);
    }

    [Fact]
    public void FloatingThatCapturesHidesWhatIsBeneath()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame captured = adapter.Arrange(Scene(new()), 300, 100);
        ElementFrame passed = adapter.Arrange(Scene(new(CapturesPointer: false)), 300, 100);

        Assert.Equal("button", captured.HitTest(10, 10)?.Id);
        Assert.Null(captured.HitTest(60, 30));
        Assert.Equal("content", passed.HitTest(60, 30)?.Id);
        Assert.Equal("content", captured.HitTest(100, 60)?.Id);
    }
}
