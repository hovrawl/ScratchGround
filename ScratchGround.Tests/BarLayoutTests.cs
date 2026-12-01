using ScratchGround;

namespace ScratchGround.Tests;

public class BarLayoutTests
{
    // Height 32, 12 side padding, 6 top margin, 21 of window margin around the bar.
    private static readonly BarPreset Preset = new(32, 12, 6, 21);

    [Fact]
    public void Top_PlacesTheBarInsetFromTheTopAndSidesAtBaseDpi()
    {
        var area = new PixelRect(0, 0, 1920, 1040);

        BarLayout layout = BarPlacement.Top(area, 96, Preset);

        Assert.Equal(new PixelRect(12, 6, 1896, 32), layout.Visual);
    }

    [Fact]
    public void Top_WindowIsTheVisualBarPlusTheMarginOnEverySide()
    {
        var area = new PixelRect(0, 0, 1920, 1040);

        BarLayout layout = BarPlacement.Top(area, 96, Preset);

        Assert.Equal(new PixelRect(12 - 21, 6 - 21, 1896 + 42, 32 + 42), layout.Window);
    }

    [Fact]
    public void Top_VisualInWindowIsTheMarginOffset()
    {
        var area = new PixelRect(0, 0, 1920, 1040);

        BarLayout layout = BarPlacement.Top(area, 96, Preset);

        Assert.Equal(new PixelRect(21, 21, 1896, 32), layout.VisualInWindow);
    }

    [Fact]
    public void Top_ScalesEveryMeasurementByDpi()
    {
        var area = new PixelRect(0, 0, 2880, 1560);

        BarLayout layout = BarPlacement.Top(area, 144, Preset);

        // 12 -> 18, 6 -> 9, 32 -> 48, 21 -> 31.5 rounds away from zero to 32.
        Assert.Equal(new PixelRect(18, 9, 2880 - 36, 48), layout.Visual);
        Assert.Equal(32, layout.VisualInWindow.X);
    }

    [Fact]
    public void Top_FollowsTheWorkAreaOffsetOnAMonitorLeftOfAndAbovePrimary()
    {
        // Left of the primary monitor, above it, with a 40 px taskbar at the top already removed.
        var area = new PixelRect(-1920, -1040, 1920, 1000);

        BarLayout layout = BarPlacement.Top(area, 96, Preset);

        Assert.Equal(new PixelRect(-1920 + 12, -1040 + 6, 1896, 32), layout.Visual);
        Assert.True(layout.Window.X < layout.Visual.X);
        Assert.True(layout.Window.Y < layout.Visual.Y);
    }

    [Fact]
    public void Top_WindowAlwaysContainsTheVisualBar()
    {
        var area = new PixelRect(100, 50, 1366, 728);

        foreach (uint dpi in new uint[] { 96, 120, 144, 168, 192 })
        {
            BarLayout layout = BarPlacement.Top(area, dpi, Preset);

            Assert.True(layout.Window.X <= layout.Visual.X);
            Assert.True(layout.Window.Y <= layout.Visual.Y);
            Assert.True(layout.Window.Right >= layout.Visual.Right);
            Assert.True(layout.Window.Bottom >= layout.Visual.Bottom);
        }
    }

    [Fact]
    public void Top_NarrowAreaDoesNotProduceANegativeWidth()
    {
        var area = new PixelRect(0, 0, 10, 100);

        BarLayout layout = BarPlacement.Top(area, 96, Preset);

        Assert.Equal(0, layout.Visual.Width);
    }

    [Fact]
    public void PixelRect_InflateGrowsOnEverySide()
    {
        Assert.Equal(new PixelRect(-2, -2, 14, 14), new PixelRect(0, 0, 10, 10).Inflate(2));
        Assert.Equal(new PixelRect(8, 18, 4, 4), new PixelRect(5, 15, 10, 10).Inflate(-3));
    }
}
