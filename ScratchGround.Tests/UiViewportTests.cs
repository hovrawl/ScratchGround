using ScratchGround;

namespace ScratchGround.Tests;

public class UiViewportTests
{
    [Fact]
    public void ANewBuilderHasNoViewportUntilOneIsSet()
    {
        var ui = new UiBuilder();
        Assert.False(ui.Viewport.IsKnown);

        ui.Viewport = new UiViewport(390, 844, 3);
        Assert.Equal(new UiViewport(390, 844, 3), ui.Viewport);
        Assert.True(ui.Viewport.IsKnown);
        Assert.True(ui.Viewport.IsPortrait);
        Assert.False(new UiViewport(844, 390).IsPortrait);
    }

    [Fact]
    public void ResetKeepsTheViewport()
    {
        var ui = new UiBuilder { Viewport = new UiViewport(320, 640) };
        ui.Reset();
        Assert.Equal(new UiViewport(320, 640), ui.Viewport);
    }

    [Theory]
    [InlineData(-1, 10, 1)]
    [InlineData(10, float.NaN, 1)]
    [InlineData(10, 10, float.PositiveInfinity)]
    public void ANegativeOrNonFiniteViewportIsRefused(float width, float height, float scale)
    {
        var ui = new UiBuilder();
        Assert.Throws<ArgumentOutOfRangeException>(() => ui.Viewport = new UiViewport(width, height, scale));
    }

    [Fact]
    public void TheHostSetsTheViewportAndDescribeCanOnlyReadIt()
    {
        var ui = new UiBuilder();
        ui.BeginHostPass(new UiViewport(1280, 800, 1.5f));
        Assert.Equal(new UiViewport(1280, 800, 1.5f), ui.Viewport);
        Assert.Throws<InvalidOperationException>(() => ui.Viewport = new UiViewport(10, 10));
        ui.EndHostPass();

        Assert.Throws<InvalidOperationException>(() => ui.Viewport = new UiViewport(10, 10));
        Assert.Equal(new UiViewport(1280, 800, 1.5f), ui.Viewport);
    }
}
