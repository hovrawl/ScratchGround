using System.Globalization;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.DirectWrite;

namespace ScratchGround;

internal sealed unsafe class WindowsTextService : ITextLayoutMeasurer, IDisposable
{
    private const float Unconstrained = TextShape.Unconstrained;
    private const int CacheCapacity = 256;
    private readonly IDWriteFactory factory;
    private readonly string locale;
    private readonly Dictionary<TextStyle, IDWriteTextFormat> formats = [];
    private readonly WindowsTextLayoutCache<TextLayoutKey, CachedLayout> layouts;

    private readonly record struct TextLayoutKey(
        string Text, TextStyle Style, float MaxWidth, float MaxHeight, bool Wrap, bool Ellipsis);

    private sealed record CachedLayout(IDWriteTextLayout Layout, float Baseline);

    public WindowsTextService()
    {
        locale = CultureInfo.CurrentUICulture.Name.Length > 0 ? CultureInfo.CurrentUICulture.Name : "en-US";
        layouts = new WindowsTextLayoutCache<TextLayoutKey, CachedLayout>(CacheCapacity, cached => ReleaseCom(cached.Layout));

        Guid factoryId = typeof(IDWriteFactory).GUID;
        PInvoke.DWriteCreateFactory(DWRITE_FACTORY_TYPE.DWRITE_FACTORY_TYPE_SHARED, &factoryId, out object created)
            .ThrowOnFailure();
        factory = (IDWriteFactory)created;
    }

    public TextSize Measure(string text, TextStyle style) => Measure(text, style, TextShape.SingleLine);

    public TextSize Measure(string text, TextStyle style, TextShape shape)
    {
        ArgumentNullException.ThrowIfNull(text);
        Positive(shape.MaxWidth, nameof(shape));
        return MetricsOf(GetCached(text, style, shape.MaxWidth, Unconstrained, shape.Wrap, false).Layout);
    }

    public void DrawInBox(
        ID2D1DeviceContext context, string text, TextStyle style,
        float x, float y, float width, float height, bool wrap, DrawColor color)
    {
        ArgumentNullException.ThrowIfNull(text);
        Positive(width, nameof(width));
        Positive(height, nameof(height));
        CachedLayout cached = GetCached(text, style, width, height, wrap, !wrap);
        Draw(context, cached, x, y, NativeColor(color));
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

    private CachedLayout GetCached(string text, TextStyle style, float width, float height, bool wrap, bool ellipsis)
    {
        return layouts.GetOrAdd(new TextLayoutKey(text, style, width, height, wrap, ellipsis), Create);
    }

    private CachedLayout Create(TextLayoutKey key)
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
                    layout.SetTrimming(&trimming, sign);
                }
                finally
                {
                    ReleaseCom(sign);
                }
            }

            return new CachedLayout(layout, ReadBaseline(layout));
        }
        catch
        {
            ReleaseCom(layout);
            throw;
        }
    }

    private IDWriteTextFormat GetFormat(TextStyle style)
    {
        if (formats.TryGetValue(style, out IDWriteTextFormat? cached))
        {
            return cached;
        }

        if (string.IsNullOrWhiteSpace(style.Family) || !float.IsFinite(style.Size) || style.Size <= 0 ||
            style.Weight is < 1 or > 999)
        {
            throw new ArgumentOutOfRangeException(nameof(style), "Text styles require a family, positive finite size, and weight from 1 through 999.");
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

    private static void Draw(ID2D1DeviceContext context, CachedLayout cached, float x, float y, D2D1_COLOR_F color)
    {
        context.SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE.D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
        context.GetDpi(out float dpiX, out float dpiY);
        x = Align(x, dpiX / 96f);
        y = AlignBaseline(y, cached.Baseline, dpiY / 96f);
        context.CreateSolidColorBrush(&color, null, out ID2D1SolidColorBrush brush);
        try
        {
            context.DrawTextLayout(
                new D2D_POINT_2F { x = x, y = y },
                cached.Layout,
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

    private static float ReadBaseline(IDWriteTextLayout layout)
    {
        DWRITE_TEXT_METRICS metrics;
        layout.GetMetrics(&metrics);
        if (metrics.lineCount == 0)
        {
            return 0;
        }

        DWRITE_LINE_METRICS[] lines = new DWRITE_LINE_METRICS[metrics.lineCount];
        fixed (DWRITE_LINE_METRICS* buffer = lines)
        {
            layout.GetLineMetrics(buffer, (uint)lines.Length, out uint count);
            return count == 0 ? 0 : lines[0].baseline;
        }
    }

    private static TextSize MetricsOf(IDWriteTextLayout layout)
    {
        DWRITE_TEXT_METRICS metrics;
        layout.GetMetrics(&metrics);
        return new TextSize(metrics.widthIncludingTrailingWhitespace, metrics.height);
    }

    private static D2D1_COLOR_F NativeColor(DrawColor color) => new()
    {
        r = color.R,
        g = color.G,
        b = color.B,
        a = color.A
    };

    private static float Align(float logical, float pixelsPerLogical) =>
        MathF.Round(logical * pixelsPerLogical, MidpointRounding.AwayFromZero) / pixelsPerLogical;

    private static float AlignBaseline(float origin, float baseline, float pixelsPerLogical) =>
        Align(origin + baseline, pixelsPerLogical) - baseline;

    private static void Positive(float value, string name)
    {
        if (!float.IsFinite(value) || value <= 0)
        {
            throw new ArgumentOutOfRangeException(name, "Expected a finite positive logical size.");
        }
    }

    private static void ReleaseCom(object? value)
    {
        if (value is not null)
        {
            Marshal.FinalReleaseComObject(value);
        }
    }
}

internal sealed class WindowsTextLayoutCache<TKey, TValue>(int capacity, Action<TValue>? onEvict = null)
    where TKey : notnull
{
    private readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value)>> map = [];
    private readonly LinkedList<(TKey Key, TValue Value)> order = new();

    public TValue GetOrAdd(TKey key, Func<TKey, TValue> create)
    {
        if (map.TryGetValue(key, out LinkedListNode<(TKey Key, TValue Value)>? node))
        {
            order.Remove(node);
            order.AddFirst(node);
            return node.Value.Value;
        }

        TValue value = create(key);
        map[key] = order.AddFirst((key, value));
        while (map.Count > capacity)
        {
            LinkedListNode<(TKey Key, TValue Value)> oldest = order.Last!;
            order.RemoveLast();
            map.Remove(oldest.Value.Key);
            onEvict?.Invoke(oldest.Value.Value);
        }

        return value;
    }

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