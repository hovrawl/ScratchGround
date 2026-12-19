namespace ScratchGround;

/// <summary>Measures strings in one CSS font. The browser implementation asks the canvas; tests use a fake.</summary>
internal interface IBrowserFontMeasure
{
    /// <summary>The advance width of <paramref name="text"/> in DIPs (CSS pixels).</summary>
    float Width(string font, string text);

    /// <summary>The font's ascent and descent in DIPs; a line is their sum.</summary>
    (float Ascent, float Descent) Metrics(string font);
}

/// <summary>One laid-out row of text.</summary>
/// <param name="Start">The UTF-16 index of the row's first character.</param>
/// <param name="Length">Characters in the row, including trailing spaces and the line break that ends it.</param>
/// <param name="ContentLength">Characters a caret can stand among: <paramref name="Length"/> without the line
/// break.</param>
/// <param name="VisibleLength">Characters that count for width: <paramref name="ContentLength"/> without trailing
/// spaces, which hang past the row's edge as they do on Windows.</param>
/// <param name="Width">The drawn width in DIPs.</param>
internal readonly record struct BrowserTextLine(int Start, int Length, int ContentLength, int VisibleLength, float Width)
{
    public int End => Start + Length;
}

/// <summary>
/// Text laid out into rows the way the browser host draws it: hard breaks at line feeds, and with wrapping, greedy
/// breaks after spaces, falling back to breaking inside a word that is wider than the row. Everything the editor
/// needs (caret positions, hit tests, selection rectangles) comes from these rows, so what is measured is what is
/// drawn.
/// </summary>
/// <remarks>
/// The browser has no text layout API that reports rows or hit tests, only <c>measureText</c> for one string. This
/// class builds the rest from measured widths, the same approach as the Pretext library. It doesn't do bidirectional
/// text or shaping across rows; the browser shapes each row it draws.
/// </remarks>
internal sealed class BrowserTextLayout
{
    private readonly IBrowserFontMeasure measure;

    private BrowserTextLayout(string text, string font, IBrowserFontMeasure measure, BrowserTextLine[] lines,
        float ascent, float descent)
    {
        Text = text;
        Font = font;
        this.measure = measure;
        Lines = lines;
        Ascent = ascent;
        LineHeight = ascent + descent;
        float width = 0;
        foreach (BrowserTextLine line in lines)
        {
            width = Math.Max(width, line.Width);
        }

        Width = width;
    }

    public string Text { get; }
    public string Font { get; }
    public IReadOnlyList<BrowserTextLine> Lines { get; }
    public float Ascent { get; }
    public float LineHeight { get; }
    public float Width { get; }
    public float Height => Lines.Count * LineHeight;

    public static BrowserTextLayout Create(string text, string font, float maxWidth, bool wrap,
        IBrowserFontMeasure measure)
    {
        ArgumentNullException.ThrowIfNull(text);
        (float ascent, float descent) = measure.Metrics(font);
        var lines = new List<BrowserTextLine>();
        int paragraphStart = 0;
        while (true)
        {
            int newline = text.IndexOf('\n', paragraphStart);
            int paragraphEnd = newline < 0 ? text.Length : newline;
            int breakLength = newline < 0 ? 0 : 1;
            int contentEnd = paragraphEnd > paragraphStart && text[paragraphEnd - 1] == '\r'
                ? paragraphEnd - 1
                : paragraphEnd;
            AddParagraph(text, font, paragraphStart, contentEnd, paragraphEnd + breakLength,
                wrap && float.IsFinite(maxWidth) ? maxWidth : float.PositiveInfinity, measure, lines);
            if (newline < 0)
            {
                break;
            }

            paragraphStart = newline + 1;
        }

        return new BrowserTextLayout(text, font, measure, [.. lines], ascent, descent);
    }

