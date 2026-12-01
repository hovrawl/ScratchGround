using ScratchGround;

namespace ScratchGround.Tests;

public class PlacementTests
{
    [Theory]
    [InlineData(100, 96u, 100)]
    [InlineData(100, 120u, 125)]
    [InlineData(100, 144u, 150)]
    [InlineData(100, 192u, 200)]
    [InlineData(0, 144u, 0)]
    [InlineData(10.5, 96u, 11)] // midpoint rounds away from zero
    public void ToPhysical_ScalesByDpi(double logical, uint dpi, int expected)
    {
        Assert.Equal(expected, Placement.ToPhysical(logical, dpi));
    }

    [Fact]
    public void Centered_PrimaryMonitorAtBaseDpi()
    {
        var area = new PixelRect(0, 0, 1920, 1080);

        var result = Placement.Centered(area, 96, 800, 500);

        Assert.Equal(new PixelRect(560, 290, 800, 500), result);
    }

    [Fact]
    public void Centered_ScalesSizeButStaysCenteredAtHigherDpi()
    {
        var area = new PixelRect(0, 0, 3840, 2160);

        var result = Placement.Centered(area, 192, 800, 500);

        Assert.Equal(new PixelRect(1120, 580, 1600, 1000), result);
    }

    [Fact]
    public void Centered_UsesWorkAreaOffset()
    {
        // Work area below a 40px taskbar at the top of the monitor.
        var area = new PixelRect(0, 40, 1920, 1040);

        var result = Placement.Centered(area, 96, 800, 500);

        Assert.Equal(new PixelRect(560, 310, 800, 500), result);
    }

    [Fact]
    public void Centered_SupportsNegativeCoordinatesOnMonitorLeftOfAndAbovePrimary()
    {
        var area = new PixelRect(-1920, -1080, 1920, 1080);

        var result = Placement.Centered(area, 96, 800, 500);

        Assert.Equal(new PixelRect(-1360, -790, 800, 500), result);
    }

    [Fact]
    public void Centered_ClampsToAreaWhenPresetIsLarger()
    {
        var area = new PixelRect(100, 50, 640, 400);

        var result = Placement.Centered(area, 96, 800, 500);

        Assert.Equal(area, result);
    }

    [Fact]
    public void Centered_ResultStaysInsideArea()
    {
        var area = new PixelRect(-2560, 120, 2560, 1440);

        var result = Placement.Centered(area, 144, 801, 501);

        Assert.True(result.X >= area.X);
        Assert.True(result.Y >= area.Y);
        Assert.True(result.Right <= area.Right);
        Assert.True(result.Bottom <= area.Bottom);
    }
}
