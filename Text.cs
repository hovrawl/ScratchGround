namespace ScratchGround;

/// <summary>A font family, size in logical units (DIPs), and weight (400 regular, 700 bold).</summary>
public readonly record struct TextStyle(string Family, float Size, int Weight = 400);

/// <summary>The size of laid-out text, in logical units.</summary>
public readonly record struct TextSize(float Width, float Height);

/// <summary>
/// How a piece of text is laid out: on a single line of any length, or wrapped to a width. Hit-testing, the
/// caret, and selection rectangles all depend on it, so they must use the shape that is drawn.
/// </summary>
public readonly record struct TextShape(float MaxWidth, bool Wrap)
{
    /// <summary>Larger than any box we draw, so a layout with no real constraint never wraps or trims.</summary>
    public const float Unconstrained = 100_000;

    public static TextShape SingleLine => new(Unconstrained, false);

    public static TextShape WrappedTo(float width) => new(width, true);
}

/// <summary>Where a caret is drawn in laid-out text: its x and top y relative to the text's origin, and its height.</summary>
public readonly record struct CaretPosition(float X, float Y, float Height);

/// <summary>A rectangle in laid-out text, relative to the text's origin, in logical units.</summary>
public readonly record struct TextRect(float Left, float Top, float Width, float Height);

/// <summary>
/// Measures text without knowing how it is drawn, so layout code does not depend on a renderer. The
/// implementation must measure with the same shaping and fonts that drawing uses, or boxes sized from
/// the measurement will not fit what is drawn. Measurement is of a single unwrapped line.
/// </summary>
public interface ITextMeasurer
{
    TextSize Measure(string text, TextStyle style);
}

/// <summary>Measures whole shaped text at a specified width using the same wrapping rules as drawing.</summary>
public interface ITextLayoutMeasurer : ITextMeasurer
{
    TextSize Measure(string text, TextStyle style, TextShape shape);
}

/// <summary>
/// A fixed-size cache that discards the least recently used entry when full, calling
/// <paramref name="onEvict"/> for it (for example to release a native resource). Counts hits, misses,
/// and evictions so the benefit of caching can be reported.
/// </summary>
public sealed class LruCache<TKey, TValue>(int capacity, Action<TValue>? onEvict = null)
    where TKey : notnull
{
    private readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value)>> map = [];
    private readonly LinkedList<(TKey Key, TValue Value)> order = new();

    public int Count => map.Count;

    public int Hits { get; private set; }

    public int Misses { get; private set; }

    public int Evictions { get; private set; }

    /// <summary>Returns the cached value, marking it most recently used, or creates and caches it.</summary>
    public TValue GetOrAdd(TKey key, Func<TKey, TValue> create)
    {
        if (map.TryGetValue(key, out LinkedListNode<(TKey Key, TValue Value)>? node))
        {
            Hits++;
            order.Remove(node);
            order.AddFirst(node);
            return node.Value.Value;
        }

        Misses++;
        TValue value = create(key);
        map[key] = order.AddFirst((key, value));

        while (map.Count > capacity)
        {
            LinkedListNode<(TKey Key, TValue Value)> oldest = order.Last!;
            order.RemoveLast();
            map.Remove(oldest.Value.Key);
            Evictions++;
            onEvict?.Invoke(oldest.Value.Value);
        }

        return value;
    }

    /// <summary>Removes everything, calling the eviction callback for each entry.</summary>
    public void Clear()
    {
        foreach ((TKey _, TValue value) in order)
        {
            onEvict?.Invoke(value);
        }

        order.Clear();
        map.Clear();
    }
}

/// <summary>
/// Aligns positions to whole device pixels. Direct2D snaps text vertically to whole pixels, and when a text
/// origin falls near a half pixel a tiny floating-point difference decides which way it snaps. Partial
/// redraws translate drawing by a slightly different amount each time, so the same text could land on
/// different pixel rows from one redraw to the next. A position already on a whole pixel has nothing
/// ambiguous to snap, so it renders the same every time.
/// </summary>
public static class PixelSnap
{
    /// <summary>
    /// Rounds a position in logical units to the nearest whole device pixel, returned in logical units.
    /// <paramref name="pixelsPerLogical"/> is the DPI divided by 96.
    /// </summary>
    public static float Align(float logical, float pixelsPerLogical)
    {
        if (pixelsPerLogical <= 0)
        {
            return logical;
        }

        return MathF.Round(logical * pixelsPerLogical, MidpointRounding.AwayFromZero) / pixelsPerLogical;
    }

    /// <summary>
    /// Positions text so that its <em>baseline</em> (the origin plus the first line's baseline offset) is on a
    /// whole device pixel, and returns the origin to draw at. Direct2D snaps the baseline, not the origin, and a
    /// baseline of a whole number of DIPs at a scale of 1.5 is exactly half a pixel, a tie that float noise
    /// breaks either way; aligning only the origin cannot fix that.
    /// </summary>
    public static float AlignBaseline(float originLogical, float baselineLogical, float pixelsPerLogical)
    {
        return Align(originLogical + baselineLogical, pixelsPerLogical) - baselineLogical;
    }
}

/// <summary>Pure sizing of a button from the text on it.</summary>
public static class ButtonMetrics
{
    /// <summary>
    /// The button's width in logical units: the label plus padding on both sides, rounded up to a whole
    /// unit, but never less than <paramref name="minimumWidth"/>.
    /// </summary>
    public static double Width(double labelWidth, double horizontalPadding, double minimumWidth)
    {
        return Math.Max(minimumWidth, Math.Ceiling(labelWidth + 2 * horizontalPadding));
    }
}
