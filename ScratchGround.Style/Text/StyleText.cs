using System.Text;

namespace ScratchGround.Style;

/// <summary>Where a line of baked text sits across its box.</summary>
public enum StyleTextAlign
{
    /// <summary>Against the left.</summary>
    Start,
    /// <summary>Centred.</summary>
    Center,
    /// <summary>Against the right.</summary>
    End,
}

/// <summary>Measures and draws a line of text with a <see cref="BakedGlyphSet"/>: one image per glyph.</summary>
/// <remarks>
/// Characters the set doesn't have are drawn as its <c>?</c> if it has one, else skipped; a line break is treated as
/// a space (one line only). Nothing wraps or ellipsizes: measure first if the text might not fit.
/// </remarks>
public static class StyleText
{
    /// <summary>How wide a line is, from the first pen position to the last glyph's advance, kerning included.</summary>
    /// <param name="set">The glyph set.</param>
    /// <param name="text">The text.</param>
    /// <returns>The width in logical units.</returns>
    public static float Measure(BakedGlyphSet set, string text)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(text);
        float width = 0;
        int previous = -1;
        foreach (BakedGlyph glyph in Glyphs(set, text))
        {
            if (previous >= 0 && set.Kerning.TryGetValue((previous, glyph.Codepoint), out float k))
            {
                width += k;
            }

            width += glyph.Advance;
            previous = glyph.Codepoint;
        }

        return width;
    }

    /// <summary>The image commands for a line of text whose pen starts at (<paramref name="x"/>, <paramref name="baseline"/>).</summary>
    /// <param name="set">The glyph set.</param>
    /// <param name="text">The text.</param>
    /// <param name="x">Where the pen starts.</param>
    /// <param name="baseline">The baseline's y.</param>
    /// <returns>One <see cref="ImageCommand"/> per visible glyph.</returns>
    public static IReadOnlyList<DrawCommand> Commands(BakedGlyphSet set, string text, float x, float baseline)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(text);
        var commands = new List<DrawCommand>(text.Length);
        float pen = x;
        int previous = -1;
        float scale = set.Scale;
        foreach (BakedGlyph glyph in Glyphs(set, text))
        {
            if (previous >= 0 && set.Kerning.TryGetValue((previous, glyph.Codepoint), out float k))
            {
                pen += k;
            }

            if (glyph.Image is { } image)
            {
                commands.Add(new ImageCommand(
                    new DrawRect(pen + glyph.OffsetX, baseline + glyph.OffsetY, image.Width / scale, image.Height / scale), image));
            }

            pen += glyph.Advance;
            previous = glyph.Codepoint;
        }

        return commands;
    }

    /// <summary>The image commands for a line of text placed in a box: aligned across, and centred down on its
    /// capitals (so labels sit in the middle of buttons whatever the font's ascent).</summary>
    /// <param name="set">The glyph set.</param>
    /// <param name="text">The text.</param>
    /// <param name="bounds">The box.</param>
    /// <param name="align">Where across.</param>
    /// <returns>One <see cref="ImageCommand"/> per visible glyph.</returns>
    public static IReadOnlyList<DrawCommand> Commands(BakedGlyphSet set, string text, DrawRect bounds,
        StyleTextAlign align = StyleTextAlign.Center)
    {
        ArgumentNullException.ThrowIfNull(set);
        float width = Measure(set, text);
        float x = align switch
        {
            StyleTextAlign.Start => bounds.X,
            StyleTextAlign.End => bounds.Right - width,
            _ => bounds.X + (bounds.Width - width) / 2,
        };
        float baseline = bounds.Y + (bounds.Height + set.CapHeight) / 2;
        return Commands(set, text, x, baseline);
    }

    private static IEnumerable<BakedGlyph> Glyphs(BakedGlyphSet set, string text)
    {
        foreach (Rune rune in text.EnumerateRunes())
        {
            int codepoint = rune.Value is '\n' or '\r' or '\t' ? ' ' : rune.Value;
            if (set.Glyphs.TryGetValue(codepoint, out BakedGlyph? glyph) || set.Glyphs.TryGetValue('?', out glyph))
            {
                yield return glyph;
            }
        }
    }
}

/// <summary>Draws a line of baked text inside an element's bounds (minus its padding).</summary>
/// <param name="Set">The glyph set.</param>
/// <param name="Text">The text.</param>
/// <param name="Align">Where across.</param>
public sealed record StyleTextAspect(BakedGlyphSet Set, string Text, StyleTextAlign Align = StyleTextAlign.Center)
    : IElementPaintAspect;
