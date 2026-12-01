using ScratchGround;

namespace ScratchGround.Tests;

public class ShadowTests
{
    // The status bar's shadow: sigma 6, 18 margin, 45% opacity, 12 corner radius (logical units).
    private static readonly ShadowStyle Bar = new(6, 18, 0.45f, 12);

    [Fact]
    public void Pixels_AtBaseDpi()
    {
        Assert.Equal(18, Bar.MarginPixels(96));
        Assert.Equal(12, Bar.ReachPixels(96)); // two sigma and the corner radius are both 12
        Assert.Equal(30, Bar.BorderPixels(96));
        Assert.Equal(62, Bar.TileSizePixels(96));
    }

    [Fact]
    public void Pixels_ScaleWithDpi()
    {
        Assert.Equal(27, Bar.MarginPixels(144));
        Assert.Equal(18, Bar.ReachPixels(144));
        Assert.Equal(45, Bar.BorderPixels(144));
        Assert.Equal(92, Bar.TileSizePixels(144));
    }

    [Fact]
    public void Reach_UsesTheCornerRadiusWhenItExceedsTwoSigma()
    {
        var style = new ShadowStyle(3, 18, 0.5f, 20);

        Assert.Equal(20, style.ReachPixels(96));
    }

    [Fact]
    public void ABarShapeIsLargeEnoughToNineSlice()
    {
        // The 32 unit bar plus the shadow margin on both sides must be at least twice the border.
        foreach (uint dpi in new uint[] { 96, 120, 144, 192 })
        {
            int shadowHeight = Placement.ToPhysical(32, dpi) + 2 * Bar.MarginPixels(dpi);

            Assert.True(shadowHeight >= 2 * Bar.BorderPixels(dpi), $"dpi {dpi}");
        }
    }
}

public class NineSliceTests
{
    [Fact]
    public void Compute_ReturnsNineRegionsInRowMajorOrder()
    {
        IReadOnlyList<SliceRect> slices = NineSlice.Compute(200, 100, 62, 30);

        Assert.Equal(9, slices.Count);
        Assert.Equal(new PixelRect(0, 0, 30, 30), slices[0].Destination);
        Assert.Equal(new PixelRect(170, 0, 30, 30), slices[2].Destination);
        Assert.Equal(new PixelRect(0, 70, 30, 30), slices[6].Destination);
        Assert.Equal(new PixelRect(170, 70, 30, 30), slices[8].Destination);
    }

    [Fact]
    public void Compute_CornersAreCopiedOneToOne()
    {
        IReadOnlyList<SliceRect> slices = NineSlice.Compute(200, 100, 62, 30);

        foreach (int corner in new[] { 0, 2, 6, 8 })
        {
            Assert.Equal(slices[corner].Source.Width, slices[corner].Destination.Width);
            Assert.Equal(slices[corner].Source.Height, slices[corner].Destination.Height);
        }
    }

    [Fact]
    public void Compute_DestinationsCoverTheDestinationExactlyOnce()
    {
        IReadOnlyList<SliceRect> slices = NineSlice.Compute(333, 97, 62, 30);

        long area = slices.Sum(slice => (long)slice.Destination.Width * slice.Destination.Height);

        Assert.Equal(333L * 97, area);
        Assert.Equal(0, slices[0].Destination.X);
        Assert.Equal(333, slices[8].Destination.Right);
        Assert.Equal(97, slices[8].Destination.Bottom);
    }

    [Fact]
    public void Compute_SourcesCoverTheTileExactlyOnce()
    {
        IReadOnlyList<SliceRect> slices = NineSlice.Compute(333, 97, 62, 30);

        long area = slices.Sum(slice => (long)slice.Source.Width * slice.Source.Height);

        Assert.Equal(62L * 62, area);
    }

    [Fact]
    public void Compute_CenterStretchesWhileCornersDoNot()
    {
        IReadOnlyList<SliceRect> slices = NineSlice.Compute(200, 100, 62, 30);

        SliceRect center = slices[4];

        Assert.Equal(new PixelRect(30, 30, 2, 2), center.Source);
        Assert.Equal(new PixelRect(30, 30, 140, 40), center.Destination);
    }

    [Fact]
    public void Compute_AcceptsADestinationExactlyTwiceTheBorder()
    {
        IReadOnlyList<SliceRect> slices = NineSlice.Compute(60, 60, 62, 30);

        Assert.Equal(0, slices[4].Destination.Width);
        Assert.Equal(0, slices[4].Destination.Height);
    }

    [Theory]
    [InlineData(59, 100, 62, 30)] // too narrow
    [InlineData(100, 59, 62, 30)] // too short
    [InlineData(200, 100, 60, 30)] // tile has no center
    [InlineData(200, 100, 62, 0)] // no border
    public void Compute_RejectsInvalidSizes(int width, int height, int tileSize, int border)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => NineSlice.Compute(width, height, tileSize, border));
    }
}
