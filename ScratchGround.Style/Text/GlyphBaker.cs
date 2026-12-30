using System.Text;

namespace ScratchGround.Style;

/// <summary>How baked lettering looks: a vertical gradient fill, a thick outline and a soft drop shadow.</summary>
/// <param name="Top">The fill colour at the top of the capitals.</param>
/// <param name="Bottom">The fill colour at the baseline.</param>
/// <param name="Outline">The outline colour.</param>
/// <param name="OutlineWidth">The outline's width outside the glyph's edge, in logical units; 0 for none.</param>
/// <param name="ShadowOffsetX">How far right the shadow falls.</param>
/// <param name="ShadowOffsetY">How far down it falls.</param>
/// <param name="ShadowSoftness">How far either side of its edge it fades.</param>
/// <param name="ShadowColor">Its colour; fully transparent for none.</param>
public sealed record GlyphStyle(
    DrawColor Top,
    DrawColor Bottom,
    DrawColor Outline,
    float OutlineWidth,
    float ShadowOffsetX = 0,
    float ShadowOffsetY = 2,
    float ShadowSoftness = 1.5f,
    DrawColor ShadowColor = default)
{
    /// <summary>White lettering with the theme's outline and a dark shadow: labels on buttons and banners.</summary>
    /// <param name="theme">The theme.</param>
    /// <returns>The style.</returns>
    public static GlyphStyle Label(StyleTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        return new GlyphStyle(new DrawColor(1, 1, 1), new DrawColor(0.93f, 0.94f, 1), theme.Outline,
            theme.OutlineWidth * 0.9f, 0, 2, 1, new DrawColor(0, 0, 0, theme.Shadow.Opacity));
    }

    /// <summary>Lettering in one role's light-to-base gradient with the theme's outline: coloured headings and numbers.</summary>
    /// <param name="theme">The theme.</param>
    /// <param name="role">The role.</param>
    /// <returns>The style.</returns>
    public static GlyphStyle Colored(StyleTheme theme, StyleRole role)
    {
        ArgumentNullException.ThrowIfNull(theme);
        StyleRoleColors colors = theme.Palette[role];
        return new GlyphStyle(colors.Light, colors.Base, theme.Outline, theme.OutlineWidth * 0.9f, 0, 2, 1,
            new DrawColor(0, 0, 0, theme.Shadow.Opacity));
    }

    /// <summary>Plain dark lettering with no outline or shadow, for text on a light surface (a speech bubble).</summary>
    /// <param name="theme">The theme.</param>
    /// <returns>The style.</returns>
    public static GlyphStyle Ink(StyleTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        return new GlyphStyle(theme.Outline, theme.Outline, theme.Outline, 0, 0, 0, 0, default);
    }
}

/// <summary>One baked glyph: its picture and where it sits relative to the pen on the baseline.</summary>
/// <param name="Codepoint">The character.</param>
/// <param name="Image">The picture; null for a glyph with nothing to draw (a space).</param>
/// <param name="OffsetX">From the pen to the picture's left edge, in logical units.</param>
/// <param name="OffsetY">From the baseline to the picture's top edge (negative is above), in logical units.</param>
/// <param name="Advance">How far the pen moves after it, in logical units.</param>
public sealed record BakedGlyph(int Codepoint, PixelImage? Image, float OffsetX, float OffsetY, float Advance);

/// <summary>
/// A baked set of lettering: one picture per character at one size, style and pixel density, with advances and
/// kerning, so a line of text is a row of <see cref="ImageCommand"/>s (see <see cref="StyleText"/>).
/// </summary>
/// <param name="Name">The set's name, such as <c>title</c> or <c>label</c>.</param>
/// <param name="Size">The font size (the em), in logical units.</param>
/// <param name="Scale">The pixel density it was baked for.</param>
/// <param name="Ascent">How far capitals and ascenders reach above the baseline, in logical units.</param>
/// <param name="Descent">How far descenders reach below it (positive), in logical units.</param>
/// <param name="CapHeight">How tall the capitals are, in logical units; text is centred on them.</param>
/// <param name="LineHeight">From one baseline to the next, in logical units.</param>
/// <param name="Glyphs">The glyphs by code point.</param>
/// <param name="Kerning">Adjustments between pairs of code points, in logical units; pairs with none are left out.</param>
/// <param name="Missing">Characters asked for that the font doesn't have.</param>
public sealed record BakedGlyphSet(
    string Name,
    float Size,
    float Scale,
    float Ascent,
    float Descent,
    float CapHeight,
    float LineHeight,
    IReadOnlyDictionary<int, BakedGlyph> Glyphs,
    IReadOnlyDictionary<(int Left, int Right), float> Kerning,
    IReadOnlyList<int> Missing);

