namespace ScratchGround.Tests;

public sealed class TextRunsTests
{
    private static readonly DrawColor Red = new(1, 0, 0);

    [Fact]
    public void EqualRunsAreEqualAndHashAlike()
    {
        TextRuns a = TextRuns.Create(10, [new TextRun(0, 3, Red), new TextRun(5, 2, Weight: 700)])!;
        TextRuns b = TextRuns.Create(10, [new TextRun(0, 3, Red), new TextRun(5, 2, Weight: 700)])!;
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, TextRuns.Create(10, [new TextRun(0, 3, Red)]));

        // Text elements and draw commands with equal runs compare equal, so frame diffs stay stable.
        var style = new TextStyle("Segoe UI", 12);
        Assert.Equal(new ElementText("hello text", style, Red, Runs: a), new ElementText("hello text", style, Red, Runs: b));
    }

    [Fact]
    public void OnlyWeightStyleAndLinesAffectLayout()
    {
        Assert.False(TextRuns.Create(4, [new TextRun(0, 4, Red, Background: Red)])!.AffectsLayout);
        Assert.True(TextRuns.Create(4, [new TextRun(0, 4, Italic: true)])!.AffectsLayout);
        Assert.True(TextRuns.Create(4, [new TextRun(0, 4, Weight: 700)])!.AffectsLayout);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-1, 2)]
    [InlineData(3, 2)]
    public void RejectsRunsOutsideTheText(int start, int length) =>
        Assert.Throws<ArgumentException>(() => TextRuns.Create(4, [new TextRun(start, length)]));

    [Fact]
    public void RejectsOverlappingOrUnsortedRunsAndBadWeights()
    {
        Assert.Throws<ArgumentException>(() => TextRuns.Create(10, [new TextRun(0, 4), new TextRun(3, 2)]));
        Assert.Throws<ArgumentException>(() => TextRuns.Create(10, [new TextRun(5, 1), new TextRun(0, 1)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => TextRuns.Create(10, [new TextRun(0, 1, Weight: 1000)]));
        Assert.Null(TextRuns.Create(10, []));
    }
}
