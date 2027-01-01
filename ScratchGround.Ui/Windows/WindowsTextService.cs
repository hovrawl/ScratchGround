using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.DirectWrite;
using Windows.Win32.System.Com;

namespace ScratchGround;

internal sealed unsafe class WindowsTextService : ITextEditorLayout, IDisposable
{
    private const float Unconstrained = TextShape.Unconstrained;
    private const int CacheCapacity = 2048;
    private IDWriteFactory* factory;
    private readonly string locale;
    private readonly Dictionary<TextStyle, nint> formats = [];
    private readonly Dictionary<TextStyle, nint> trimmingSigns = [];
    private readonly WindowsTextLayoutCache<TextLayoutKey, CachedLayout> layouts;
    private readonly TextLineBreaking lineBreaking;
    private readonly WindowsBundledFonts? bundledFonts;
    private readonly string systemUiFamily;
    private readonly string systemMonoFamily;
    private DirectWriteRunMeasure? runMeasure;

    private readonly record struct TextLayoutKey(
        string Text,
        TextStyle Style,
        float MaxWidth,
        float MaxHeight,
        bool Wrap,
        bool Ellipsis,
        TextRuns? Runs);

    private sealed class CachedLayout(
        nint layout,
        float baseline,
        float[] lineTops,
        float[] lineHeights,
        bool enableColorFont,
        bool needsClip)
    {
        public nint Layout { get; } = layout;
        public float Baseline { get; } = baseline;
        public float[] LineTops { get; } = lineTops;
        public float[] LineHeights { get; } = lineHeights;
        public bool EnableColorFont { get; } = enableColorFont;
        public bool NeedsClip { get; } = needsClip;
        public IDWriteTextLayout* LayoutPtr => (IDWriteTextLayout*)Layout;
    }

