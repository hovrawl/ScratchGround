using ScratchGround;

namespace ScratchGround.Tests;

public class TextNavigationTests
{
    [Theory]
    [InlineData(0, true, 30)]
    [InlineData(20, true, 55)]
    [InlineData(40, false, 30)]
    [InlineData(20, false, 10)]
    public void AdjacentRowUsesItsOwnHeight(float top, bool down, float expected)
    {
        Assert.Equal(expected, TextNavigation.AdjacentRowY(top, down, [0, 20, 40], [20, 20, 30]));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(40, true)]
    public void FirstAndLastRowHaveNoNeighborBeyondTheDocument(float top, bool down)
    {
        Assert.Null(TextNavigation.AdjacentRowY(top, down, [0, 20, 40], [20, 20, 30]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EmptyAndSingleRowHaveNoNeighbor(bool down)
    {
        Assert.Null(TextNavigation.AdjacentRowY(0, down, [], []));
        Assert.Null(TextNavigation.AdjacentRowY(0, down, [0], [20]));
    }

    [Fact]
    public void EmptyParagraphRowStillCountsAsARow()
    {
        Assert.Equal(30f, TextNavigation.AdjacentRowY(0, true, [0, 20, 40], [20, 20, 20]));
        Assert.Equal(50f, TextNavigation.AdjacentRowY(20, true, [0, 20, 40], [20, 20, 20]));
    }

    [Fact]
    public void UnequalLineMetricsAreRejected()
    {
        Assert.Throws<ArgumentException>(() => TextNavigation.AdjacentRowY(0, true, [0], []));
    }
}