    /// <summary>The x of a caret before <paramref name="index"/> on a row.</summary>
    public float XAt(BrowserTextLine line, int index)
    {
        int end = Math.Clamp(index, line.Start, line.Start + line.ContentLength);
        return end == line.Start ? 0 : measure.Width(Font, Text.Substring(line.Start, end - line.Start));
    }

    /// <summary>The row a caret index sits on. A caret at a row's end belongs to the next row unless
    /// <paramref name="trailing"/> asks for the end of the row it follows.</summary>
    public int LineOf(int index, bool trailing)
    {
        index = Math.Clamp(index, 0, Text.Length);
        if (trailing && index > 0)
        {
            int character = index - 1;
            for (int i = 0; i < Lines.Count; i++)
            {
                if (character < Lines[i].End || i == Lines.Count - 1)
                {
                    return i;
                }
            }
        }

        for (int i = 0; i < Lines.Count; i++)
        {
            if (index < Lines[i].End)
            {
                return i;
            }
        }

        return Lines.Count - 1;
    }

    public (int Index, bool Trailing) HitTest(float x, float y)
    {
        if (Text.Length == 0)
        {
            return (0, false);
        }

        BrowserTextLine line = Lines[RowAt(y)];
        if (line.ContentLength == 0)
        {
            return (line.Start, false);
        }

        int character = CharacterOnRow(line, x);
        float left = XAt(line, character);
        float right = XAt(line, NextBoundary(character));
        return x >= (left + right) / 2
            ? (NextBoundary(character), true)
            : (character, false);
    }

    public int CharacterAt(float x, float y)
    {
        if (Text.Length == 0)
        {
            return 0;
        }

        BrowserTextLine line = Lines[RowAt(y)];
        int character = line.ContentLength == 0 ? line.Start : CharacterOnRow(line, x);
        return Math.Min(character, Text.Length - 1);
    }

    public CaretPosition CaretAt(int index, bool trailing)
    {
        index = Math.Clamp(index, 0, Text.Length);
        int row = LineOf(index, trailing && index > 0);
        return new CaretPosition(XAt(Lines[row], index), row * LineHeight, LineHeight);
    }

    public IReadOnlyList<TextRect> RangeRects(int start, int length)
    {
        start = Math.Clamp(start, 0, Text.Length);
        length = Math.Clamp(length, 0, Text.Length - start);
        if (length == 0)
        {
            return [];
        }

        int end = start + length;
        var rects = new List<TextRect>();
        for (int i = 0; i < Lines.Count; i++)
        {
            BrowserTextLine line = Lines[i];
            int from = Math.Max(start, line.Start);
            int to = Math.Min(end, line.End);
            if (to <= from)
            {
                continue;
            }

            float left = XAt(line, from);
            float right = XAt(line, to);
            // A selected line break or trailing space shows as a sliver, as it does on Windows.
            if (to > line.Start + line.ContentLength)
            {
                right = Math.Max(right, left) + Math.Max(2, LineHeight / 4);
            }

            rects.Add(new TextRect(left, i * LineHeight, Math.Max(0, right - left), LineHeight));
        }

        return rects;
    }

    /// <summary>The text cut to fit <paramref name="maxWidth"/> with a trailing ellipsis, or the text itself when it
    /// fits.</summary>
    public static string Ellipsize(string text, string font, float maxWidth, IBrowserFontMeasure measure)
    {
        if (!float.IsFinite(maxWidth) || measure.Width(font, text) <= maxWidth)
        {
            return text;
        }

        const string Ellipsis = "\u2026";
        int low = 0;
        int high = text.Length;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (measure.Width(font, string.Concat(text.AsSpan(0, middle).TrimEnd(), Ellipsis)) <= maxWidth)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        if (low > 0 && char.IsHighSurrogate(text[low - 1]))
        {
            low--;
        }

        return low == 0 ? Ellipsis : string.Concat(text.AsSpan(0, low).TrimEnd(), Ellipsis);
    }

    private int RowAt(float y) =>
        LineHeight <= 0 ? 0 : Math.Clamp((int)MathF.Floor(y / LineHeight), 0, Lines.Count - 1);

