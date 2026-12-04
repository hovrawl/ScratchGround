using ScratchGround;

namespace ScratchGround.Tests;

public sealed class WindowsUiAnimationTimingTests
{
    [Fact]
    public void SamplesElapsedAndDeltaSecondsFromOneMonotonicTimeline()
    {
        var timing = new WindowsUiAnimationTiming();
        timing.Start(12);

        (double elapsedSeconds, double deltaSeconds) = timing.Sample(12.125);

        Assert.Equal(12.125, elapsedSeconds);
        Assert.Equal(0.125, deltaSeconds);
    }

    [Fact]
    public void RestartingAfterIdleExcludesTheIdleIntervalFromDelta()
    {
        var timing = new WindowsUiAnimationTiming();
        timing.Start(5);
        timing.Sample(5.25);

        timing.Start(900);
        (double elapsedSeconds, double deltaSeconds) = timing.Sample(900.0625);

        Assert.Equal(900.0625, elapsedSeconds);
        Assert.Equal(0.0625, deltaSeconds);
    }

    [Fact]
    public void CannotSampleBeforeTheAnimationTimerStarts()
    {
        var timing = new WindowsUiAnimationTiming();

        Assert.Throws<InvalidOperationException>(() => timing.Sample(1));
    }
}