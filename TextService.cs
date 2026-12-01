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
    private readonly LruCache<LayoutKey, IDWriteTextLayout> layouts;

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
        layouts = new LruCache<LayoutKey, IDWriteTextLayout>(LayoutCacheCapacity, ReleaseCom);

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
        IDWriteTextLayout layout = GetLayout(text, style, Unconstrained, Unconstrained, wrap: false, ellipsis: false);
        Draw(layout, x, y, color);
        return MetricsOf(layout);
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
        IDWriteTextLayout layout = GetLayout(text, style, width, height, wrap, ellipsis: !wrap);
        Draw(layout, x, y, color);
    }

    /// <summary>A one-line summary of how well the layout cache is working.</summary>
    public string CacheReport()
    {
        return $"text layout cache: {layouts.Count} layouts, {layouts.Hits} hits, {layouts.Misses} misses, {layouts.Evictions} evictions.";
    }

    private void Draw(IDWriteTextLayout layout, float x, float y, D2D1_COLOR_F color)
    {
        ID2D1DeviceContext context = devices.Context;
        context.SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE.D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
        context.CreateSolidColorBrush(&color, null, out ID2D1SolidColorBrush brush);

        try
        {
            // CLIP clips to the layout's box; ENABLE_COLOR_FONT draws color glyphs such as emoji.
            context.DrawTextLayout(
                new D2D_POINT_2F { x = x, y = y },
                layout,
                brush,
                D2D1_DRAW_TEXT_OPTIONS.D2D1_DRAW_TEXT_OPTIONS_CLIP
                | D2D1_DRAW_TEXT_OPTIONS.D2D1_DRAW_TEXT_OPTIONS_ENABLE_COLOR_FONT);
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
        return layouts.GetOrAdd(
            new LayoutKey(text, style, maxWidth, maxHeight, wrap, ellipsis),
            Create);
    }

    private IDWriteTextLayout Create(LayoutKey key)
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

        return layout;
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
