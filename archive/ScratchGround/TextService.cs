using System.Globalization;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.DirectWrite;

namespace ScratchGround;

/// <summary>
/// Measures and draws text with DirectWrite, through the shared Direct2D context. Text formats and laid-out
/// text are cached, and measuring and drawing use the same cached layout, so a box sized from a measurement
/// fits exactly what is drawn. Everything is in logical units (DIPs); Direct2D scales to the target's DPI.
/// Used on the single UI thread only.
/// </summary>
/// <remarks>
/// Text is drawn with greyscale anti-aliasing, because the surfaces are premultiplied-alpha and ClearType
/// needs an opaque background. Not handled yet: editing, hit-testing, per-range formatting, inline objects,
/// font fallback customization, and a brush cache (a brush is created per draw call).
/// </remarks>
internal sealed unsafe class TextService : ITextLayoutMeasurer, IDisposable
{
    // Larger than any box we draw, so a layout with no real constraint never wraps or trims.
    private const float Unconstrained = TextShape.Unconstrained;
    private const int LayoutCacheCapacity = 256;

    private readonly GraphicsDevices devices;
    private readonly IDWriteFactory factory;
    private readonly string locale;
    private readonly Dictionary<TextStyle, IDWriteTextFormat> formats = [];
    private readonly LruCache<LayoutKey, CachedLayout> layouts;

    /// <summary>A laid-out piece of text and the offset of its first line's baseline from its top, in logical units.</summary>
    private sealed record CachedLayout(
        IDWriteTextLayout Layout,
        float Baseline,
        float[] LineTops,
        float[] LineHeights);

    /// <summary>What a laid-out piece of text depends on. Equal keys share one native layout.</summary>
    private readonly record struct LayoutKey(
        string Text,
        TextStyle Style,
        float MaxWidth,
        float MaxHeight,
        bool Wrap,
        bool Ellipsis);

    public TextService(GraphicsDevices devices)
    {
        this.devices = devices;
        locale = CultureInfo.CurrentUICulture.Name.Length > 0 ? CultureInfo.CurrentUICulture.Name : "en-US";
        layouts = new LruCache<LayoutKey, CachedLayout>(LayoutCacheCapacity, cached => ReleaseCom(cached.Layout));

        Guid factoryId = typeof(IDWriteFactory).GUID;
        PInvoke.DWriteCreateFactory(DWRITE_FACTORY_TYPE.DWRITE_FACTORY_TYPE_SHARED, &factoryId, out object created)
            .ThrowOnFailure();
        factory = (IDWriteFactory)created;
    }

    public void Dispose()
    {
        layouts.Clear();

        foreach (IDWriteTextFormat format in formats.Values)
        {
            ReleaseCom(format);
        }

        formats.Clear();
        ReleaseCom(factory);
    }

    /// <summary>The size of one unwrapped line, from the same layout <see cref="DrawLine"/> draws.</summary>
    public TextSize Measure(string text, TextStyle style)
    {
        return Measure(text, style, TextShape.SingleLine);
    }

    /// <summary>The size of text laid out in a shape (all of it, however many lines), from the layout that is drawn.</summary>
    public TextSize Measure(string text, TextStyle style, TextShape shape)
    {
        return MetricsOf(GetCached(text, style, shape).Layout);
    }

    /// <summary>The tallest line's height, in logical units: what a caret or a selection band spans.</summary>
    public float MaxLineHeight(string text, TextStyle style, TextShape shape)
    {
        CachedLayout cached = GetCached(text.Length == 0 ? "M" : text, style, shape);
        return cached.LineHeights.Length == 0 ? MetricsOf(cached.Layout).Height : cached.LineHeights.Max();
    }

    /// <summary>
    /// Draws one unwrapped line with its top-left at (x, y) and returns its size. Uses the layout
    /// <see cref="Measure(string, TextStyle)"/> measured. Call only from a draw callback.
    /// </summary>
    public TextSize DrawLine(string text, TextStyle style, float x, float y, D2D1_COLOR_F color)
    {
        CachedLayout cached = GetCached(text, style, TextShape.SingleLine);
        Draw(cached, x, y, color);
        return MetricsOf(cached.Layout);
    }

    /// <summary>
    /// Draws text in a shape (a single line, or wrapped to a width) with its top-left at (x, y). The caller clips
    /// to the box it wants. Call only from a draw callback.
    /// </summary>
    public void DrawText(string text, TextStyle style, TextShape shape, float x, float y, D2D1_COLOR_F color)
    {
        Draw(GetCached(text, style, shape), x, y, color);
    }

