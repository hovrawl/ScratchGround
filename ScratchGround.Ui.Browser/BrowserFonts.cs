using System.Globalization;
using System.Text;

namespace ScratchGround;

/// <summary>CSS font strings for text styles, cached by style, because the canvas takes its font as a string.</summary>
internal sealed class BrowserFonts
{
    private readonly Dictionary<TextStyle, string> fonts = [];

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
        if (string.Equals(family, TextStyle.SystemUi, StringComparison.OrdinalIgnoreCase))
        {
            builder.Append("system-ui, -apple-system, \"Segoe UI Variable\", \"Segoe UI\", Roboto, \"Helvetica Neue\", Arial, sans-serif");
            return builder.ToString();
        }

        if (string.Equals(family, TextStyle.SystemMono, StringComparison.OrdinalIgnoreCase))
        {
            builder.Append("ui-monospace, \"Cascadia Mono\", \"SF Mono\", Menlo, Consolas, \"Liberation Mono\", monospace");
            return builder.ToString();
        }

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
}

/// <summary>Measures runs with the page's canvas and caches every answer. Line breaking, carets
/// and hit tests come from Core's <see cref="TextLineLayout"/> over these widths.</summary>
internal sealed class CanvasFontMeasure(BrowserUiHost host) : ITextRunMeasure
{
    private const int MaxCachedWidths = 32768;
    private readonly Dictionary<(TextStyle Style, string Text), float> widths = [];
    private readonly Dictionary<TextStyle, (float Ascent, float Descent)> metrics = [];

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

        width = (float)host.Page.MeasureText(style, text);
        widths[(style, text)] = width;
        return width;
    }

    public (float Ascent, float Descent) Metrics(TextStyle style)
    {
        if (metrics.TryGetValue(style, out (float Ascent, float Descent) value))
        {
            return value;
        }

        value = host.Page.FontMetrics(style);
        metrics[style] = value;
        return value;
    }

    /// <summary>Forgets every measurement, for when web fonts finish loading and widths change.</summary>
    public void Clear()
    {
        widths.Clear();
        metrics.Clear();
    }
}
