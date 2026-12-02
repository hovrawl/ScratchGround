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
internal sealed unsafe class TextService : ITextMeasurer, IDisposable
{
    // Larger than any box we draw, so a layout with no real constraint never wraps or trims.
    private const float Unconstrained = 100_000;
    private const int LayoutCacheCapacity = 256;

    private readonly GraphicsDevices devices;
    private readonly IDWriteFactory factory;
    private readonly string locale;
    private readonly Dictionary<TextStyle, IDWriteTextFormat> formats = [];
    private readonly LruCache<LayoutKey, CachedLayout> layouts;

    /// <summary>A laid-out piece of text and the offset of its first line's baseline from its top, in logical units.</summary>
    private sealed record CachedLayout(IDWriteTextLayout Layout, float Baseline);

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
        return MetricsOf(GetLayout(text, style, Unconstrained, Unconstrained, wrap: false, ellipsis: false));
    }

    /// <summary>
    /// Draws one unwrapped line with its top-left at (x, y) and returns its size. Uses the layout
    /// <see cref="Measure"/> measured. Call only from a draw callback.
    /// </summary>
    public TextSize DrawLine(string text, TextStyle style, float x, float y, D2D1_COLOR_F color)
    {
        CachedLayout cached = GetCached(text, style, Unconstrained, Unconstrained, wrap: false, ellipsis: false);
        Draw(cached, x, y, color);
        return MetricsOf(cached.Layout);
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
    public int HitTest(string text, TextStyle style, float x, float y)
    {
        if (text.Length == 0)
        {
            return 0;
        }

        IDWriteTextLayout layout = GetLayout(text, style, Unconstrained, Unconstrained, wrap: false, ellipsis: false);
        Windows.Win32.Foundation.BOOL trailing;
        Windows.Win32.Foundation.BOOL inside;
        DWRITE_HIT_TEST_METRICS metrics;

        layout.HitTestPoint(x, y, &trailing, &inside, &metrics);

        // The trailing half of a cluster puts the caret after it.
        return (int)metrics.textPosition + (trailing ? (int)metrics.length : 0);
    }

    /// <summary>
    /// The index of the character under a point (relative to the text's origin): the start of the cluster that
    /// was hit, unlike <see cref="HitTest"/>, which gives the nearest caret position between characters. Use
    /// this to find the word that was double-clicked. Points beyond either end give the first or last character.
    /// </summary>
    public int CharacterAt(string text, TextStyle style, float x, float y)
    {
        if (text.Length == 0)
        {
            return 0;
        }

        IDWriteTextLayout layout = GetLayout(text, style, Unconstrained, Unconstrained, wrap: false, ellipsis: false);
        Windows.Win32.Foundation.BOOL trailing;
        Windows.Win32.Foundation.BOOL inside;
        DWRITE_HIT_TEST_METRICS metrics;

        layout.HitTestPoint(x, y, &trailing, &inside, &metrics);
        return Math.Min((int)metrics.textPosition, text.Length - 1);
    }

    /// <summary>Where to draw the caret for a caret index, relative to the text's origin.</summary>
    public CaretPosition CaretAt(string text, TextStyle style, int index)
    {
        if (text.Length == 0)
        {
            return new CaretPosition(0, 0, Measure("M", style).Height);
        }

        IDWriteTextLayout layout = GetLayout(text, style, Unconstrained, Unconstrained, wrap: false, ellipsis: false);
        index = Math.Clamp(index, 0, text.Length);

        // The end of the text has no cluster of its own: use the trailing edge of the last one.
        bool atEnd = index == text.Length;
        DWRITE_HIT_TEST_METRICS metrics;

        layout.HitTestTextPosition((uint)(atEnd ? index - 1 : index), atEnd, out float x, out float y, &metrics);
        return new CaretPosition(x, y, metrics.height);
    }

    /// <summary>
    /// The rectangles covering a range of text, relative to the text's origin. A range can need several
    /// rectangles, for example where right-to-left and left-to-right text meet.
    /// </summary>
    public IReadOnlyList<TextRect> RangeRects(string text, TextStyle style, int start, int length)
    {
        start = Math.Clamp(start, 0, text.Length);
        length = Math.Clamp(length, 0, text.Length - start);

        if (length == 0)
        {
            return [];
        }

        IDWriteTextLayout layout = GetLayout(text, style, Unconstrained, Unconstrained, wrap: false, ellipsis: false);

        for (uint capacity = 8; capacity <= 512; capacity *= 4)
        {
            var buffer = new DWRITE_HIT_TEST_METRICS[capacity];
            uint actual;

            try
            {
                fixed (DWRITE_HIT_TEST_METRICS* metrics = buffer)
                {
                    layout.HitTestTextRange((uint)start, (uint)length, 0, 0, metrics, capacity, out actual);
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
                rects.Add(new TextRect(buffer[i].left, buffer[i].top, buffer[i].width, buffer[i].height));
            }

            return rects;
        }

        return [];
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
        return new TextSize(metrics.width, metrics.height);
    }

    private IDWriteTextLayout GetLayout(string text, TextStyle style, float maxWidth, float maxHeight, bool wrap, bool ellipsis)
    {
        return GetCached(text, style, maxWidth, maxHeight, wrap, ellipsis).Layout;
    }

    private CachedLayout GetCached(string text, TextStyle style, float maxWidth, float maxHeight, bool wrap, bool ellipsis)
    {
        return layouts.GetOrAdd(
            new LayoutKey(text, style, maxWidth, maxHeight, wrap, ellipsis),
            Create);
    }

    /// <summary>The offset of the first line's baseline from the top of a layout, or 0 if it cannot be read.</summary>
    private static float FirstBaseline(IDWriteTextLayout layout)
    {
        // Room for many lines: asking for fewer than the layout has fails.
        DWRITE_LINE_METRICS* lines = stackalloc DWRITE_LINE_METRICS[64];

        try
        {
            layout.GetLineMetrics(lines, 64, out uint count);
            return count > 0 ? lines[0].baseline : 0;
        }
        catch (COMException)
        {
            return 0;
        }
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

        return new CachedLayout(layout, FirstBaseline(layout));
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
