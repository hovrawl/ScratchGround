using ScratchGround;

namespace ScratchGround.Tests;

public class LruCacheTests
{
    [Fact]
    public void ACacheMissCreatesAndAHitReusesTheSameValue()
    {
        var cache = new LruCache<string, object>(4);
        int created = 0;

        object first = cache.GetOrAdd("a", _ => { created++; return new object(); });
        object second = cache.GetOrAdd("a", _ => { created++; return new object(); });

        Assert.Same(first, second);
        Assert.Equal(1, created);
        Assert.Equal(1, cache.Hits);
        Assert.Equal(1, cache.Misses);
    }

    [Fact]
    public void TheLeastRecentlyUsedEntryIsEvictedWhenFull()
    {
        var evicted = new List<int>();
        var cache = new LruCache<string, int>(2, evicted.Add);

        cache.GetOrAdd("a", _ => 1);
        cache.GetOrAdd("b", _ => 2);
        cache.GetOrAdd("a", _ => 1); // a is now the most recent
        cache.GetOrAdd("c", _ => 3); // evicts b

        Assert.Equal([2], evicted);
        Assert.Equal(2, cache.Count);
        Assert.Equal(1, cache.Evictions);

        int recreated = 0;
        cache.GetOrAdd("b", _ => { recreated++; return 20; });

        Assert.Equal(1, recreated);
    }

    [Fact]
    public void ANewestEntryIsNeverEvictedByItsOwnInsertion()
    {
        var evicted = new List<int>();
        var cache = new LruCache<string, int>(1, evicted.Add);

        cache.GetOrAdd("a", _ => 1);
        int value = cache.GetOrAdd("b", _ => 2);

        Assert.Equal(2, value);
        Assert.Equal([1], evicted);
        Assert.Equal(1, cache.GetOrAdd("b", _ => 99) - 1); // b is still cached
    }

    [Fact]
    public void ClearEvictsEverythingThroughTheCallback()
    {
        var evicted = new List<int>();
        var cache = new LruCache<string, int>(4, evicted.Add);
        cache.GetOrAdd("a", _ => 1);
        cache.GetOrAdd("b", _ => 2);

        cache.Clear();

        Assert.Equal(2, evicted.Count);
        Assert.Contains(1, evicted);
        Assert.Contains(2, evicted);
        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public void StaysWithinItsCapacityUnderManyKeys()
    {
        var cache = new LruCache<int, int>(8);

        for (int i = 0; i < 100; i++)
        {
            cache.GetOrAdd(i, key => key);
        }

        Assert.Equal(8, cache.Count);
        Assert.Equal(92, cache.Evictions);
    }
}

public class PixelSnapTests
{
    [Theory]
    [InlineData(10.3333f, 1.5f)]
    [InlineData(21.6667f, 1.5f)]
    [InlineData(18.25f, 1.25f)]
    [InlineData(7.1f, 2f)]
    [InlineData(0f, 1.5f)]
    public void TheResultIsOnAWholeDevicePixel(float logical, float pixelsPerLogical)
    {
        float snapped = PixelSnap.Align(logical, pixelsPerLogical);
        float pixels = snapped * pixelsPerLogical;

        Assert.Equal(MathF.Round(pixels), pixels, 1e-3f);
    }

    [Theory]
    [InlineData(10.3333f)]
    [InlineData(10.6667f)]
    [InlineData(21.0f)]
    public void TinyErrorsAfterSnappingNeverChangeTheRoundedPixel(float logical)
    {
        const float scale = 1.5f;
        float snapped = PixelSnap.Align(logical, scale);
        float expected = MathF.Round(snapped * scale);

        // The small differences a transform adds must not move the result off its pixel.
        foreach (float error in new[] { -1e-4f, -1e-5f, 0f, 1e-5f, 1e-4f })
        {
            Assert.Equal(expected, MathF.Round((snapped + error) * scale));
        }
    }

    [Fact]
    public void AHalfPixelPositionIsResolvedOnceNotLeftToFloatingPointNoise()
    {
        // 10.25 logical is exactly 20.5 pixels at 200%: the case that could flip between redraws. It is resolved
        // to the pixel above, and nearby values that float noise might produce land on the same pixel.
        float snapped = PixelSnap.Align(10.25f, 2f);

        Assert.Equal(21, MathF.Round(snapped * 2f));
        Assert.Equal(snapped, PixelSnap.Align(10.2501f, 2f), 1e-5f);
    }

