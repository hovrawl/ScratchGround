using System.Buffers;
using System.Text;

namespace ScratchGround;

/// <summary>
/// Keeps symbols such as ▶ and ⚙ symbols. Unicode says that they are plain text unless an emoji selector follows, but
/// iOS draws them as emoji when the font lacks them. A text selector after each one settles it.
/// </summary>
internal static class TextPresentation
{
    // The symbols with both forms whose own form is text (Emoji but not Emoji_Presentation in Unicode's emoji-data.txt),
    // without the digits, # and *, which iOS draws as text anyway.
    private static readonly SearchValues<char> Both = SearchValues.Create(
        "\u00A9\u00AE\u203C\u2049\u2122\u2139\u2194\u2195\u2196\u2197\u2198\u2199\u21A9\u21AA\u2328\u23CF\u23ED\u23EE\u23EF\u23F1\u23F2\u23F8\u23F9\u23FA" +
        "\u24C2\u25AA\u25AB\u25B6\u25C0\u25FB\u25FC\u2600\u2601\u2602\u2603\u2604\u260E\u2611\u2618\u261D\u2620\u2622\u2623\u2626\u262A\u262E\u262F\u2638\u2639\u263A" +
        "\u2640\u2642\u265F\u2660\u2663\u2665\u2666\u2668\u267B\u267E\u2692\u2694\u2695\u2696\u2697\u2699\u269B\u269C\u26A0\u26A7\u26B0\u26B1\u26C8\u26CF\u26D1\u26D3" +
        "\u26E9\u26F0\u26F1\u26F4\u26F7\u26F8\u26F9\u2702\u2708\u2709\u270C\u270D\u270F\u2712\u2714\u2716\u271D\u2721\u2733\u2734\u2744\u2747\u2763\u2764\u27A1" +
        "\u2934\u2935\u2B05\u2B06\u2B07\u3030\u303D\u3297\u3299");

    private const char AsText = '\uFE0E', AsEmoji = '\uFE0F', Joiner = '\u200D';

    /// <summary>The text to draw for <paramref name="text"/>: itself when it has no such symbol.</summary>
    internal static string Apply(string text)
    {
        if (!text.AsSpan().ContainsAny(Both))
        {
            return text;
        }

        var result = new StringBuilder(text.Length + 4);
        for (int i = 0; i < text.Length; i++)
        {
            result.Append(text[i]);
            char next = i + 1 < text.Length ? text[i + 1] : '\0';
            // One that says what it wants, or that is joined into a larger emoji, stays as it is.
            bool joined = next == Joiner || (i > 0 && text[i - 1] == Joiner) || (next == '\uD83C' && i + 2 < text.Length && text[i + 2] is >= '\uDFFB' and <= '\uDFFF');
            if (Both.Contains(text[i]) && next is not (AsText or AsEmoji) && !joined)
            {
                result.Append(AsText);
            }
        }

        return result.ToString();
    }
}
