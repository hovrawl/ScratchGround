using ScratchGround;

namespace ScratchGround.Tests;

public sealed class WindowsUiGeometryTests
{
    [Fact]
    public void CentersWithinWorkAreaWithNegativeVirtualDesktopCoordinates()
    {
        ScreenPixelRect centered = WindowsUiGeometry.CenteredWithin(
            new ScreenPixelRect(-1920, -200, 1920, 1080), new PixelSize(500, 300));

        Assert.Equal(new ScreenPixelRect(-1210, 190, 500, 300), centered);
    }

    [Fact]
    public void ConvertsSignedClientPixelsToFractionalDips()
    {
        LogicalPoint point = WindowsUiGeometry.ClientPixelsToDips(-15, 21, 144);

        Assert.Equal(-10, point.X, 5);
        Assert.Equal(14, point.Y, 5);
    }

    [Fact]
    public void ScalesDipSizeToPhysicalPixelsByRoundingUp()
    {
        Assert.Equal(new PixelSize(151, 76), WindowsUiGeometry.ToPixels(100.5f, 50.5f, 144));
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(100, 0)]
    [InlineData(-1, 100)]
    public void RejectsNonPositiveWindowSize(int width, int height)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            WindowsUiGeometry.CenteredWithin(new ScreenPixelRect(0, 0, 1920, 1080), new PixelSize(width, height)));
    }

    [Fact]
    public void RejectsInvalidMonitorAreaAndDpi()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            WindowsUiGeometry.CenteredWithin(new ScreenPixelRect(0, 0, 0, 1080), new PixelSize(100, 100)));
        Assert.Throws<ArgumentOutOfRangeException>(() => WindowsUiGeometry.ClientPixelsToDips(1, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => WindowsUiGeometry.ToPixels(float.NaN, 10, 96));
    }

    [Fact]
    public void HostOptionsRejectInvalidBoundsAndTitle()
    {
        Assert.Throws<ArgumentException>(() => new WindowsUiHostOptions(" ", new ScreenPixelRect(0, 0, 10, 10)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new WindowsUiHostOptions("Dock", new ScreenPixelRect(0, 0, -1, 10)));
    }
}