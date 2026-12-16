using ScratchGround;

namespace ScratchGround.Tests;

// Native win-x64 layout integration tests for clipped elements (Clay's clip config).
public class ClipLayoutTests
{
    private sealed class Measuring : ITextMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 10, 20);
    }

    // A column whose middle holds content taller than the window, then a fixed bar that must stay inside it.
    private static IReadOnlyList<ElementDescription> Scene(ElementClip? clip)
    {
        UiBuilder ui = new();
        using (ui.OpenElement("root", new() { Layout = new(ElementDirection.Column) { Width = ElementSize.Grow, Height = ElementSize.Grow } }))
        {
            using (ui.OpenElement("middle", new()
                   {
                       Layout = new(ElementDirection.Column) { Width = ElementSize.Grow, Height = ElementSize.Grow },
                       Clip = clip
                   }))
            {
                using (ui.OpenElement("tall", new() { Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fixed(500) } }))
                {
                }
            }

            using (ui.OpenElement("bar", new() { Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fixed(20) } }))
            {
            }
        }

        return ui.Complete();
    }

    [Fact]
    public void AClippedElementShrinksBelowItsContentAndClipsItsChildren()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(Scene(new ElementClip()), 300, 200);

        ArrangedElement middle = frame.Elements.Single(e => e.Id == "middle");
        ArrangedElement bar = frame.Elements.Single(e => e.Id == "bar");
        Assert.Equal(180, middle.Bounds.Height, 0.5f);
        Assert.Equal(180, bar.Bounds.Y, 0.5f);
        Assert.Equal(500, frame.Elements.Single(e => e.Id == "tall").Bounds.Height, 0.5f);
        Assert.Contains(frame.Commands, c => c is PushClipCommand push && push.Bounds == middle.Bounds);
        Assert.Single(frame.Commands.OfType<PopClipCommand>());
    }

    [Fact]
    public void WithoutAClipTheContentPushesTheBarOut()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(Scene(null), 300, 200);

        Assert.True(frame.Elements.Single(e => e.Id == "bar").Bounds.Y >= 500);
        Assert.Empty(frame.Commands.OfType<PushClipCommand>());
    }
}
