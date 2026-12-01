using ScratchGround;

namespace ScratchGround.Tests;

public class HitTestingTests
{
    private static readonly PixelRect Box = new(10, 20, 100, 50);

    [Theory]
    [InlineData(10, 20, true)] // top-left corner is inside
    [InlineData(109, 69, true)] // last pixel is inside
    [InlineData(110, 40, false)] // right edge is outside
    [InlineData(50, 70, false)] // bottom edge is outside
    [InlineData(9, 40, false)]
    [InlineData(50, 19, false)]
    public void Contains_IncludesLeftTopAndExcludesRightBottom(int x, int y, bool expected)
    {
        Assert.Equal(expected, HitTesting.Contains(Box, x, y));
    }

    [Fact]
    public void Contains_WorksOnNegativeCoordinates()
    {
        var rect = new PixelRect(-200, -100, 150, 80);

        Assert.True(HitTesting.Contains(rect, -200, -100));
        Assert.True(HitTesting.Contains(rect, -51, -21));
        Assert.False(HitTesting.Contains(rect, -50, -50));
        Assert.False(HitTesting.Contains(rect, 0, 0));
    }

    [Fact]
    public void Test_ReturnsTheTopmostTarget()
    {
        HitTarget[] targets =
        [
            new(2, new PixelRect(0, 0, 100, 100)),
            new(1, new PixelRect(50, 50, 100, 100)),
            new(0, new PixelRect(0, 0, 500, 500))
        ];

        Assert.Equal(2, HitTesting.Test(targets, 60, 60)); // overlap of 2 and 1: 2 is on top
        Assert.Equal(1, HitTesting.Test(targets, 120, 120)); // only 1 and 0 here
        Assert.Equal(0, HitTesting.Test(targets, 300, 300));
    }

    [Fact]
    public void Test_ReturnsNullWhenNothingContainsThePoint()
    {
        HitTarget[] targets = [new(0, new PixelRect(10, 10, 20, 20))];

        Assert.Null(HitTesting.Test(targets, 5, 5));
        Assert.Null(HitTesting.Test([], 5, 5));
    }

    [Fact]
    public void ScaledAboutCenter_AtOneIsUnchanged()
    {
        Assert.Equal(Box, HitTesting.ScaledAboutCenter(Box, 1, 1));
    }

    [Fact]
    public void ScaledAboutCenter_GrowsEvenlyAroundTheCenter()
    {
        // Center is (125, 120); doubled, the rectangle is 100 x 80.
        Assert.Equal(
            new PixelRect(75, 80, 100, 80),
            HitTesting.ScaledAboutCenter(new PixelRect(100, 100, 50, 40), 2, 2));
    }

    [Fact]
    public void ScaledAboutCenter_SquishScalesAxesIndependently()
    {
        // Center is (120, 120); 1.5 wide, 0.5 tall.
        Assert.Equal(
            new PixelRect(90, 110, 60, 20),
            HitTesting.ScaledAboutCenter(new PixelRect(100, 100, 40, 40), 1.5f, 0.5f));
    }

    [Fact]
    public void ScaledAboutCenter_KeepsTheCenterOnNegativeCoordinates()
    {
        var scaled = HitTesting.ScaledAboutCenter(new PixelRect(-100, -100, 40, 40), 0.5f, 0.5f);

        Assert.Equal(new PixelRect(-90, -90, 20, 20), scaled);
    }
}