    /// <summary>The character on a row whose box holds <paramref name="x"/>, clamped to the row's drawn
    /// characters.</summary>
    private int CharacterOnRow(BrowserTextLine line, float x)
    {
        int low = line.Start;
        int high = line.Start + line.ContentLength - 1;
        if (x <= 0)
        {
            return low;
        }

        // Widths of prefixes grow with their length, so the last character starting at or before x is found by
        // binary search.
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (XAt(line, middle) <= x)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        if (low > line.Start && char.IsLowSurrogate(Text[low]))
        {
            low--;
        }

        return low;
    }

    private int NextBoundary(int index) =>
        index + (index + 1 < Text.Length && char.IsHighSurrogate(Text[index]) && char.IsLowSurrogate(Text[index + 1])
            ? 2
            : 1);

    private static void AddParagraph(string text, string font, int start, int contentEnd, int end, float maxWidth,
        IBrowserFontMeasure measure, List<BrowserTextLine> lines)
    {
        if (contentEnd == start)
        {
            lines.Add(new BrowserTextLine(start, end - start, 0, 0, 0));
            return;
        }

        float whole = measure.Width(font, text[start..contentEnd]);
        if (whole <= maxWidth)
        {
            int visible = VisibleEnd(text, start, contentEnd);
            lines.Add(new BrowserTextLine(start, end - start, contentEnd - start, visible - start,
                RowWidth(text, font, start, visible, measure)));
            return;
        }

        int lineStart = start;
        while (lineStart < contentEnd)
        {
            int lineEnd = FitRow(text, font, lineStart, contentEnd, maxWidth, measure);
            int visibleEnd = VisibleEnd(text, lineStart, lineEnd);
            bool last = lineEnd >= contentEnd;
            lines.Add(new BrowserTextLine(lineStart, (last ? end : lineEnd) - lineStart, lineEnd - lineStart,
                visibleEnd - lineStart, RowWidth(text, font, lineStart, visibleEnd, measure)));
            lineStart = lineEnd;
        }
    }

    /// <summary>Where the row starting at <paramref name="lineStart"/> ends: after the last space-separated word
    /// that fits, or inside the first word when even that is too wide.</summary>
    private static int FitRow(string text, string font, int lineStart, int contentEnd, float maxWidth,
        IBrowserFontMeasure measure)
    {
        int fitted = -1;
        int position = lineStart;
        while (position < contentEnd)
        {
            int wordEnd = position;
            while (wordEnd < contentEnd && !IsBreakSpace(text[wordEnd]))
            {
                wordEnd++;
            }

            int spacesEnd = wordEnd;
            while (spacesEnd < contentEnd && IsBreakSpace(text[spacesEnd]))
            {
                spacesEnd++;
            }

            if (RowWidth(text, font, lineStart, wordEnd, measure) > maxWidth)
            {
                break;
            }

            fitted = spacesEnd;
            position = spacesEnd;
        }

        if (fitted > lineStart)
        {
            return fitted;
        }

        // The first word alone is too wide: break it at the last character that fits (at least one character).
        int low = lineStart + 1;
        int high = contentEnd;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (RowWidth(text, font, lineStart, middle, measure) <= maxWidth)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        if (low < contentEnd && char.IsLowSurrogate(text[low]) && low - 1 > lineStart)
        {
            low--;
        }
        else if (low < contentEnd && char.IsLowSurrogate(text[low]))
        {
            low++;
        }

        return low;
    }

    private static bool IsBreakSpace(char value) => value is ' ' or '\t';

    private static int VisibleEnd(string text, int start, int end)
    {
        while (end > start && (IsBreakSpace(text[end - 1]) || text[end - 1] is '\r' or '\n'))
        {
            end--;
        }

        return end;
    }

    private static float RowWidth(string text, string font, int start, int end, IBrowserFontMeasure measure) =>
        end <= start ? 0 : measure.Width(font, text[start..end]);
}
