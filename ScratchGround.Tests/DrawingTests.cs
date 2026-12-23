using ScratchGround;

namespace ScratchGround.Tests;

public class DrawingTests
{
    private static readonly TextStyle Style = new("Segoe UI", 15.5f, 600);
    private static readonly DrawColor[] Colors = [new(.2f, .4f, .6f)];
    private static readonly (string Text, bool Wrap)[] Labels = [("Tile", true)];

    [Theory]
    [InlineData(-20.5f, -10.25f, 150.25f, 100.5f, 129.75f, 90.25f)]
    [InlineData(.25f, .5f, 1.5f, 2.25f, 1.75f, 2.75f)]
    [InlineData(5.5f, -2.25f, -10.25f, -3.5f, -4.75f, -5.75f)]
    public void RectEdgesPreserveSignedFractionalCoordinates(
        float x, float y, float width, float height, float right, float bottom)
    {
        DrawRect rect = new(x, y, width, height);

        Assert.Equal(x, rect.X);
        Assert.Equal(y, rect.Y);
        Assert.Equal(width, rect.Width);
        Assert.Equal(height, rect.Height);
        Assert.Equal(right, rect.Right);
        Assert.Equal(bottom, rect.Bottom);
    }

    [Fact]
    public void ColorDefaultsToOpaqueAndPreservesExplicitAlpha()
    {
        Assert.Equal(1f, new DrawColor(.2f, .4f, .6f).A);
        Assert.Equal(.25f, new DrawColor(.2f, .4f, .6f, .25f).A);
    }

}
