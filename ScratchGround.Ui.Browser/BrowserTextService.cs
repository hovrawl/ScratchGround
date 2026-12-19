using System.Globalization;
using System.Text;

namespace ScratchGround;

/// <summary>
/// Text measuring and editor layout for the browser host, over the canvas's own text metrics. It is the
/// <see cref="ITextLayoutMeasurer"/> passed to <see cref="BrowserUiCanvas.Describe"/>, and it also implements
/// <see cref="ITextEditorLayout"/> for <see cref="TextEditor"/>.
/// </summary>
/// <remarks>
/// Rows, caret positions and hit tests come from <see cref="BrowserTextLayout"/>, built from measured widths, and the
/// renderer draws from the same layouts, so what is measured is what is drawn. Measurements are cached by font and
/// text, because each one is a call into JavaScript.
/// </remarks>
internal sealed class BrowserTextService : ITextEditorLayout
{
    private const int MaxCachedLayouts = 4096;

    private readonly IBrowserFontMeasure measure;
    private readonly Dictionary<LayoutKey, BrowserTextLayout> layouts = [];
    private readonly Dictionary<TextStyle, string> fonts = [];

    internal BrowserTextService(IBrowserFontMeasure measure)
    {
        this.measure = measure;
    }

    internal IBrowserFontMeasure FontMeasure => measure;

    public TextSize Measure(string text, TextStyle style) => Measure(text, style, TextShape.SingleLine);

    public TextSize Measure(string text, TextStyle style, TextShape shape)
    {
        ArgumentNullException.ThrowIfNull(text);
        BrowserTextLayout layout = Layout(text, style, shape);
        return new TextSize(layout.Width, layout.Height);
    }

    public (int Index, bool Trailing) HitTest(string text, TextStyle style, TextShape shape, float x, float y) =>
        Layout(text, style, shape).HitTest(x, y);

    public int CharacterAt(string text, TextStyle style, TextShape shape, float x, float y) =>
        Layout(text, style, shape).CharacterAt(x, y);

    public CaretPosition CaretAt(string text, TextStyle style, TextShape shape, int index, bool trailing = false) =>
        Layout(text, style, shape).CaretAt(index, trailing);

    public (int Index, bool Trailing) VerticalCaretIndex(string text, TextStyle style, TextShape shape, int index,
        bool trailing, bool down, float preferredX)
    {
        BrowserTextLayout layout = Layout(text, style, shape);
        int row = layout.LineOf(index, trailing && index > 0);
        int target = row + (down ? 1 : -1);
        if (target < 0)
        {
            return (0, false);
        }

        if (target >= layout.Lines.Count)
        {
            return (text.Length, false);
        }

        return layout.HitTest(preferredX, (target + 0.5f) * layout.LineHeight);
    }

    public IReadOnlyList<TextRect> RangeRects(string text, TextStyle style, TextShape shape, int start, int length) =>
        Layout(text, style, shape).RangeRects(start, length);

    public float MaxLineHeight(string text, TextStyle style, TextShape shape) =>
        Layout(text.Length == 0 ? "M" : text, style, shape).LineHeight;

    /// <summary>The layout the renderer draws for this text, style and shape.</summary>
    internal BrowserTextLayout Layout(string text, TextStyle style, TextShape shape)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!(shape.MaxWidth > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(shape), "The text's maximum width must be positive.");
        }

        var key = new LayoutKey(text, style, shape.Wrap ? shape.MaxWidth : float.PositiveInfinity, shape.Wrap);
        if (layouts.TryGetValue(key, out BrowserTextLayout? cached))
        {
            return cached;
        }

        if (layouts.Count >= MaxCachedLayouts)
        {
            layouts.Clear();
        }

        BrowserTextLayout created = BrowserTextLayout.Create(text, Font(style), key.MaxWidth, shape.Wrap, measure);
        layouts[key] = created;
        return created;
    }

    /// <summary>The CSS font for a style: weight, size in CSS pixels, then the family with fallbacks.</summary>
    internal string Font(TextStyle style)
    {
        if (fonts.TryGetValue(style, out string? font))
        {
            return font;
        }

        font = CssFont(style);
        fonts[style] = font;
        return font;
    }

    internal static string CssFont(TextStyle style)
    {
        var builder = new StringBuilder();
        builder.Append(style.Weight.ToString(CultureInfo.InvariantCulture)).Append(' ')
            .Append(style.Size.ToString("0.###", CultureInfo.InvariantCulture)).Append("px ");
        string family = style.Family.Replace("\"", "", StringComparison.Ordinal);
        builder.Append('"').Append(family).Append('"');
        // Windows family names don't exist on most other systems; fall back to the system's own equivalent so text
        // still has the right character (proportional, monospace or emoji).
        builder.Append(FallbackFor(family));
        return builder.ToString();
    }

    private static string FallbackFor(string family)
    {
        if (family.Contains("Emoji", StringComparison.OrdinalIgnoreCase))
        {
            return ", \"Apple Color Emoji\", \"Noto Color Emoji\", \"Segoe UI Emoji\", sans-serif";
        }

        string[] monospace = ["Mono", "Consolas", "Cascadia", "Courier", "Code", "Menlo"];
        if (monospace.Any(name => family.Contains(name, StringComparison.OrdinalIgnoreCase)))
        {
            return ", ui-monospace, \"SF Mono\", Menlo, Consolas, \"Liberation Mono\", monospace";
        }

        return ", system-ui, -apple-system, \"Segoe UI\", Roboto, \"Helvetica Neue\", Arial, sans-serif";
    }

    private readonly record struct LayoutKey(string Text, TextStyle Style, float MaxWidth, bool Wrap);
}

/// <summary>Measures with the canvas, through scratchground.js, and caches every answer.</summary>
internal sealed class CanvasFontMeasure : IBrowserFontMeasure
{
    private const int MaxCachedWidths = 32768;
    private readonly Dictionary<(string Font, string Text), float> widths = [];
    private readonly Dictionary<string, (float Ascent, float Descent)> metrics = [];

    public float Width(string font, string text)
    {
        if (text.Length == 0)
        {
            return 0;
        }

        if (widths.TryGetValue((font, text), out float width))
        {
            return width;
        }

        if (widths.Count >= MaxCachedWidths)
        {
            widths.Clear();
        }

        width = (float)BrowserInterop.MeasureText(font, text);
        widths[(font, text)] = width;
        return width;
    }

    public (float Ascent, float Descent) Metrics(string font)
    {
        if (metrics.TryGetValue(font, out (float Ascent, float Descent) value))
        {
            return value;
        }

        double[] measured = BrowserInterop.FontMetrics(font);
        value = ((float)measured[0], (float)measured[1]);
        metrics[font] = value;
        return value;
    }

    /// <summary>Forgets every measurement, for when web fonts finish loading and widths change.</summary>
    public void Clear()
    {
        widths.Clear();
        metrics.Clear();
    }
}
