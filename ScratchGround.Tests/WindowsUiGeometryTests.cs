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
    [InlineData(96, 10)]
    [InlineData(144, 15)]
    [InlineData(120, 13)]
    public void InflatesPresentationBoundsByRoundedDpiAwarePadding(uint dpi, int expectedPadding)
    {
        ScreenPixelRect result = WindowsUiGeometry.InflateForPresentation(
            new ScreenPixelRect(-1920, 100, 800, 600), 10, dpi);

        Assert.Equal(new ScreenPixelRect(
            -1920 - expectedPadding,
            100 - expectedPadding,
            800 + 2 * expectedPadding,
            600 + 2 * expectedPadding), result);
    }

    [Fact]
    public void ZeroPresentationPaddingPreservesContentBounds()
    {
        ScreenPixelRect content = new(-2560, -100, 800, 600);

        Assert.Equal(content, WindowsUiGeometry.InflateForPresentation(content, 0, 144));
        Assert.Equal(0, new WindowsUiHostOptions("Dock", content).PresentationPaddingDips);
    }

    [Fact]
    public void NormalHostShowsInTaskbarUnlessItOptsOut()
    {
        var bounds = new ScreenPixelRect(-400, 50, 900, 600);

        Assert.True(new WindowsUiHostOptions("Visualiser", bounds).ShowInTaskbar);
        Assert.False(new WindowsUiHostOptions("Dock", bounds, showInTaskbar: false).ShowInTaskbar);
    }

    [Fact]
    public void FileDropsAreOffUnlessTheHostAsksForThem()
    {
        var bounds = new ScreenPixelRect(0, 0, 900, 600);

        Assert.False(new WindowsUiHostOptions("Visualiser", bounds).AcceptsFileDrops);
        Assert.True(new WindowsUiHostOptions("Dock", bounds, acceptsFileDrops: true).AcceptsFileDrops);
    }

    [Fact]
    public void RejectsInvalidPresentationPaddingAndDpi()
    {
        var bounds = new ScreenPixelRect(0, 0, 100, 100);

        Assert.Throws<ArgumentOutOfRangeException>(() => WindowsUiGeometry.InflateForPresentation(bounds, -1, 96));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            WindowsUiGeometry.InflateForPresentation(bounds, float.NaN, 96));
        Assert.Throws<ArgumentOutOfRangeException>(() => WindowsUiGeometry.InflateForPresentation(bounds, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new WindowsUiHostOptions("Dock", bounds, presentationPaddingDips: float.PositiveInfinity));
        Assert.Throws<OverflowException>(() => WindowsUiGeometry.InflateForPresentation(
            new ScreenPixelRect(int.MinValue, 0, 10, 10), 1, 96));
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
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new WindowsUiHostOptions("Dock", new ScreenPixelRect(0, 0, -1, 10)));
    }
}