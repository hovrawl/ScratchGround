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