    /// <summary>
    /// Draws text inside a box and clips to it. Without <paramref name="wrap"/> it is a single line that
    /// ends in an ellipsis where it does not fit; with it, it breaks into lines and what does not fit
    /// vertically is clipped. Call only from a draw callback.
    /// </summary>
    public void DrawInBox(
        string text,
        TextStyle style,
        float x,
        float y,
        float width,
        float height,
        bool wrap,
        D2D1_COLOR_F color)
    {
        Draw(GetCached(text, style, width, height, wrap, ellipsis: !wrap), x, y, color);
    }

    /// <summary>
    /// The caret index (a UTF-16 index on a cluster boundary) nearest a point, given relative to the text's
    /// origin. Uses the layout that is drawn, so a click lands where the text appears.
    /// </summary>
    public (int Index, bool Trailing) HitTest(string text, TextStyle style, TextShape shape, float x, float y)
    {
        if (text.Length == 0)
        {
            return (0, false);
        }

        IDWriteTextLayout layout = GetCached(text, style, shape).Layout;
        Windows.Win32.Foundation.BOOL trailing;
        Windows.Win32.Foundation.BOOL inside;
        DWRITE_HIT_TEST_METRICS metrics;

        layout.HitTestPoint(x, y, &trailing, &inside, &metrics);

        // The trailing half of a cluster puts the caret after it.
        return ((int)metrics.textPosition + (trailing ? (int)metrics.length : 0), trailing);
    }

    /// <summary>
    /// The index of the character under a point (relative to the text's origin): the start of the cluster that
    /// was hit, unlike <see cref="HitTest"/>, which gives the nearest caret position between characters. Use
    /// this to find the word that was double-clicked. Points beyond either end give the first or last character.
    /// </summary>
    public int CharacterAt(string text, TextStyle style, TextShape shape, float x, float y)
    {
        if (text.Length == 0)
        {
            return 0;
        }

        IDWriteTextLayout layout = GetCached(text, style, shape).Layout;
        Windows.Win32.Foundation.BOOL trailing;
        Windows.Win32.Foundation.BOOL inside;
        DWRITE_HIT_TEST_METRICS metrics;

        layout.HitTestPoint(x, y, &trailing, &inside, &metrics);
        return Math.Min((int)metrics.textPosition, text.Length - 1);
    }

    /// <summary>
    /// Where to draw the caret for a caret index, relative to the text's origin: its x, and the top and height of
    /// the whole line it is on (not of the character beside it, whose own box follows its font and would make the
    /// caret step up and down across runs of different fonts).
    /// </summary>
    public CaretPosition CaretAt(string text, TextStyle style, TextShape shape, int index, bool trailing = false)
    {
        if (text.Length == 0)
        {
            return new CaretPosition(0, 0, MaxLineHeight(text, style, shape));
        }

        CachedLayout cached = GetCached(text, style, shape);
        index = Math.Clamp(index, 0, text.Length);

        // DirectWrite accepts the position at the text's end. Asking for it directly also puts the
        // caret on the empty final line after Enter, rather than on the trailing edge of the newline.
        DWRITE_HIT_TEST_METRICS metrics;

        // A wrap boundary has two visual positions. Retain the trailing side when a pointer or
        // vertical movement chose the end of the preceding row.
        bool useTrailing = trailing && index > 0;
        cached.Layout.HitTestTextPosition((uint)(useTrailing ? index - 1 : index), useTrailing,
            out float x, out float y, &metrics);
        (float lineTop, float lineHeight) = LineAt(cached, y + metrics.height / 2, metrics.top, metrics.height);
        return new CaretPosition(x, lineTop, lineHeight);
    }

    /// <summary>Moves to the adjacent displayed row at the desired x, including wrapped and empty rows.</summary>
    public (int Index, bool Trailing) VerticalCaretIndex(
        string text, TextStyle style, TextShape shape, int index, bool trailing, bool down, float preferredX)
    {
        CachedLayout cached = GetCached(text, style, shape);
        CaretPosition current = CaretAt(text, style, shape, index, trailing);
        float? targetY = TextNavigation.AdjacentRowY(current.Y, down, cached.LineTops, cached.LineHeights);
        return targetY is float y
            ? HitTest(text, style, shape, preferredX, y)
            : (down ? text.Length : 0, false);
    }