    [Theory]
    [InlineData(10.0f, 19.0f)] // an odd whole-DIP baseline: 28.5 pixels at 150%, an exact tie
    [InlineData(10.5f, 19.0f)]
    [InlineData(13.37f, 15.1f)]
    [InlineData(0.0f, 17.0f)]
    public void TheBaselineEndsUpOnAWholePixel(float origin, float baseline)
    {
        const float scale = 1.5f;

        float drawn = PixelSnap.AlignBaseline(origin, baseline, scale);
        float baselinePixels = (drawn + baseline) * scale;

        Assert.Equal(MathF.Round(baselinePixels), baselinePixels, 1e-3f);
    }

    [Fact]
    public void AlignedBaselinesAreNotMovedByTinyTranslationErrors()
    {
        const float scale = 1.5f;
        const float baseline = 19.0f; // 28.5 pixels: the case origin-only snapping left ambiguous
        float drawn = PixelSnap.AlignBaseline(10.0f, baseline, scale);
        float expected = MathF.Round((drawn + baseline) * scale);

        foreach (float error in new[] { -1e-4f, -1e-5f, 0f, 1e-5f, 1e-4f })
        {
            Assert.Equal(expected, MathF.Round((drawn + baseline + error) * scale));
        }
    }

    [Fact]
    public void AlignBaselineWithAZeroBaselineMatchesAlign()
    {
        Assert.Equal(PixelSnap.Align(7.7f, 1.5f), PixelSnap.AlignBaseline(7.7f, 0, 1.5f), 1e-5f);
    }

    [Fact]
    public void SnappingTwiceChangesNothing()
    {
        float once = PixelSnap.Align(13.7f, 1.5f);

        Assert.Equal(once, PixelSnap.Align(once, 1.5f), 1e-5f);
    }

    [Fact]
    public void NegativePositionsRoundSymmetrically()
    {
        Assert.Equal(-PixelSnap.Align(6.4f, 1.5f), PixelSnap.Align(-6.4f, 1.5f), 1e-5f);
    }

    [Fact]
    public void ANonPositiveScaleLeavesThePositionAlone()
    {
        Assert.Equal(5.3f, PixelSnap.Align(5.3f, 0f));
    }
}

public class ButtonMetricsTests
{
    /// <summary>A measurer with no renderer: every character is half the font size wide.</summary>
    private sealed class FakeMeasurer : ITextMeasurer
    {
        public TextSize Measure(string text, TextStyle style)
        {
            return new TextSize(text.Length * style.Size / 2, style.Size * 1.2f);
        }
    }

    private static readonly TextStyle Label = new("Segoe UI", 14);

    [Fact]
    public void WidthIsTheLabelPlusPaddingOnBothSidesRoundedUp()
    {
        Assert.Equal(60, ButtonMetrics.Width(20, 20, 10));
        Assert.Equal(61, ButtonMetrics.Width(20.2, 20, 10));
    }

    [Fact]
    public void ShortLabelsGetTheMinimumWidth()
    {
        Assert.Equal(96, ButtonMetrics.Width(10, 20, 96));
    }

    [Fact]
    public void LongerTextMakesAWiderButton()
    {
        ITextMeasurer measurer = new FakeMeasurer();

        double shortWidth = ButtonMetrics.Width(measurer.Measure("Add", Label).Width, 20, 60);
        double longWidth = ButtonMetrics.Width(measurer.Measure("Add another item", Label).Width, 20, 60);

        Assert.True(longWidth > shortWidth);
    }

    [Fact]
    public void ADockButtonSizedFromTextStillFitsTheHeader()
    {
        ITextMeasurer measurer = new FakeMeasurer();
        double width = ButtonMetrics.Width(measurer.Measure("Add item", Label).Width, 20, 96);

        foreach (uint dpi in new uint[] { 96, 144, 192 })
        {
            PixelRect header = DockContentLayout.Header(1280, dpi);
            PixelRect button = DockContentLayout.Button(1280, dpi, width);

            Assert.True(button.X >= header.X);
            Assert.True(button.Right <= header.Right);
            Assert.Equal(Placement.ToPhysical(width, dpi), button.Width);
        }
    }
}
