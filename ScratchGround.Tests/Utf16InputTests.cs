using ScratchGround;

namespace ScratchGround.Tests;

public class Utf16InputTests
{
    [Fact]
    public void ValidSurrogatePairIsEmittedTogether()
    {
        var input = new Utf16Input();

        Assert.Null(input.Push('\uD83D'));
        Assert.Equal("😀", input.Push('\uDE00'));
        Assert.Null(input.Push('\uDE00'));
    }

    [Fact]
    public void IsolatedLowSurrogatesAreIgnored()
    {
        var input = new Utf16Input();

        Assert.Null(input.Push('\uDC00'));
        Assert.Null(input.Push('\uDFFF'));
        Assert.Equal("a", input.Push('a'));
    }

    [Fact]
    public void PendingHighSurrogateIsDroppedWhenOrdinaryCharacterArrives()
    {
        var input = new Utf16Input();

        Assert.Null(input.Push('\uD83D'));
        Assert.Equal("a", input.Push('a'));
        Assert.Null(input.Push('\uDE00'));
    }

    [Fact]
    public void ResetBetweenSurrogatesDiscardsThePair()
    {
        var input = new Utf16Input();

        Assert.Null(input.Push('\uD83D'));
        input.Reset();
        Assert.Null(input.Push('\uDE00'));
        Assert.Equal("a", input.Push('a'));
        Assert.Null(input.Push('\uD83D'));
        Assert.Equal("😀", input.Push('\uDE00'));
    }

    [Fact]
    public void ResetWithoutPendingInputIsHarmless()
    {
        var input = new Utf16Input();

        input.Reset();
        input.Reset();

        Assert.Equal("a", input.Push('a'));
    }

    [Theory]
    [InlineData('a')]
    [InlineData('日')]
    [InlineData('\u0301')]
    [InlineData('\0')]
    [InlineData('\t')]
    [InlineData('\r')]
    [InlineData('\n')]
    [InlineData('\b')]
    [InlineData('\u001B')]
    [InlineData('\u007F')]
    public void OrdinaryBmpAndControlCharactersPassThrough(char value)
    {
        var input = new Utf16Input();

        Assert.Equal(value.ToString(), input.Push(value));
        Assert.Null(input.Push('\uD83D'));
        Assert.Equal(value.ToString(), input.Push(value));
        Assert.Null(input.Push('\uDE00'));
    }

    [Fact]
    public void ConsecutiveHighSurrogatesKeepOnlyTheMostRecent()
    {
        var input = new Utf16Input();

        Assert.Null(input.Push('\uD800'));
        Assert.Null(input.Push('\uD83D'));
        Assert.Null(input.Push('\uD83E'));
        Assert.Equal("\uD83E\uDD80", input.Push('\uDD80'));
        Assert.Null(input.Push('\uDD80'));
    }

    [Fact]
    public void ConsecutivePairsAreIndependent()
    {
        var input = new Utf16Input();

        Assert.Null(input.Push('\uD83D'));
        Assert.Equal("😀", input.Push('\uDE00'));
        Assert.Null(input.Push('\uD83D'));
        Assert.Equal("💻", input.Push('\uDCBB'));
    }
}
