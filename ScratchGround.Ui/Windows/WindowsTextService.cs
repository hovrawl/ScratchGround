using System.Globalization;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.DirectWrite;

namespace ScratchGround;

internal sealed unsafe class WindowsTextService : ITextEditorLayout, IDisposable
{
    private const float Unconstrained = TextShape.Unconstrained;
    private const int CacheCapacity = 256;
    private IDWriteFactory* factory;
    private readonly string locale;
    private readonly Dictionary<TextStyle, nint> formats = [];
    private readonly WindowsTextLayoutCache<TextLayoutKey, CachedLayout> layouts;

    private readonly record struct TextLayoutKey(
        string Text,
        TextStyle Style,
        float MaxWidth,
        float MaxHeight,
        bool Wrap,
        bool Ellipsis);

    private sealed class CachedLayout(nint layout, float baseline, float[] lineTops, float[] lineHeights)
    {
        public nint Layout { get; } = layout;
        public float Baseline { get; } = baseline;
        public float[] LineTops { get; } = lineTops;
        public float[] LineHeights { get; } = lineHeights;
        public IDWriteTextLayout* LayoutPtr => (IDWriteTextLayout*)Layout;
    }

    public WindowsTextService()
    {
        locale = CultureInfo.CurrentUICulture.Name.Length > 0 ? CultureInfo.CurrentUICulture.Name : "en-US";
        layouts = new WindowsTextLayoutCache<TextLayoutKey, CachedLayout>(CacheCapacity,
            cached => WindowsComOwner.Release(cached.Layout));

        Guid factoryId = IDWriteFactory.IID_Guid;
        void* created = null;
        PInvoke.DWriteCreateFactory(DWRITE_FACTORY_TYPE.DWRITE_FACTORY_TYPE_SHARED, &factoryId, &created)
            .ThrowOnFailure();
        factory = (IDWriteFactory*)created;
    }

    public TextSize Measure(string text, TextStyle style) => Measure(text, style, TextShape.SingleLine);

    public TextSize Measure(string text, TextStyle style, TextShape shape)
    {
        ArgumentNullException.ThrowIfNull(text);
        Positive(shape.MaxWidth, nameof(shape));
        return MetricsOf(GetCached(text, style, shape.MaxWidth, Unconstrained, shape.Wrap, false).LayoutPtr);
    }

    public float MaxLineHeight(string text, TextStyle style, TextShape shape)
    {
        CachedLayout cached = GetCached(text.Length == 0 ? "M" : text, style, shape.MaxWidth, Unconstrained, shape.Wrap,
            false);
        return cached.LineHeights.Length == 0 ? MetricsOf(cached.LayoutPtr).Height : cached.LineHeights.Max();
    }

    public (int Index, bool Trailing) HitTest(string text, TextStyle style, TextShape shape, float x, float y)
    {
        if (text.Length == 0)
        {
            return (0, false);
        }

        IDWriteTextLayout* layout = GetCached(text, style, shape.MaxWidth, Unconstrained, shape.Wrap, false).LayoutPtr;
        BOOL trailing;
        BOOL inside;
        DWRITE_HIT_TEST_METRICS metrics;
        layout->HitTestPoint(x, y, &trailing, &inside, &metrics);
        return ((int)metrics.textPosition + (trailing ? (int)metrics.length : 0), trailing);
    }

    public int CharacterAt(string text, TextStyle style, TextShape shape, float x, float y)
    {
        if (text.Length == 0)
        {
            return 0;
        }

        IDWriteTextLayout* layout = GetCached(text, style, shape.MaxWidth, Unconstrained, shape.Wrap, false).LayoutPtr;
        BOOL trailing;
        BOOL inside;
        DWRITE_HIT_TEST_METRICS metrics;
        layout->HitTestPoint(x, y, &trailing, &inside, &metrics);
        return Math.Min((int)metrics.textPosition, text.Length - 1);
    }

    public CaretPosition CaretAt(string text, TextStyle style, TextShape shape, int index, bool trailing = false)
    {
        if (text.Length == 0)
        {
            return new CaretPosition(0, 0, MaxLineHeight(text, style, shape));
        }

        CachedLayout cached = GetCached(text, style, shape.MaxWidth, Unconstrained, shape.Wrap, false);
        index = Math.Clamp(index, 0, text.Length);
        bool useTrailing = trailing && index > 0;
        float x;
        float y;
        DWRITE_HIT_TEST_METRICS metrics;
        cached.LayoutPtr->HitTestTextPosition((uint)(useTrailing ? index - 1 : index), useTrailing,
            &x, &y, &metrics);
        (float lineTop, float lineHeight) = LineAt(cached, y + metrics.height / 2, metrics.top, metrics.height);
        return new CaretPosition(x, lineTop, lineHeight);
    }

