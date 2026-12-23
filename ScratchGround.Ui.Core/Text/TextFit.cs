using System.Globalization;

namespace ScratchGround;

/// <summary>Fits text into a width with the font the host draws it in.</summary>
public static class TextFit
{
    /// <summary>The ellipsis <see cref="Ellipsize"/> ends cut text with.</summary>
    public const string Ellipsis = "\u2026";

    /// <summary>
    /// Text cut to fit on one line within a width, ending with an ellipsis, for a label that should show as much as
    /// fits rather than clip mid-letter or wrap. Line breaks become spaces.
    /// </summary>
    /// <remarks>
    /// Measure with the <see cref="ITextMeasurer"/> the host passes to <c>Describe</c>, so the cut matches the font
    /// that draws it. Cuts fall between whole characters as the reader sees them (an emoji or an accented letter is
    /// never split), and spaces before the ellipsis are dropped. The search measures about log2 of the text's length
    /// times, so cut long text once per change rather than every frame where it matters.
    /// </remarks>
    /// <param name="measurer">The measurer for the font that draws the text.</param>
    /// <param name="text">The text to fit.</param>
    /// <param name="style">The style it is drawn in.</param>
    /// <param name="maxWidth">The width it must fit in, in DIPs.</param>
    /// <returns>The text unchanged (with line breaks as spaces) when it fits; otherwise its longest start that fits with
    /// the ellipsis after it, or the ellipsis alone when not even one character fits, or an empty string when not even
    /// the ellipsis does.</returns>
    public static string Ellipsize(ITextMeasurer measurer, string text, TextStyle style, float maxWidth)
    {
        ArgumentNullException.ThrowIfNull(measurer);
        ArgumentNullException.ThrowIfNull(text);
        string line = text.ReplaceLineEndings(" ");
        if (line.Length == 0 || measurer.Measure(line, style).Width <= maxWidth)
        {
            return line;
        }

        if (!(maxWidth > 0) || measurer.Measure(Ellipsis, style).Width > maxWidth)
        {
            return string.Empty;
        }

        // Cut only where a reader sees one character end and the next begin.
        int[] stops = StringInfo.ParseCombiningCharacters(line);
        int low = 0;
        int high = stops.Length - 1;
        while (low < high)
        {
            int mid = (low + high + 1) / 2;
            if (measurer.Measure(Cut(line, stops[mid]), style).Width <= maxWidth)
            {
                low = mid;
            }
            else
            {
                high = mid - 1;
            }
        }

        return Cut(line, stops[low]);
    }

    private static string Cut(string line, int length) => line[..length].TrimEnd() + Ellipsis;
}