    /// <summary>
    /// The rectangles covering a range of text, relative to the text's origin: one per line the range touches
    /// (more where right-to-left and left-to-right text meet). Only the horizontal extent comes from the
    /// characters; the vertical extent is the whole line's, so the band does not step with the fonts of its runs.
    /// </summary>
    public IReadOnlyList<TextRect> RangeRects(string text, TextStyle style, TextShape shape, int start, int length)
    {
        start = Math.Clamp(start, 0, text.Length);
        length = Math.Clamp(length, 0, text.Length - start);

        if (length == 0)
        {
            return [];
        }

        CachedLayout cached = GetCached(text, style, shape);

        for (uint capacity = 8; capacity <= 2048; capacity *= 4)
        {
            var buffer = new DWRITE_HIT_TEST_METRICS[capacity];
            uint actual;

            try
            {
                fixed (DWRITE_HIT_TEST_METRICS* metrics = buffer)
                {
                    cached.Layout.HitTestTextRange((uint)start, (uint)length, 0, 0, metrics, capacity, out actual);
                }
            }
            catch (COMException exception) when (exception.HResult == unchecked((int)0x8007007A))
            {
                // E_NOT_SUFFICIENT_BUFFER: try again with a larger buffer.
                continue;
            }

            var rects = new List<TextRect>((int)actual);

            for (int i = 0; i < actual; i++)
            {
                DWRITE_HIT_TEST_METRICS box = buffer[i];
                (float lineTop, float lineHeight) = LineAt(cached, box.top + box.height / 2, box.top, box.height);
                rects.Add(new TextRect(box.left, lineTop, box.width, lineHeight));
            }

            return rects;
        }

        return [];
    }

    /// <summary>
    /// The top and height of the line containing a y position, from the layout's line metrics. If the line
    /// information is unavailable the given fallback box is used.
    /// </summary>
    private static (float Top, float Height) LineAt(CachedLayout cached, float y, float fallbackTop, float fallbackHeight)
    {
        float[] tops = cached.LineTops;

        if (tops.Length == 0)
        {
            return (fallbackTop, fallbackHeight);
        }

        for (int i = tops.Length - 1; i >= 0; i--)
        {
            if (y >= tops[i])
            {
                return (tops[i], cached.LineHeights[i]);
            }
        }

        return (tops[0], cached.LineHeights[0]);
    }

    /// <summary>A one-line summary of how well the layout cache is working.</summary>
    public string CacheReport()
    {
        return $"text layout cache: {layouts.Count} layouts, {layouts.Hits} hits, {layouts.Misses} misses, {layouts.Evictions} evictions.";
    }

    private void Draw(CachedLayout cached, float x, float y, D2D1_COLOR_F color)
    {
        IDWriteTextLayout layout = cached.Layout;
        ID2D1DeviceContext context = devices.Context;
        context.SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE.D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);

        // Put the text on whole device pixels (the context's DPI was set for this draw). Direct2D snaps the
        // baseline vertically, and from a half-pixel position a tiny float difference in a partial redraw's
        // translation can flip the row, moving the text by one pixel between redraws. So the baseline, not just
        // the origin, is aligned.
        context.GetDpi(out float dpiX, out float dpiY);
        x = PixelSnap.Align(x, dpiX / Placement.BaseDpi);
        y = PixelSnap.AlignBaseline(y, cached.Baseline, dpiY / Placement.BaseDpi);
        context.CreateSolidColorBrush(&color, null, out ID2D1SolidColorBrush brush);

