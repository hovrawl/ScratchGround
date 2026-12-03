using ScratchGround;
using ScratchGround.Visualiser;

namespace ScratchGround.Tests;

public sealed class VisualiserShellTests
{
    [Fact]
    public void LoadEntryExplainsTheShellDoesNotLoadSourceYet()
    {
        var scene = new VisualiserScene();
        Assert.True(scene.Activate("load-source"));
        using var adapter = new ClayLayoutAdapter(new Measuring());

        ElementFrame frame = adapter.Arrange(scene.Describe(maximized: false), 1120, 720);

        Assert.Contains(frame.Commands.OfType<TextBoxCommand>(), command =>
            command.Text.Contains("no code has been loaded", StringComparison.Ordinal));
        Assert.Contains(frame.Elements, element => element.Options.Interaction?.Action == "load-source");
        Assert.Contains(frame.Elements, element => element.Options.Interaction?.Action == "minimize");
        Assert.Contains(frame.Elements, element => element.Options.Interaction?.Action == "maximize");
        Assert.Contains(frame.Elements, element => element.Options.Interaction?.Action == "close");
        Assert.Contains(frame.Elements, element => element.Id == "graph-viewport");
    }

    [Fact]
    public void RootWindowUsesMatchingRoundedFillAndBorder()
    {
        var scene = new VisualiserScene();
        using var adapter = new ClayLayoutAdapter(new Measuring());

        ElementFrame frame = adapter.Arrange(scene.Describe(maximized: false), 1120, 720);
        DrawRect rootBounds = frame.Elements.Single(element => element.Id == "root").Bounds;
        RoundedRectangleCommand background = Assert.Single(frame.Commands.OfType<RoundedRectangleCommand>(),
            command => command.Bounds == rootBounds);
        RoundedBorderCommand border = Assert.Single(frame.Commands.OfType<RoundedBorderCommand>(),
            command => command.Bounds == rootBounds);

        Assert.True(background.Radius > 0);
        Assert.Equal(background.Radius, border.Radius);
        Assert.True(border.Width > 0);
    }

    [Fact]
    public void WindowStateFillsTheMonitorWorkAreaAndRestoresSignedBoundsAndDpi()
    {
        ScreenPixelRect restored = new(-1180, 45, 900, 650);
        var state = new WindowState(restored, 120);
        var monitor = new WindowsMonitorInfo(
            new(-1920, -100, 1920, 1080), new(-1920, -60, 1920, 1040), 144);
        var applied = new List<(ScreenPixelRect Bounds, uint Dpi)>();

        state.ToggleMaximize(monitor, (bounds, dpi) => applied.Add((bounds, dpi)));

        Assert.True(state.IsMaximized);
        Assert.Equal(monitor.WorkArea, state.CurrentBounds);
        Assert.Equal((monitor.WorkArea, 144u), Assert.Single(applied));

        state.ToggleMaximize(monitor, (bounds, dpi) => applied.Add((bounds, dpi)));

        Assert.False(state.IsMaximized);
        Assert.Equal(restored, state.CurrentBounds);
        Assert.Equal((restored, 120u), applied[1]);
    }

    [Fact]
    public void FailedBoundsChangeDoesNotCommitMaximiseState()
    {
        ScreenPixelRect restored = new(-500, 60, 900, 650);
        var state = new WindowState(restored, 96);
        var monitor = new WindowsMonitorInfo(new(0, 0, 1600, 900), new(0, 0, 1600, 860), 96);

        Assert.Throws<InvalidOperationException>(() => state.ToggleMaximize(monitor,
            (_, _) => throw new InvalidOperationException("bounds update failed")));

        Assert.False(state.IsMaximized);
        Assert.Equal(restored, state.CurrentBounds);
    }

    private sealed class Measuring : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 8, 24);

        public TextSize Measure(string text, TextStyle style, TextShape shape) =>
            new(MathF.Min(text.Length * 8, shape.MaxWidth), 24);
    }
}