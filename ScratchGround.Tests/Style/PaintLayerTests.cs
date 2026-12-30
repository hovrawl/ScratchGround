using ScratchGround.Style;

namespace ScratchGround.Tests.Style;

public sealed class PaintLayerTests
{
    private static readonly DrawColor Navy = new(0.1f, 0.12f, 0.3f);
    private static readonly DrawColor Green = new(0.3f, 0.75f, 0.25f);

    [Fact]
    public void OpaqueOverAnythingIsTheColour()
    {
        var buffer = new PaintBuffer(1, 1);
        buffer.Blend(0, 0, new DrawColor(1, 0, 0, 0.5f), 1);
        buffer.Blend(0, 0, Green, 1);
        Assert.Equal(Green, buffer.GetPremultiplied(0, 0));
    }

    [Fact]
    public void HalfOverTransparentIsPremultiplied()
    {
        var buffer = new PaintBuffer(1, 1);
        buffer.Blend(0, 0, new DrawColor(1, 0.5f, 0, 0.5f), 1);
        Assert.Equal(new DrawColor(0.5f, 0.25f, 0, 0.5f), buffer.GetPremultiplied(0, 0));
        buffer.Blend(0, 0, new DrawColor(0, 0, 1, 1), 0.5f); // half coverage counts as half alpha
        Assert.Equal(new DrawColor(0.25f, 0.125f, 0.5f, 0.75f), buffer.GetPremultiplied(0, 0));
    }

    [Fact]
    public void EdgesAntialiasOverAboutOnePixel()
    {
        // A box from x = 10.25 to 40.25: its edges fall a quarter of the way into a pixel.
        var buffer = new PaintBuffer(50, 20);
        PaintLayers.Fill(buffer, new ShapeField(new StyleShape(StyleShapeKind.RoundedBox), 10.25f, 2, 30, 16), Green);
        byte[] row = Row(buffer.ToPremultipliedBgra(), buffer.Width, 10);
        int partial = 0;
        for (int x = 0; x < buffer.Width; x++)
        {
            if (x <= 8 || x >= 42)
            {
                Assert.Equal(0, row[x]);
            }
            else if (x >= 12 && x <= 38)
            {
                Assert.Equal(255, row[x]);
            }
            else if (row[x] is > 0 and < 255)
            {
                partial++;
            }
        }

        // At most two partly covered pixels on each side: the step is about one pixel wide.
        Assert.InRange(partial, 2, 4);
        // The pixel the edge crosses (centre at 10.5, a quarter pixel inside) is mostly covered.
        Assert.InRange(row[10], 128, 254);
    }

    [Fact]
    public void OutlineIsABandOfTheField()
    {
        var buffer = new PaintBuffer(60, 40);
        var field = new ShapeField(new StyleShape(StyleShapeKind.RoundedBox, Radius: 8), 5, 5, 50, 30);
        PaintLayers.Outline(buffer, field, 4, Navy);
        byte[] row = Row(buffer.ToPremultipliedBgra(), buffer.Width, 20);
        Assert.Equal(0, row[2]);     // outside
        Assert.Equal(255, row[6]);   // inside the band, 1.5 pixels in from the edge
        Assert.Equal(255, row[7]);
        Assert.Equal(0, row[11]);    // past the band, 6.5 pixels in
        Assert.Equal(0, row[30]);    // the middle is empty
    }

    [Fact]
    public void ShadowFallsByItsOffset()
    {
        var buffer = new PaintBuffer(40, 40);
        var field = new ShapeField(new StyleShape(StyleShapeKind.RoundedBox), 10, 10, 20, 20);
        PaintLayers.Shadow(buffer, field, 0, 6, 1, new DrawColor(0, 0, 0, 1));
        byte[] bytes = buffer.ToPremultipliedBgra();
        Assert.Equal(0, Alpha(bytes, 40, 20, 12));    // above the moved shape
        Assert.Equal(255, Alpha(bytes, 40, 20, 34));  // inside the moved shape, past the original's bottom
    }

    [Fact]
    public void DotsGrowTowardsTheFadeEnd()
    {
        var buffer = new PaintBuffer(80, 60);
        var field = new ShapeField(new StyleShape(StyleShapeKind.RoundedBox), 0, 0, 80, 60);
        PaintLayers.Dots(buffer, field, new DotGrid(8, 3.5f, 45, 0, 60), new DrawColor(1, 1, 1, 1));
        byte[] bytes = buffer.ToPremultipliedBgra();
        Assert.True(InkInRows(bytes, 80, 0, 10) < InkInRows(bytes, 80, 50, 60) / 4);
    }

    [Fact]
    public void SameInputsGiveIdenticalBytes()
    {
        Assert.Equal(PaintSampleButton(), PaintSampleButton());
    }

    [Fact]
    public void OutputSatisfiesThePixelImageRule()
    {
        byte[] bytes = PaintSampleButton();
        for (int i = 0; i < bytes.Length; i += 4)
        {
            Assert.True(bytes[i] <= bytes[i + 3] && bytes[i + 1] <= bytes[i + 3] && bytes[i + 2] <= bytes[i + 3]);
        }

        var image = new PixelImage(160, 72, bytes); // the constructor checks every pixel too
        Assert.Equal(160 * 72 * 4, image.Pixels.Length);
    }

    [Fact]
    public void PixelOutsideThePictureThrows()
    {
        var buffer = new PaintBuffer(4, 4);
        Assert.Throws<ArgumentOutOfRangeException>(() => buffer.Blend(4, 0, Green, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PaintBuffer(0, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PaintLayers.Dots(buffer, new ShapeField(default, 0, 0, 4, 4), new DotGrid(0, 1, 0, 0, 4), Green));
    }

    internal static byte[] PaintSampleButton()
    {
        var buffer = new PaintBuffer(160, 72);
        ButtonSteps.Paint(buffer, ButtonSteps.Count - 1);
        return buffer.ToPremultipliedBgra();
    }

    private static byte[] Row(byte[] bgra, int width, int y)
    {
        var alpha = new byte[width];
        for (int x = 0; x < width; x++)
        {
            alpha[x] = bgra[(y * width + x) * 4 + 3];
        }

        return alpha;
    }

    private static byte Alpha(byte[] bgra, int width, int x, int y) => bgra[(y * width + x) * 4 + 3];

    private static long InkInRows(byte[] bgra, int width, int from, int to)
    {
        long sum = 0;
        for (int i = from * width * 4; i < to * width * 4; i += 4)
        {
            sum += bgra[i + 3];
        }

        return sum;
    }
}