    public WindowsTextService(
        TextLineBreaking lineBreaking = TextLineBreaking.Native,
        IReadOnlyList<ReadOnlyMemory<byte>>? fonts = null)
    {
        this.lineBreaking = lineBreaking;
        locale = CultureInfo.CurrentUICulture.Name.Length > 0 ? CultureInfo.CurrentUICulture.Name : "en-US";
        layouts = new WindowsTextLayoutCache<TextLayoutKey, CachedLayout>(CacheCapacity,
            cached => WindowsComOwner.Release(cached.Layout));

        Guid factoryId = IDWriteFactory.IID_Guid;
        void* created = null;
        PInvoke.DWriteCreateFactory(DWRITE_FACTORY_TYPE.DWRITE_FACTORY_TYPE_SHARED, &factoryId, &created)
            .ThrowOnFailure();
        factory = (IDWriteFactory*)created;
        systemUiFamily = HasSystemFont("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
        systemMonoFamily = HasSystemFont("Cascadia Mono") ? "Cascadia Mono" : "Consolas";
        if (fonts is not { Count: > 0 })
        {
            return;
        }

        try
        {
            bundledFonts = new WindowsBundledFonts(factory, fonts);
        }
        catch
        {
            WindowsComOwner.Release(factory);
            factory = null;
            throw;
        }
    }

    public TextSize Measure(string text, TextStyle style) => Measure(text, style, TextShape.SingleLine);

    public TextSize Measure(string text, TextStyle style, TextShape shape) => Measure(text, style, shape, null);

    public TextSize Measure(string text, TextStyle style, TextRuns? runs) => Measure(text, style, TextShape.SingleLine, runs);

    public TextSize Measure(string text, TextStyle style, TextShape shape, TextRuns? runs)
    {
        ArgumentNullException.ThrowIfNull(text);
        Positive(shape.MaxWidth, nameof(shape));
        return MetricsOf(GetCached(text, style, shape.MaxWidth, Unconstrained, shape.Wrap, false, runs).LayoutPtr);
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
        DWRITE_HIT_TEST_METRICS* stackMetrics = stackalloc DWRITE_HIT_TEST_METRICS[8];
        uint actual;
        try
        {
            cached.LayoutPtr->HitTestTextRange((uint)start, (uint)length, 0, 0, stackMetrics, 8, &actual);
            var fastRects = new List<TextRect>((int)actual);
            for (int i = 0; i < actual; i++)
            {
                DWRITE_HIT_TEST_METRICS box = stackMetrics[i];
                (float lineTop, float lineHeight) = LineAt(cached, box.top + box.height / 2, box.top, box.height);
                fastRects.Add(new TextRect(box.left, lineTop, box.width, lineHeight));
            }

            return fastRects;
        }
        catch (COMException exception) when (exception.HResult == unchecked((int)0x8007007A))
        {
        }

        for (uint capacity = 32; capacity <= 2048; capacity *= 4)
        {
            var buffer = new DWRITE_HIT_TEST_METRICS[capacity];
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
        ID2D1DeviceContext* context, ID2D1SolidColorBrush* brush, string text, TextStyle style,
        float x, float y, float width, float height, bool wrap, DrawColor color, TextRuns? runs = null,
        bool warnOnUncachedColorFont = true, WindowsGraphicsDevice? brushPool = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        Positive(width, nameof(width));
        Positive(height, nameof(height));
        CachedLayout cached = GetCached(text, style, width, height, wrap, !wrap, runs);
#if DEBUG
        if (warnOnUncachedColorFont && cached.EnableColorFont)
        {
            WarnUncachedColorFont(text);
        }
#endif
        if (runs is null)
        {
            Draw(context, brush, cached, x, y, NativeColor(color));
            return;
        }

        DrawStyled(context, brush, cached, text.Length, runs, x, y, NativeColor(color), brushPool);
    }

    /// <summary>
    /// Draws a layout whose runs have backgrounds or colours. Backgrounds are filled first (unless the caller already
    /// filled them, as the editor does under its selection); colours are set as
    /// drawing effects (reusing pooled brushes when available) and cleared again, because the layout
    /// is cached and shared with plain draws of the same text.
    /// </summary>
    private void DrawStyled(
        ID2D1DeviceContext* context, ID2D1SolidColorBrush* brush, CachedLayout cached, int textLength, TextRuns runs,
        float x, float y, D2D1_COLOR_F color, WindowsGraphicsDevice? brushPool, bool fillBackgrounds = true,
        bool allowClip = true)
    {
        if (fillBackgrounds)
        {
            FillRunBackgrounds(context, brush, cached, textLength, runs, x, y);
        }

        IDWriteTextLayout* layout = cached.LayoutPtr;
        List<nint>? ownedBrushes = null;
        bool hasEffects = false;
        try
        {
            foreach (TextRun run in runs.Runs)
            {
                if (run.Color is { } runColor && Clamp(run, textLength) is { } range)
                {
                    ID2D1SolidColorBrush* runBrush;
                    if (brushPool is not null)
                    {
                        runBrush = brushPool.GetCachedSolidBrush(context, runColor);
                    }
                    else
                    {
                        D2D1_COLOR_F native = NativeColor(runColor);
                        runBrush = null;
                        context->CreateSolidColorBrush(&native, null, &runBrush);
                        (ownedBrushes ??= []).Add((nint)runBrush);
                    }

                    layout->SetDrawingEffect((IUnknown*)runBrush, range);
                    hasEffects = true;
                }
            }

            Draw(context, brush, cached, x, y, color, allowClip);
        }
        finally
        {
            if (hasEffects)
            {
                layout->SetDrawingEffect(null, new DWRITE_TEXT_RANGE { startPosition = 0, length = (uint)textLength });
            }

            if (ownedBrushes is not null)
            {
                foreach (nint each in ownedBrushes)
                {
                    WindowsComOwner.Release(each);
                }
            }
        }
    }

    /// <summary>Fills the backgrounds of <paramref name="runs"/> behind a layout drawn at <paramref name="x"/>, <paramref name="y"/>.</summary>
    private static void FillRunBackgrounds(
        ID2D1DeviceContext* context, ID2D1SolidColorBrush* brush, CachedLayout cached, int textLength, TextRuns runs,
        float x, float y)
    {
        float dpiX;
        float dpiY;
        context->GetDpi(&dpiX, &dpiY);
        float originX = Align(x, dpiX / 96f);
        float originY = AlignBaseline(y, cached.Baseline, dpiY / 96f);
        foreach (TextRun run in runs.Runs)
        {
            if (run.Background is { } background && Clamp(run, textLength) is { } range)
            {
                D2D1_COLOR_F fill = NativeColor(background);
                brush->SetColor(&fill);
                foreach (TextRect box in HitRects(cached, range.startPosition, range.length))
                {
                    var rect = new D2D_RECT_F
                    {
                        left = originX + box.Left,
                        top = originY + box.Top,
                        right = originX + box.Left + box.Width,
                        bottom = originY + box.Top + box.Height
                    };
                    context->FillRectangle(&rect, (ID2D1Brush*)brush);
                }
            }
        }
    }

    private static DWRITE_TEXT_RANGE? Clamp(TextRun run, int textLength)
    {
        int start = Math.Clamp(run.Start, 0, textLength);
        int length = Math.Clamp(run.Length, 0, textLength - start);
        return length == 0 ? null : new DWRITE_TEXT_RANGE { startPosition = (uint)start, length = (uint)length };
    }

    private static List<TextRect> HitRects(CachedLayout cached, uint start, uint length)
    {
        DWRITE_HIT_TEST_METRICS* stackMetrics = stackalloc DWRITE_HIT_TEST_METRICS[8];
        uint actual;
        try
        {
            cached.LayoutPtr->HitTestTextRange(start, length, 0, 0, stackMetrics, 8, &actual);
            var fastRects = new List<TextRect>((int)actual);
            for (int i = 0; i < actual; i++)
            {
                DWRITE_HIT_TEST_METRICS box = stackMetrics[i];
                fastRects.Add(new TextRect(box.left, box.top, box.width, box.height));
            }

            return fastRects;
        }
        catch (COMException exception) when (exception.HResult == unchecked((int)0x8007007A))
        {
        }

        for (uint capacity = 32; capacity <= 2048; capacity *= 4)
        {
            var buffer = new DWRITE_HIT_TEST_METRICS[capacity];
            try
            {
                fixed (DWRITE_HIT_TEST_METRICS* metrics = buffer)
                {
                    cached.LayoutPtr->HitTestTextRange(start, length, 0, 0, metrics, capacity, &actual);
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
                rects.Add(new TextRect(box.left, box.top, box.width, box.height));
            }

            return rects;
        }

        return [];
    }

    public void DrawEditor(
        ID2D1DeviceContext* context, ID2D1SolidColorBrush* brush, DrawRect bounds, TextEditorSnapshot snapshot)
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

        context->PushAxisAlignedClip(&clip, D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_ALIASED);
        try
        {
            CachedLayout? cached = snapshot.Text.Length > 0
                ? GetCached(snapshot.Text, snapshot.Style, shape.MaxWidth, Unconstrained, shape.Wrap, false)
                : null;
            TextRuns? runs = cached is not null && snapshot.Runs is { AffectsLayout: false } styled ? styled : null;
            if (cached is not null && runs is not null)
            {
                // Atom backgrounds go under the selection, so a selected pill still shows as selected.
                FillRunBackgrounds(context, brush, cached, snapshot.Text.Length, runs, originX, originY);
            }

            if (snapshot.Focused && snapshot.SelectionLength > 0)
            {
                FillSelection(context, brush, snapshot, shape, originX, originY);
            }

            if (cached is not null)
            {
                if (runs is null)
                {
                    Draw(context, brush, cached, originX, originY, NativeColor(appearance.TextColor), allowClip: false);
                }
                else
                {
                    DrawStyled(context, brush, cached, snapshot.Text.Length, runs, originX, originY,
                        NativeColor(appearance.TextColor), brushPool: null, fillBackgrounds: false, allowClip: false);
                }
            }

            if (snapshot.CaretVisible)
            {
                DrawCaret(context, brush, snapshot, shape, originX, originY, appearance.CaretColor);
            }

            if (snapshot.MultiLine)
            {
                DrawScrollThumb(context, brush, snapshot, shape, bounds, appearance);
            }
        }
        finally
        {
            context->PopAxisAlignedClip();
        }
    }

    public void TrimCache(int maxEntries) => layouts.Trim(maxEntries);

    public void Dispose()
    {
        layouts.Clear();
        foreach (nint sign in trimmingSigns.Values)
        {
            WindowsComOwner.Release(sign);
        }

        trimmingSigns.Clear();
        foreach (nint format in formats.Values)
        {
            WindowsComOwner.Release(format);
        }

        formats.Clear();
        bundledFonts?.Dispose();
        WindowsComOwner.Release(factory);
        factory = null;
    }

    private CachedLayout GetCached(string text, TextStyle style, float width, float height, bool wrap, bool ellipsis,
        TextRuns? runs = null)
    {
        // Colour-only runs are applied at draw time, so they share the plain layout.
        TextRuns? layoutRuns = runs is { AffectsLayout: true } ? runs : null;
        var key = new TextLayoutKey(text, style, width, height, wrap, ellipsis, layoutRuns);
        if (layouts.TryGetValue(key, out CachedLayout? cached))
        {
            return cached;
        }

        CachedLayout created = Create(key);
        layouts.Add(key, created);
        return created;
    }

    private CachedLayout Create(TextLayoutKey key)
    {
        IDWriteTextFormat* format = GetFormat(key.Style);
        IDWriteTextLayout* layout = null;
        string layoutText = key.Wrap && lineBreaking == TextLineBreaking.ScratchGround
            ? WithScratchGroundBreaks(key.Text, key.Style, key.MaxWidth)
            : key.Text;
        fixed (char* text = layoutText)
        {
            factory->CreateTextLayout(text, (uint)layoutText.Length, format, key.MaxWidth, key.MaxHeight, &layout);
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
                IDWriteInlineObject* sign = GetTrimmingSign(key.Style, format);
                layout->SetTrimming(&trimming, sign);
            }

            if (key.Runs is { } runs)
            {
                foreach (TextRun run in runs.Runs)
                {
                    if (Clamp(run, key.Text.Length) is not { } range)
                    {
                        continue;
                    }

                    if (run.Weight is { } weight)
                    {
                        layout->SetFontWeight((DWRITE_FONT_WEIGHT)weight, range);
                    }

                    if (run.Italic)
                    {
                        layout->SetFontStyle(DWRITE_FONT_STYLE.DWRITE_FONT_STYLE_ITALIC, range);
                    }

                    if (run.Underline)
                    {
                        layout->SetUnderline(true, range);
                    }

                    if (run.Strikethrough)
                    {
                        layout->SetStrikethrough(true, range);
                    }
                }
            }

            (float baseline, float[] lineTops, float[] lineHeights, DWRITE_TEXT_METRICS metrics) = ReadLines(layout);
            bool enableColorFont = NeedsColorFont(key.Text);
            bool needsClip = RequiresClip(metrics, key.MaxWidth, key.MaxHeight);
            return new CachedLayout((nint)layout, baseline, lineTops, lineHeights, enableColorFont, needsClip);
        }
        catch
        {
            WindowsComOwner.Release(layout);
            throw;
        }
    }

    /// <summary>
    /// The text with each space ScratchGround breaks after turned into a line separator (U+2028), so DirectWrite
    /// breaks there too. The length stays the same, so every index (carets, selections, runs) still lines up; the
    /// string is only handed to DirectWrite. A break inside a word that is wider than its row is left to
    /// DirectWrite's own wrapping, which also breaks between characters.
    /// </summary>
    private string WithScratchGroundBreaks(string text, TextStyle style, float maxWidth)
    {
        if (!float.IsFinite(maxWidth) || (text.IndexOf(' ') < 0 && text.IndexOf('\t') < 0))
        {
            return text;
        }

        TextLineLayout rows = TextLineLayout.Create(text, style, maxWidth, wrap: true,
            runMeasure ??= new DirectWriteRunMeasure(this));
        char[]? chars = null;
        foreach (int space in rows.SoftBreakSpaces())
        {
            (chars ??= text.ToCharArray())[space] = '\u2028';
        }

        return chars is null ? text : new string(chars);
    }

    /// <summary>Widths of single runs from DirectWrite, for <see cref="TextLineBreaking.ScratchGround"/>. Each is a
    /// throwaway unwrapped layout, so the shared layout cache isn't filled with prefixes; widths are cached.</summary>
    private sealed class DirectWriteRunMeasure(WindowsTextService service) : ITextRunMeasure
    {
        private const int MaxCachedWidths = 16384;
        private readonly Dictionary<(TextStyle Style, string Text), float> widths = [];

        public float Width(TextStyle style, string text)
        {
            if (text.Length == 0)
            {
                return 0;
            }

            if (widths.TryGetValue((style, text), out float width))
            {
                return width;
            }

            if (widths.Count >= MaxCachedWidths)
            {
                widths.Clear();
            }

            IDWriteTextFormat* format = service.GetFormat(style);
            IDWriteTextLayout* layout = null;
            fixed (char* chars = text)
            {
                service.factory->CreateTextLayout(chars, (uint)text.Length, format, Unconstrained, Unconstrained,
                    &layout);
            }

            try
            {
                layout->SetWordWrapping(DWRITE_WORD_WRAPPING.DWRITE_WORD_WRAPPING_NO_WRAP);
                width = MetricsOf(layout).Width;
            }
            finally
            {
                WindowsComOwner.Release(layout);
            }

            widths[(style, text)] = width;
            return width;
        }

        // Only the breaks are used, never the row heights.
        public (float Ascent, float Descent) Metrics(TextStyle style) => (0, 0);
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
        string resolvedFamily = ResolveFamily(style.Family);
        fixed (char* family = resolvedFamily)
        fixed (char* localeName = locale)
        {
            factory->CreateTextFormat(
                family,
                bundledFonts is null ? null : bundledFonts.CollectionFor(family),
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

    private string ResolveFamily(string family)
    {
        if (string.Equals(family, TextStyle.SystemUi, StringComparison.OrdinalIgnoreCase))
        {
            return systemUiFamily;
        }

        if (string.Equals(family, TextStyle.SystemMono, StringComparison.OrdinalIgnoreCase))
        {
            return systemMonoFamily;
        }

        return family;
    }

    private bool HasSystemFont(string familyName)
    {
        IDWriteFontCollection* collection = null;
        try
        {
            factory->GetSystemFontCollection(&collection, false);
            if (collection is null)
            {
                return false;
            }

            uint index = 0;
            BOOL exists = false;
            fixed (char* name = familyName)
            {
                collection->FindFamilyName(name, &index, &exists);
            }

            return exists;
        }
        catch
        {
            return false;
        }
        finally
        {
            WindowsComOwner.Release(collection);
        }
    }

    private IDWriteInlineObject* GetTrimmingSign(TextStyle style, IDWriteTextFormat* format)
    {
        if (trimmingSigns.TryGetValue(style, out nint cached))
        {
            return (IDWriteInlineObject*)cached;
        }

        IDWriteInlineObject* sign = null;
        factory->CreateEllipsisTrimmingSign(format, &sign);
        trimmingSigns[style] = (nint)sign;
        return sign;
    }

    private static void Draw(
        ID2D1DeviceContext* context, ID2D1SolidColorBrush* brush, CachedLayout cached, float x, float y,
        D2D1_COLOR_F color, bool allowClip = true)
    {
        context->SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE.D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
        float dpiX;
        float dpiY;
        context->GetDpi(&dpiX, &dpiY);
        x = Align(x, dpiX / 96f);
        y = AlignBaseline(y, cached.Baseline, dpiY / 96f);
        brush->SetColor(&color);
        D2D1_DRAW_TEXT_OPTIONS options = D2D1_DRAW_TEXT_OPTIONS.D2D1_DRAW_TEXT_OPTIONS_NO_SNAP;
        if (allowClip && cached.NeedsClip)
        {
            options |= D2D1_DRAW_TEXT_OPTIONS.D2D1_DRAW_TEXT_OPTIONS_CLIP;
        }

        if (cached.EnableColorFont)
        {
            options |= D2D1_DRAW_TEXT_OPTIONS.D2D1_DRAW_TEXT_OPTIONS_ENABLE_COLOR_FONT;
        }

        context->DrawTextLayout(
            new D2D_POINT_2F { x = x, y = y },
            cached.LayoutPtr,
            (ID2D1Brush*)brush,
            options);
    }

    internal static bool NeedsColorFont(string text)
    {
        if (Ascii.IsValid(text))
        {
            return false;
        }

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsSurrogate(c) || c == '\uFE0F' || c == '\u20E3')
            {
                return true;
            }
        }

        return false;
    }

#if DEBUG
    private readonly HashSet<string> warnedColorFontTexts = [];
    private const int MaxColorFontWarnings = 64;

    private void WarnUncachedColorFont(string text)
    {
        if (warnedColorFontTexts.Count >= MaxColorFontWarnings || !warnedColorFontTexts.Add(text))
        {
            return;
        }

        string preview = text.Length > 40 ? string.Concat(text.AsSpan(0, 40), "...") : text;
        Debug.WriteLine(
            $"[ScratchGround.Ui] Uncached color-font DrawTextLayout for \"{preview}\". " +
            "Consider sizing <= 256px without TextRuns for automatic WindowsGlyphAtlas caching, or using monochrome glyphs/vector icons.");
    }
#endif

    internal static bool RequiresClip(DWRITE_TEXT_METRICS metrics, float maxWidth, float maxHeight) =>
        metrics.left < 0 ||
        metrics.top < 0 ||
        metrics.left + metrics.widthIncludingTrailingWhitespace > maxWidth ||
        metrics.top + metrics.height > maxHeight;

    private void FillSelection(
        ID2D1DeviceContext* context, ID2D1SolidColorBrush* brush, TextEditorSnapshot snapshot, TextShape shape,
        float originX, float originY)
    {
        D2D1_COLOR_F color = NativeColor(snapshot.Appearance.SelectionColor);
        brush->SetColor(&color);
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

    private void DrawCaret(
        ID2D1DeviceContext* context, ID2D1SolidColorBrush* brush, TextEditorSnapshot snapshot, TextShape shape,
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
        brush->SetColor(&nativeColor);
        context->FillRectangle(&rect, (ID2D1Brush*)brush);
    }

    private void DrawScrollThumb(
        ID2D1DeviceContext* context, ID2D1SolidColorBrush* brush, TextEditorSnapshot snapshot, TextShape shape,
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
        brush->SetColor(&color);
        context->FillRectangle(&rect, (ID2D1Brush*)brush);
    }

    private static (float Baseline, float[] Tops, float[] Heights, DWRITE_TEXT_METRICS Metrics) ReadLines(
        IDWriteTextLayout* layout)
    {
        DWRITE_TEXT_METRICS metrics;
        layout->GetMetrics(&metrics);
        if (metrics.lineCount == 0)
        {
            return (0, [], [], metrics);
        }

        if (metrics.lineCount <= 16)
        {
            DWRITE_LINE_METRICS* stackLines = stackalloc DWRITE_LINE_METRICS[(int)metrics.lineCount];
            uint count;
            layout->GetLineMetrics(stackLines, metrics.lineCount, &count);
            if (count == 0)
            {
                return (0, [], [], metrics);
            }

            var tops = new float[count];
            var heights = new float[count];
            float top = 0;
            for (int i = 0; i < count; i++)
            {
                tops[i] = top;
                heights[i] = stackLines[i].height;
                top += stackLines[i].height;
            }

            return (stackLines[0].baseline, tops, heights, metrics);
        }

        DWRITE_LINE_METRICS[] lines = new DWRITE_LINE_METRICS[(int)metrics.lineCount];
        fixed (DWRITE_LINE_METRICS* buffer = lines)
        {
            uint count;
            layout->GetLineMetrics(buffer, (uint)lines.Length, &count);
            if (count == 0)
            {
                return (0, [], [], metrics);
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

            return (lines[0].baseline, tops, heights, metrics);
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

    public int Count => map.Count;

    public bool TryGetValue(TKey key, out TValue value)
    {
        if (map.TryGetValue(key, out LinkedListNode<(TKey Key, TValue Value)>? node))
        {
            order.Remove(node);
            order.AddFirst(node);
            value = node.Value.Value;
            return true;
        }

        value = default!;
        return false;
    }

    public void Add(TKey key, TValue value)
    {
        if (map.TryGetValue(key, out LinkedListNode<(TKey Key, TValue Value)>? existing))
        {
            order.Remove(existing);
            onEvict?.Invoke(existing.Value.Value);
        }

        map[key] = order.AddFirst((key, value));
        Trim(capacity);
    }

    public TValue GetOrAdd(TKey key, Func<TKey, TValue> create)
    {
        if (TryGetValue(key, out TValue? cached))
        {
            return cached;
        }

        TValue value = create(key);
        Add(key, value);
        return value;
    }

    public void Trim(int maxEntries)
    {
        int target = Math.Max(0, maxEntries);
        while (map.Count > target)
        {
            LinkedListNode<(TKey Key, TValue Value)> oldest = order.Last!;
            order.RemoveLast();
            map.Remove(oldest.Value.Key);
            onEvict?.Invoke(oldest.Value.Value);
        }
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