    public (int Index, bool Trailing) VerticalCaretIndex(
        string text, TextStyle style, TextShape shape, int index, bool trailing, bool down, float preferredX)
    {
        CachedLayout cached = GetCached(text.Length == 0 ? "M" : text, style, shape.MaxWidth, Unconstrained, shape.Wrap,
            false);
        CaretPosition current = CaretAt(text, style, shape, index, trailing);
        float? targetY = TextNavigation.AdjacentRowY(current.Y, down, cached.LineTops, cached.LineHeights);
        return targetY is float y ? HitTest(text, style, shape, preferredX, y) : (down ? text.Length : 0, false);
    }

    public IReadOnlyList<TextRect> RangeRects(string text, TextStyle style, TextShape shape, int start, int length)
    {
        start = Math.Clamp(start, 0, text.Length);
        length = Math.Clamp(length, 0, text.Length - start);
        if (length == 0)
        {
            return [];
        }

        CachedLayout cached = GetCached(text, style, shape.MaxWidth, Unconstrained, shape.Wrap, false);
        for (uint capacity = 8; capacity <= 2048; capacity *= 4)
        {
            var buffer = new DWRITE_HIT_TEST_METRICS[capacity];
            uint actual;
            try
            {
                fixed (DWRITE_HIT_TEST_METRICS* metrics = buffer)
                {
                    cached.LayoutPtr->HitTestTextRange((uint)start, (uint)length, 0, 0, metrics, capacity, &actual);
                }
            }
            catch (COMException exception) when (exception.HResult == unchecked((int)0x8007007A))
            {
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

    public void DrawInBox(
        ID2D1DeviceContext* context, string text, TextStyle style,
        float x, float y, float width, float height, bool wrap, DrawColor color)
    {
        ArgumentNullException.ThrowIfNull(text);
        Positive(width, nameof(width));
        Positive(height, nameof(height));
        CachedLayout cached = GetCached(text, style, width, height, wrap, !wrap);
        Draw(context, cached, x, y, NativeColor(color));
    }

    public void DrawEditor(ID2D1DeviceContext* context, DrawRect bounds, TextEditorSnapshot snapshot)
    {
        TextEditorAppearance appearance = snapshot.Appearance;
        float width = Math.Max(1, bounds.Width - 2 * appearance.HorizontalInset -
                                  (snapshot.MultiLine ? appearance.ScrollbarGutter : 0));
        TextShape shape = snapshot.MultiLine ? TextShape.WrappedTo(width) : TextShape.SingleLine;
        float lineHeight = MaxLineHeight(snapshot.Text, snapshot.Style, shape);
        float originX = bounds.X + appearance.HorizontalInset - snapshot.HorizontalScroll;
        float originY = snapshot.MultiLine
            ? bounds.Y + appearance.VerticalInset - snapshot.VerticalScroll
            : bounds.Y + (bounds.Height - lineHeight) / 2;
        float clipLeft = bounds.X + appearance.BorderWidth;
        float clipTop = bounds.Y + appearance.BorderWidth;
        float clipRight = Math.Max(clipLeft, bounds.Right - appearance.BorderWidth -
                                             (snapshot.MultiLine ? appearance.ScrollbarGutter : 0));
        float clipBottom = Math.Max(clipTop, bounds.Bottom - appearance.BorderWidth);
        var clip = new D2D_RECT_F { left = clipLeft, top = clipTop, right = clipRight, bottom = clipBottom };

        context->PushAxisAlignedClip(&clip, D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_PER_PRIMITIVE);
        try
        {
            if (snapshot.Focused && snapshot.SelectionLength > 0)
            {
                FillSelection(context, snapshot, shape, originX, originY);
            }

            if (snapshot.Text.Length > 0)
            {
                CachedLayout cached = GetCached(snapshot.Text, snapshot.Style, shape.MaxWidth, Unconstrained,
                    shape.Wrap, false);
                Draw(context, cached, originX, originY, NativeColor(appearance.TextColor));
            }

            if (snapshot.CaretVisible)
            {
                DrawCaret(context, snapshot, shape, originX, originY, appearance.CaretColor);
            }

            if (snapshot.MultiLine)
            {
                DrawScrollThumb(context, snapshot, shape, bounds, appearance);
            }
        }
        finally
        {
            context->PopAxisAlignedClip();
        }
    }

    public void Dispose()
    {
        layouts.Clear();
        foreach (nint format in formats.Values)
        {
            WindowsComOwner.Release(format);
        }

        formats.Clear();
        WindowsComOwner.Release(factory);
        factory = null;
    }

    private CachedLayout GetCached(string text, TextStyle style, float width, float height, bool wrap, bool ellipsis)
    {
        return layouts.GetOrAdd(new TextLayoutKey(text, style, width, height, wrap, ellipsis), Create);
    }

    private CachedLayout Create(TextLayoutKey key)
    {
        IDWriteTextFormat* format = GetFormat(key.Style);
        IDWriteTextLayout* layout = null;
        fixed (char* text = key.Text)
        {
            factory->CreateTextLayout(text, (uint)key.Text.Length, format, key.MaxWidth, key.MaxHeight, &layout);
        }

        try
        {
            layout->SetWordWrapping(key.Wrap
                ? DWRITE_WORD_WRAPPING.DWRITE_WORD_WRAPPING_WRAP
                : DWRITE_WORD_WRAPPING.DWRITE_WORD_WRAPPING_NO_WRAP);
            if (key.Ellipsis)
            {
                var trimming = new DWRITE_TRIMMING
                {
                    granularity = DWRITE_TRIMMING_GRANULARITY.DWRITE_TRIMMING_GRANULARITY_CHARACTER
                };
                IDWriteInlineObject* sign = null;
                factory->CreateEllipsisTrimmingSign(format, &sign);
                try
                {
                    layout->SetTrimming(&trimming, sign);
                }
                finally
                {
                    WindowsComOwner.Release(sign);
                }
            }

            (float baseline, float[] lineTops, float[] lineHeights) = ReadLines(layout);
            return new CachedLayout((nint)layout, baseline, lineTops, lineHeights);
        }
        catch
        {
            WindowsComOwner.Release(layout);
            throw;
        }
    }

    private IDWriteTextFormat* GetFormat(TextStyle style)
    {
        if (formats.TryGetValue(style, out nint cached))
        {
            return (IDWriteTextFormat*)cached;
        }

        if (string.IsNullOrWhiteSpace(style.Family) || !float.IsFinite(style.Size) || style.Size <= 0 ||
            style.Weight is < 1 or > 999)
        {
            throw new ArgumentOutOfRangeException(nameof(style),
                "Text styles require a family, positive finite size, and weight from 1 through 999.");
        }

        IDWriteTextFormat* format = null;
        fixed (char* family = style.Family)
        fixed (char* localeName = locale)
        {
            factory->CreateTextFormat(
                family,
                null,
                (DWRITE_FONT_WEIGHT)style.Weight,
                DWRITE_FONT_STYLE.DWRITE_FONT_STYLE_NORMAL,
                DWRITE_FONT_STRETCH.DWRITE_FONT_STRETCH_NORMAL,
                style.Size,
                localeName,
                &format);
        }

        formats[style] = (nint)format;
        return format;
    }

    private static void Draw(ID2D1DeviceContext* context, CachedLayout cached, float x, float y, D2D1_COLOR_F color)
    {
        context->SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE.D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
        float dpiX;
        float dpiY;
        context->GetDpi(&dpiX, &dpiY);
        x = Align(x, dpiX / 96f);
        y = AlignBaseline(y, cached.Baseline, dpiY / 96f);
        ID2D1SolidColorBrush* brush = null;
        context->CreateSolidColorBrush(&color, null, &brush);
        try
        {
            context->DrawTextLayout(
                new D2D_POINT_2F { x = x, y = y },
                cached.LayoutPtr,
                (ID2D1Brush*)brush,
                D2D1_DRAW_TEXT_OPTIONS.D2D1_DRAW_TEXT_OPTIONS_CLIP
                | D2D1_DRAW_TEXT_OPTIONS.D2D1_DRAW_TEXT_OPTIONS_ENABLE_COLOR_FONT
                | D2D1_DRAW_TEXT_OPTIONS.D2D1_DRAW_TEXT_OPTIONS_NO_SNAP);
        }
        finally
        {
            WindowsComOwner.Release(brush);
        }
    }

    private void FillSelection(
        ID2D1DeviceContext* context, TextEditorSnapshot snapshot, TextShape shape, float originX, float originY)
    {
        D2D1_COLOR_F color = NativeColor(snapshot.Appearance.SelectionColor);
        ID2D1SolidColorBrush* brush = null;
        context->CreateSolidColorBrush(&color, null, &brush);
        try
        {
            foreach (TextRect selection in RangeRects(
                         snapshot.Text, snapshot.Style, shape, snapshot.SelectionStart, snapshot.SelectionLength))
            {
                var rect = new D2D_RECT_F
                {
                    left = originX + selection.Left,
                    top = originY + selection.Top,
                    right = originX + selection.Left + selection.Width,
                    bottom = originY + selection.Top + selection.Height
                };
                context->FillRectangle(&rect, (ID2D1Brush*)brush);
            }
        }
        finally
        {
            WindowsComOwner.Release(brush);
        }
    }

    private void DrawCaret(
        ID2D1DeviceContext* context, TextEditorSnapshot snapshot, TextShape shape,
        float originX, float originY, DrawColor color)
    {
        CaretPosition caret = CaretAt(snapshot.Text, snapshot.Style, shape, snapshot.CaretIndex,
            snapshot.CaretTrailing);
        float dpiX;
        float dpiY;
        context->GetDpi(&dpiX, &dpiY);
        float pixelsPerDip = dpiX / 96f;
        float x = Align(originX + caret.X, pixelsPerDip);
        var rect = new D2D_RECT_F
        {
            left = x,
            top = originY + caret.Y,
            right = x + 1 / pixelsPerDip,
            bottom = originY + caret.Y + caret.Height
        };
        D2D1_COLOR_F nativeColor = NativeColor(color);
        ID2D1SolidColorBrush* brush = null;
        context->CreateSolidColorBrush(&nativeColor, null, &brush);
        try
        {
            context->FillRectangle(&rect, (ID2D1Brush*)brush);
        }
        finally
        {
            WindowsComOwner.Release(brush);
        }
    }

    private void DrawScrollThumb(
        ID2D1DeviceContext* context, TextEditorSnapshot snapshot, TextShape shape,
        DrawRect bounds, TextEditorAppearance appearance)
    {
        float trackHeight = Math.Max(0, bounds.Height - 2 * appearance.VerticalInset);
        float viewportHeight = trackHeight;
        float contentHeight = Measure(snapshot.Text, snapshot.Style, shape).Height;
        float maxOffset = Math.Max(0, contentHeight - viewportHeight);
        if (maxOffset <= 0 || trackHeight <= 0)
        {
            return;
        }

        float thumbHeight = Math.Clamp(trackHeight * viewportHeight / contentHeight,
            Math.Min(12, trackHeight), trackHeight);
        float thumbY = bounds.Y + appearance.VerticalInset +
                       (trackHeight - thumbHeight) * snapshot.VerticalScroll / maxOffset;
        float x = bounds.Right - appearance.ScrollbarGutter / 2 - appearance.ScrollbarWidth / 2;
        var rect = new D2D_RECT_F
        {
            left = x,
            top = thumbY,
            right = x + appearance.ScrollbarWidth,
            bottom = thumbY + thumbHeight
        };
        D2D1_COLOR_F color = NativeColor(appearance.ScrollbarColor);
        ID2D1SolidColorBrush* brush = null;
        context->CreateSolidColorBrush(&color, null, &brush);
        try
        {
            context->FillRectangle(&rect, (ID2D1Brush*)brush);
        }
        finally
        {
            WindowsComOwner.Release(brush);
        }
    }

    private static (float Baseline, float[] Tops, float[] Heights) ReadLines(IDWriteTextLayout* layout)
    {
        DWRITE_TEXT_METRICS metrics;
        layout->GetMetrics(&metrics);
        if (metrics.lineCount == 0)
        {
            return (0, [], []);
        }

        DWRITE_LINE_METRICS[] lines = new DWRITE_LINE_METRICS[(int)metrics.lineCount];
        fixed (DWRITE_LINE_METRICS* buffer = lines)
        {
            uint count;
            layout->GetLineMetrics(buffer, (uint)lines.Length, &count);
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
    }

    private static (float Top, float Height) LineAt(CachedLayout cached, float y, float fallbackTop,
        float fallbackHeight)
    {
        for (int i = cached.LineTops.Length - 1; i >= 0; i--)
        {
            if (y >= cached.LineTops[i])
            {
                return (cached.LineTops[i], cached.LineHeights[i]);
            }
        }

        return cached.LineTops.Length == 0
            ? (fallbackTop, fallbackHeight)
            : (cached.LineTops[0], cached.LineHeights[0]);
    }

    private static TextSize MetricsOf(IDWriteTextLayout* layout)
    {
        DWRITE_TEXT_METRICS metrics;
        layout->GetMetrics(&metrics);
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