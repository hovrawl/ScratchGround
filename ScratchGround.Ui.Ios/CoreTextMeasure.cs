using System.Runtime.InteropServices;
using CoreText;
using Foundation;
using UIKit;

namespace ScratchGround;

/// <summary>Picks the font for a <see cref="TextStyle"/>: the family when the app or the system has it, otherwise the
/// system font of the same kind.</summary>
internal static class IosFonts
{
    private static readonly Dictionary<TextStyle, UIFont> Fonts = [];

    internal static UIFont Font(TextStyle style)
    {
        if (!Fonts.TryGetValue(style, out UIFont? font))
        {
            font = Create(style);
            Fonts[style] = font;
        }

        return font;
    }

    /// <summary>Forgets the fonts, for when the app adds some.</summary>
    internal static void Clear() => Fonts.Clear();

    private static UIFont Create(TextStyle style)
    {
        var size = new NFloat(style.Size);
        if (UIFont.FontNamesForFamilyName(style.Family) is { Length: > 0 })
        {
            using UIFontDescriptor description = UIFontDescriptor.FromAttributes(new UIFontAttributes
            {
                Family = style.Family,
                Traits = new UIFontTraits { Weight = (float)Weight(style.Weight).GetWeight().Value },
            });
            return UIFont.FromDescriptor(description, size) ?? UIFont.SystemFontOfSize(size, Weight(style.Weight));
        }

        return IsMonospace(style.Family)
            ? UIFont.GetMonospacedSystemFont(size, Weight(style.Weight).GetWeight())
            : UIFont.SystemFontOfSize(size, Weight(style.Weight));
    }

    /// <summary>Windows family names don't exist here; the ones that mean code get the system's own code font.</summary>
    private static bool IsMonospace(string family)
    {
        string[] names = ["Mono", "Consolas", "Cascadia", "Courier", "Code", "Menlo"];
        return names.Any(name => family.Contains(name, StringComparison.OrdinalIgnoreCase));
    }

    private static UIFontWeight Weight(int weight) => weight switch
    {
        < 150 => UIFontWeight.UltraLight,
        < 250 => UIFontWeight.Thin,
        < 350 => UIFontWeight.Light,
        < 450 => UIFontWeight.Regular,
        < 550 => UIFontWeight.Medium,
        < 650 => UIFontWeight.Semibold,
        < 750 => UIFontWeight.Bold,
        < 850 => UIFontWeight.Heavy,
        _ => UIFontWeight.Black,
    };
}

/// <summary>Measures runs with Core Text and keeps the answers. Line breaking, carets and hit tests come from the
/// core's <see cref="TextLineLayout"/> over these widths.</summary>
internal sealed class CoreTextMeasure : ITextRunMeasure
{
    private const int MaxCachedWidths = 32768;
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

        using CTLine line = Line(style, text);
        width = (float)line.GetTypographicBounds(out _, out _, out _);
        widths[(style, text)] = width;
        return width;
    }

    public (float Ascent, float Descent) Metrics(TextStyle style)
    {
        UIFont font = IosFonts.Font(style);
        return ((float)font.Ascender, -(float)font.Descender);
    }

    /// <summary>Forgets every width, for when the app adds fonts.</summary>
    internal void Clear() => widths.Clear();

    internal static CTLine Line(TextStyle style, string text, UIColor? color = null)
    {
        var attributes = new UIStringAttributes { Font = IosFonts.Font(style) };
        if (color is not null)
        {
            attributes.ForegroundColor = color;
        }

        using var attributed = new NSAttributedString(TextPresentation.Apply(text), attributes);
        return new CTLine(attributed);
    }
}