/// <summary>
/// Bakes lettering: reads each glyph's outline from a font, turns it into a distance field, and paints it with the
/// same layers as frames (shadow, outline, gradient), so letters match the buttons they sit on.
/// </summary>
/// <remarks>
/// A glyph is just another shape: its outline (curves flattened into short lines) becomes a <see cref="PolygonField"/>
/// filled by the non-zero rule as fonts are, read once per pixel into a <see cref="SampledDistanceField"/>. The outline
/// is the field's band outside the edge (the letter's own shape stays its true width), the body is a gradient from the
/// top of the capitals to the baseline, shared by every glyph so a word's gradient lines up.
/// </remarks>
public static class GlyphBaker
{
    /// <summary>Printable ASCII: space to tilde.</summary>
    public static string Ascii { get; } = new([.. Enumerable.Range(32, 95).Select(c => (char)c)]);

    /// <summary>Bakes the characters of <paramref name="characters"/> (each once) from a font.</summary>
    /// <param name="font">The font.</param>
    /// <param name="name">The set's name.</param>
    /// <param name="characters">The characters to bake; duplicates are ignored.</param>
    /// <param name="size">The font size (em) in logical units; above 0.</param>
    /// <param name="style">How the lettering looks.</param>
    /// <param name="scale">The pixel density; above 0.</param>
    /// <returns>The baked set.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The size or scale is not above 0.</exception>
    public static BakedGlyphSet Bake(StyleFont font, string name, string characters, float size, GlyphStyle style,
        float scale)
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(characters);
        ArgumentNullException.ThrowIfNull(style);
        if (!(size > 0) || !float.IsFinite(size))
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size must be above 0.");
        }

        if (!(scale > 0) || !float.IsFinite(scale))
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The scale must be above 0.");
        }

        float units = size * scale / font.UnitsPerEm; // pixels per font unit
        float outline = MathF.Max(style.OutlineWidth, 0) * scale;
        bool shadow = style.ShadowColor.A > 0;
        float shadowReach = shadow
            ? MathF.Max(MathF.Abs(style.ShadowOffsetX), MathF.Abs(style.ShadowOffsetY)) * scale + MathF.Max(style.ShadowSoftness * scale, Coverage.EdgeSoftness)
            : 0;
        int pad = (int)MathF.Ceiling(outline + shadowReach + 1.5f);
        float capTop = CapHeight(font);

        var glyphs = new Dictionary<int, BakedGlyph>();
        var missing = new List<int>();
        var codepoints = new List<int>();
        foreach (Rune rune in characters.EnumerateRunes())
        {
            if (!codepoints.Contains(rune.Value))
            {
                codepoints.Add(rune.Value);
            }
        }

        foreach (int codepoint in codepoints)
        {
            int glyph = font.GlyphIndex(codepoint);
            if (glyph == 0)
            {
                missing.Add(codepoint);
                continue;
            }

            float advance = font.Advance(glyph) * units / scale;
            if (font.Box(glyph) is not { } box)
            {
                glyphs[codepoint] = new BakedGlyph(codepoint, null, 0, 0, advance);
                continue;
            }

            // The picture: the glyph's box in pixels, plus room for the outline and shadow.
            float left = MathF.Floor(box.X0 * units) - pad, top = MathF.Floor(-box.Y1 * units) - pad;
            int width = (int)MathF.Ceiling(box.X1 * units) + pad - (int)left;
            int height = (int)MathF.Ceiling(-box.Y0 * units) + pad - (int)top;
            var outlines = font.Outline(glyph).Select(contour => (IReadOnlyList<DrawPoint>)contour
                .Select(p => new DrawPoint(p.X * units - left, -p.Y * units - top)).ToArray());
            var field = new SampledDistanceField(new PolygonField(outlines, PathFillRule.NonZero), width, height);
            var buffer = new PaintBuffer(width, height);
            if (shadow)
            {
                PaintLayers.Shadow(buffer, field, style.ShadowOffsetX * scale, style.ShadowOffsetY * scale,
                    style.ShadowSoftness * scale, style.ShadowColor);
            }

            if (outline > 0)
            {
                PaintLayers.Fill(buffer, field, style.Outline, inset: -outline);
            }

            // The gradient runs from the capitals' top to the baseline for every glyph, so a word shades as one.
            PaintLayers.VerticalGradient(buffer, field, style.Top, style.Bottom, -capTop * units - top, -top);
            glyphs[codepoint] = new BakedGlyph(codepoint, buffer.ToPixelImage(), left / scale, top / scale, advance);
        }

        var kerning = new Dictionary<(int, int), float>();
        foreach (int a in glyphs.Keys)
        {
            foreach (int b in glyphs.Keys)
            {
                float k = font.Kerning(font.GlyphIndex(a), font.GlyphIndex(b));
                if (k != 0)
                {
                    kerning[(a, b)] = k * units / scale;
                }
            }
        }

        return new BakedGlyphSet(name, size, scale, font.Ascent * units / scale, -font.Descent * units / scale,
            capTop * units / scale, (font.Ascent - font.Descent + font.LineGap) * units / scale, glyphs, kerning, missing);
    }

    /// <summary>The top of the capitals in font units: the top of "H", or 70% of the ascent if the font has none.</summary>
    private static float CapHeight(StyleFont font)
    {
        int h = font.GlyphIndex('H');
        return h != 0 && font.Box(h) is { } box ? box.Y1 : font.Ascent * 0.7f;
    }
}