        try
        {
            // CLIP clips to the layout's box; ENABLE_COLOR_FONT draws color glyphs such as emoji. NO_SNAP stops
            // Direct2D from snapping the text vertically itself: the baseline was already put on a whole device
            // pixel above, and successive partial updates of a composition surface get texture offsets one
            // pixel apart (0,0 then 1,1), so the translation is exactly integral only on every other update
            // (0.6666667 logical units times 1.5 is 1.0000001 pixels). Snapping the text differently for the
            // two translations moved it by a row between redraws.
            context.DrawTextLayout(
                new D2D_POINT_2F { x = x, y = y },
                layout,
                brush,
                D2D1_DRAW_TEXT_OPTIONS.D2D1_DRAW_TEXT_OPTIONS_CLIP
                | D2D1_DRAW_TEXT_OPTIONS.D2D1_DRAW_TEXT_OPTIONS_ENABLE_COLOR_FONT
                | D2D1_DRAW_TEXT_OPTIONS.D2D1_DRAW_TEXT_OPTIONS_NO_SNAP);
        }
        finally
        {
            ReleaseCom(brush);
        }
    }

    private static TextSize MetricsOf(IDWriteTextLayout layout)
    {
        DWRITE_TEXT_METRICS metrics;
        layout.GetMetrics(&metrics);
        // Editing needs the full advance, including spaces after the last visible character, so the
                // horizontal scroll range can keep an end-of-line caret visible.
                return new TextSize(metrics.widthIncludingTrailingWhitespace, metrics.height);
    }

    private CachedLayout GetCached(string text, TextStyle style, TextShape shape)
    {
        return GetCached(text, style, shape.MaxWidth, Unconstrained, shape.Wrap, ellipsis: false);
    }

    private CachedLayout GetCached(string text, TextStyle style, float maxWidth, float maxHeight, bool wrap, bool ellipsis)
    {
        return layouts.GetOrAdd(
            new LayoutKey(text, style, maxWidth, maxHeight, wrap, ellipsis),
            Create);
    }

    /// <summary>
    /// Reads the layout's line metrics: the first line's baseline, and every line's top and height (lines are
    /// stacked, so a line's top is the sum of the heights above it). If the metrics are unavailable,
    /// the baseline is 0 and the line arrays are empty (callers then fall back).
    /// </summary>
    private static (float Baseline, float[] Tops, float[] Heights) ReadLines(IDWriteTextLayout layout)
    {
        DWRITE_TEXT_METRICS metrics;
        layout.GetMetrics(&metrics);
        uint capacity = Math.Max(1u, metrics.lineCount);
        DWRITE_LINE_METRICS[] lines = new DWRITE_LINE_METRICS[capacity];
        uint count;

        try
        {
            fixed (DWRITE_LINE_METRICS* buffer = lines)
            {
                layout.GetLineMetrics(buffer, capacity, out count);
            }
        }
        catch (COMException)
        {
            return (0, [], []);
        }

        if (count == 0)
        {
            return (0, [], []);
        }

        var tops = new float[count];
        var heights = new float[count];
        float top = 0;

        for (int i = 0; i < count; i++)
        {
            tops[i] = top;
            heights[i] = lines[i].height;
            top += lines[i].height;
        }

        return (lines[0].baseline, tops, heights);
    }

    private CachedLayout Create(LayoutKey key)
    {
        IDWriteTextFormat format = GetFormat(key.Style);
        IDWriteTextLayout layout;

        fixed (char* text = key.Text)
        {
            factory.CreateTextLayout(text, (uint)key.Text.Length, format, key.MaxWidth, key.MaxHeight, out layout);
        }

        try
        {
            layout.SetWordWrapping(key.Wrap
                ? DWRITE_WORD_WRAPPING.DWRITE_WORD_WRAPPING_WRAP
                : DWRITE_WORD_WRAPPING.DWRITE_WORD_WRAPPING_NO_WRAP);

            if (key.Ellipsis)
            {
                var trimming = new DWRITE_TRIMMING
                {
                    granularity = DWRITE_TRIMMING_GRANULARITY.DWRITE_TRIMMING_GRANULARITY_CHARACTER
                };

                factory.CreateEllipsisTrimmingSign(format, out IDWriteInlineObject sign);

                try
                {
                    // The layout keeps its own reference to the sign.
                    layout.SetTrimming(&trimming, sign);
                }
                finally
                {
                    ReleaseCom(sign);
                }
            }
        }
        catch
        {
            ReleaseCom(layout);
            throw;
        }

        (float baseline, float[] tops, float[] heights) = ReadLines(layout);
        return new CachedLayout(layout, baseline, tops, heights);
    }

    private IDWriteTextFormat GetFormat(TextStyle style)
    {
        if (formats.TryGetValue(style, out IDWriteTextFormat? cached))
        {
            return cached;
        }

        IDWriteTextFormat format;

        fixed (char* family = style.Family)
        fixed (char* localeName = locale)
        {
            factory.CreateTextFormat(
                family,
                null,
                (DWRITE_FONT_WEIGHT)style.Weight,
                DWRITE_FONT_STYLE.DWRITE_FONT_STYLE_NORMAL,
                DWRITE_FONT_STRETCH.DWRITE_FONT_STRETCH_NORMAL,
                style.Size,
                localeName,
                out format);
        }

        formats[style] = format;
        return format;
    }

    private static void ReleaseCom(object? comObject)
    {
        if (comObject is not null)
        {
            Marshal.FinalReleaseComObject(comObject);
        }
    }
}
