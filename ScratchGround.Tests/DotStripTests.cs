using ScratchGround;

namespace ScratchGround.Tests;

public class DotStripTests
{
    private const float Size = 14;
    private const float Gap = 6;
    private const float Padding = 24;
    private const float Tolerance = 1e-3f;

    private static DotStrip NewStrip(int maxDots = 24) => new(Size, Gap, Padding, maxDots);

    private static void AssertRect(DotRect expected, DotRect actual)
    {
        Assert.Equal(expected.Left, actual.Left, Tolerance);
        Assert.Equal(expected.Right, actual.Right, Tolerance);
        Assert.Equal(expected.Height, actual.Height, Tolerance);
    }

    [Fact]
    public void SlotsAreEvenlySpacedFromThePadding()
    {
        DotStrip strip = NewStrip();

        AssertRect(new DotRect(24, 38, 14), strip.Slot(0));
        AssertRect(new DotRect(44, 58, 14), strip.Slot(1));
        AssertRect(new DotRect(64, 78, 14), strip.Slot(2));
    }

    [Fact]
    public void ADotRestsAtItsSlotOnceItsAnimationEnds()
    {
        DotStrip strip = NewStrip();
        strip.TryAdd(0);
        strip.TryAdd(0);

        AssertRect(strip.Slot(0), strip.Rect(0, DotStrip.DurationSeconds));
        AssertRect(strip.Slot(1), strip.Rect(1, DotStrip.DurationSeconds + 3));
    }

    [Fact]
    public void TheFirstDotPopsInFromNothingAndOvershootsBeforeSettling()
    {
        DotStrip strip = NewStrip();
        strip.TryAdd(10);

        Assert.Equal(0, strip.Rect(0, 10).Width, Tolerance);
        Assert.Equal(0, strip.Rect(0, 10).Height, Tolerance);

        float widest = Enumerable.Range(0, 101)
            .Max(i => strip.Rect(0, 10 + i / 100.0 * DotStrip.DurationSeconds).Width);

        Assert.True(widest > Size * 1.05f);
    }

    [Fact]
    public void PopInStaysCenteredOnTheSlot()
    {
        DotStrip strip = NewStrip();
        strip.TryAdd(0);
        float center = (strip.Slot(0).Left + strip.Slot(0).Right) / 2;

        for (int i = 0; i <= 20; i++)
        {
            DotRect rect = strip.Rect(0, i / 20.0 * DotStrip.DurationSeconds);

            Assert.Equal(center, (rect.Left + rect.Right) / 2, Tolerance);
        }
    }

    [Fact]
    public void ANewDotStartsExactlyOnThePreviousDot()
    {
        DotStrip strip = NewStrip();
        strip.TryAdd(-10); // the first dot has long settled
        strip.TryAdd(5);

        AssertRect(strip.Slot(0), strip.Rect(1, 5));
    }

    [Fact]
    public void ADividingDotNeverGetsNarrowerThanADot()
    {
        DotStrip strip = NewStrip();
        strip.TryAdd(-10);
        strip.TryAdd(0);

        for (int i = 0; i <= 200; i++)
        {
            DotRect rect = strip.Rect(1, i / 200.0 * DotStrip.DurationSeconds);

            Assert.True(rect.Width >= Size - Tolerance, $"step {i}: width {rect.Width}");
            Assert.True(rect.Left <= rect.Right);
        }
    }

    [Fact]
    public void ADividingDotStretchesOutOfThePreviousOneBeforeSeparating()
    {
        DotStrip strip = NewStrip();
        strip.TryAdd(-10);
        strip.TryAdd(0);
        DotRect previous = strip.Slot(0);
        float widest = 0;
        bool overlappedMidway = false;

        for (int i = 0; i <= 200; i++)
        {
            DotRect rect = strip.Rect(1, i / 200.0 * DotStrip.DurationSeconds);
            widest = Math.Max(widest, rect.Width);

            if (i is > 20 and < 100 && rect.Left < previous.Right)
            {
                overlappedMidway = true; // still joined to the previous dot while stretching
            }
        }

        Assert.True(widest > Size * 1.3f, $"widest {widest}");
        Assert.True(overlappedMidway);
    }

    [Fact]
    public void TheRightEdgeNeverMovesBackwardAndTheLeftEdgeNeverMovesBackward()
    {
        DotStrip strip = NewStrip();
        strip.TryAdd(-10);
        strip.TryAdd(0);
        float previousLeft = float.MinValue;
        float previousRight = float.MinValue;

        for (int i = 0; i <= 200; i++)
        {
            DotRect rect = strip.Rect(1, i / 200.0 * DotStrip.DurationSeconds);

            Assert.True(rect.Right >= previousRight - Tolerance);
            Assert.True(rect.Left >= previousLeft - Tolerance);
            previousLeft = rect.Left;
            previousRight = rect.Right;
        }
    }

    [Fact]
    public void TheNeckPinchesTheHeightButNeverBelowSevenTenths()
    {
        DotStrip strip = NewStrip();
        strip.TryAdd(-10);
        strip.TryAdd(0);
        float lowest = float.MaxValue;

        for (int i = 0; i <= 200; i++)
        {
            float height = strip.Rect(1, i / 200.0 * DotStrip.DurationSeconds).Height;
            lowest = Math.Min(lowest, height);

            Assert.InRange(height, Size * 0.7f - Tolerance, Size + Tolerance);
        }

        Assert.True(lowest < Size * 0.8f);
    }

    [Fact]
    public void DotsAddedInQuickSuccessionBudFromWhereThePreviousDotIsNow()
    {
        DotStrip strip = NewStrip();
        strip.TryAdd(0);
        strip.TryAdd(0.1);

        // At the instant the second dot is added, it coincides with the first dot's live shape.
        AssertRect(strip.Rect(0, 0.1), strip.Rect(1, 0.1));
    }

    [Fact]
    public void IsAnimatingOnlyWhileADotIsStillMoving()
    {
        DotStrip strip = NewStrip();

        Assert.False(strip.IsAnimating(0));

        strip.TryAdd(1);

        Assert.True(strip.IsAnimating(1));
        Assert.True(strip.IsAnimating(1 + DotStrip.DurationSeconds - 0.01));
        Assert.False(strip.IsAnimating(1 + DotStrip.DurationSeconds + 0.001));
    }

    [Fact]
    public void SettleAllFinishesEverything()
    {
        DotStrip strip = NewStrip();
        strip.TryAdd(0);
        strip.TryAdd(0.05);

        strip.SettleAll();

        Assert.False(strip.IsAnimating(0.06));
        AssertRect(strip.Slot(1), strip.Rect(1, 0.06));
    }

    [Fact]
    public void TryAddStopsAtTheLimit()
    {
        DotStrip strip = NewStrip(maxDots: 2);

        Assert.True(strip.TryAdd(0));
        Assert.True(strip.TryAdd(0));
        Assert.False(strip.TryAdd(0));
        Assert.Equal(2, strip.Count);
    }

    [Fact]
    public void RectsReturnsOneRectPerDot()
    {
        DotStrip strip = NewStrip();
        strip.TryAdd(0);
        strip.TryAdd(0);
        strip.TryAdd(0);

        Assert.Equal(3, strip.Rects(0.1).Count);
    }
}
