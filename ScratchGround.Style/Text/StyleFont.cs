using StbTrueTypeSharp;

namespace ScratchGround.Style;

/// <summary>
/// A TrueType font file read in managed code: glyph outlines, advances, kerning and line metrics, the same on every
/// host. It reads; it draws nothing (<see cref="GlyphBaker"/> paints glyphs from it).
/// </summary>
/// <remarks>
/// <para>ScratchGround's hosts draw text with the fonts installed on the machine, so a font bundled with an app isn't
/// available to them, and the look would differ per device. Baking display lettering from a font file avoids both:
/// the outlines come from the file, through StbTrueTypeSharp (a C# port of stb_truetype, public domain or MIT).</para>
/// <para>Sizes here are font units (<see cref="UnitsPerEm"/> to the em, y upwards from the baseline), as in the
/// file. Not thread safe; use one instance per thread.</para>
/// <para>stb_truetype trusts the file: it doesn't check its reads against the file's length. The constructor checks
/// the table directory and the tables stb_truetype reads first, which catches files that aren't fonts or are cut
/// short, but a deliberately damaged font could still make it read outside the file. Bake from fonts you chose (the
/// style file's own), not from untrusted uploads.</para>
/// </remarks>
public sealed unsafe class StyleFont : IDisposable
{
    private readonly StbTrueType.stbtt_fontinfo info;
    private readonly FontKerning kerning;
    private bool disposed;

    /// <summary>Reads a font from the bytes of a <c>.ttf</c> file (the first font of a collection).</summary>
    /// <param name="ttf">The file's bytes; kept for the font's life.</param>
    /// <exception cref="ArgumentException">The bytes are not a font StbTrueType can read.</exception>
    public StyleFont(byte[] ttf)
    {
        ArgumentNullException.ThrowIfNull(ttf);
        CheckTables(ttf);
        info = StbTrueType.CreateFont(ttf, 0)
               ?? throw new ArgumentException("This is not a TrueType or OpenType font that can be read.", nameof(ttf));
        kerning = new FontKerning(ttf);
        int ascent, descent, lineGap;
        StbTrueType.stbtt_GetFontVMetrics(info, &ascent, &descent, &lineGap);
        Ascent = ascent;
        Descent = descent;
        LineGap = lineGap;
        UnitsPerEm = MathF.Round(1 / StbTrueType.stbtt_ScaleForMappingEmToPixels(info, 1));
    }

    /// <summary>Font units to the em.</summary>
    public float UnitsPerEm { get; }
    /// <summary>How far the tallest glyphs reach above the baseline, in font units.</summary>
    public float Ascent { get; }
    /// <summary>How far the lowest reach below it, as a negative number of font units.</summary>
    public float Descent { get; }
    /// <summary>Extra space between lines, in font units.</summary>
    public float LineGap { get; }

    /// <summary>The glyph for a character, or 0 (the font's "missing" glyph) if it has none.</summary>
    /// <param name="codepoint">The Unicode code point.</param>
    /// <returns>The glyph index.</returns>
    public int GlyphIndex(int codepoint)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        return StbTrueType.stbtt_FindGlyphIndex(info, codepoint);
    }

    /// <summary>How far the pen moves after a glyph, in font units.</summary>
    /// <param name="glyph">The glyph index.</param>
    /// <returns>The advance width.</returns>
    public float Advance(int glyph)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        int advance, bearing;
        StbTrueType.stbtt_GetGlyphHMetrics(info, glyph, &advance, &bearing);
        return advance;
    }

    /// <summary>The extra space between two glyphs from the font's kerning (usually negative), in font units.</summary>
    /// <remarks>Read from the font's GPOS <c>kern</c> feature (or its old <c>kern</c> table) by ScratchGround's own
    /// checked reader rather than stb_truetype's.</remarks>
    /// <param name="left">The first glyph.</param>
    /// <param name="right">The glyph after it.</param>
    /// <returns>The adjustment; 0 for none.</returns>
    public float Kerning(int left, int right)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        return kerning.Adjustment(left, right);
    }

    /// <summary>The glyph's outline as closed polygons, curves flattened, in font units with y upwards.</summary>
    /// <param name="glyph">The glyph index.</param>
    /// <param name="curveSteps">Straight lines per curve.</param>
    /// <returns>One point list per contour; empty for a glyph with no outline (a space).</returns>
    public IReadOnlyList<IReadOnlyList<DrawPoint>> Outline(int glyph, int curveSteps = 8)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        StbTrueType.stbtt_vertex* vertices = null;
        int count = StbTrueType.stbtt_GetGlyphShape(info, glyph, &vertices);
        var contours = new List<IReadOnlyList<DrawPoint>>();
        try
        {
            List<DrawPoint>? current = null;
            float px = 0, py = 0;
            for (int i = 0; i < count; i++)
            {
                StbTrueType.stbtt_vertex v = vertices[i];
                switch (v.type)
                {
                    case StbTrueType.STBTT_vmove:
                        current = [new DrawPoint(v.x, v.y)];
                        contours.Add(current);
                        break;
                    case StbTrueType.STBTT_vline:
                        current?.Add(new DrawPoint(v.x, v.y));
                        break;
                    case StbTrueType.STBTT_vcurve:
                        for (int s = 1; s <= curveSteps; s++)
                        {
                            float t = s / (float)curveSteps, u = 1 - t;
                            current?.Add(new DrawPoint(u * u * px + 2 * u * t * v.cx + t * t * v.x,
                                u * u * py + 2 * u * t * v.cy + t * t * v.y));
                        }

                        break;
                    case StbTrueType.STBTT_vcubic:
                        for (int s = 1; s <= curveSteps; s++)
                        {
                            float t = s / (float)curveSteps, u = 1 - t;
                            current?.Add(new DrawPoint(
                                u * u * u * px + 3 * u * u * t * v.cx + 3 * u * t * t * v.cx1 + t * t * t * v.x,
                                u * u * u * py + 3 * u * u * t * v.cy + 3 * u * t * t * v.cy1 + t * t * t * v.y));
                        }

                        break;
                }

                px = v.x;
                py = v.y;
            }
        }
        finally
        {
            if (vertices != null)
            {
                StbTrueType.stbtt_FreeShape(info, vertices);
            }
        }

        return contours;
    }

    /// <summary>The glyph's bounding box in font units (y upwards), or null for a glyph with no outline.</summary>
    /// <param name="glyph">The glyph index.</param>
    /// <returns>(left, bottom, right, top).</returns>
    public (float X0, float Y0, float X1, float Y1)? Box(int glyph)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        int x0, y0, x1, y1;
        return StbTrueType.stbtt_GetGlyphBox(info, glyph, &x0, &y0, &x1, &y1) == 0 ||
               StbTrueType.stbtt_IsGlyphEmpty(info, glyph) != 0
            ? null
            : (x0, y0, x1, y1);
    }

    /// <summary>Refuses bytes that aren't a TrueType font with its tables inside the file.</summary>
    private static void CheckTables(byte[] ttf)
    {
        static uint U32(byte[] b, int at) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at, 4));
        const string notAFont = "This is not a TrueType font that can be read.";
        if (ttf.Length < 12)
        {
            throw new ArgumentException(notAFont, nameof(ttf));
        }

        uint version = U32(ttf, 0);
        if (version != 0x00010000 && version != 0x74727565) // 1.0, or "true"
        {
            throw new ArgumentException(notAFont + " Only TrueType outlines (glyf) are supported.", nameof(ttf));
        }

        int count = (ttf[4] << 8) | ttf[5];
        if (12 + count * 16 > ttf.Length)
        {
            throw new ArgumentException(notAFont, nameof(ttf));
        }

        var found = new HashSet<string>();
        for (int i = 0; i < count; i++)
        {
            int record = 12 + i * 16;
            string tag = System.Text.Encoding.ASCII.GetString(ttf, record, 4);
            uint offset = U32(ttf, record + 8), length = U32(ttf, record + 12);
            if (offset > (uint)ttf.Length || length > (uint)ttf.Length - offset)
            {
                throw new ArgumentException($"{notAFont} Its {tag} table lies outside the file.", nameof(ttf));
            }

            found.Add(tag);
        }

        foreach (string required in (string[])["cmap", "head", "hhea", "hmtx", "loca", "glyf", "maxp"])
        {
            if (!found.Contains(required))
            {
                throw new ArgumentException($"{notAFont} It has no {required} table.", nameof(ttf));
            }
        }
    }

    /// <summary>Releases the font file's pinned bytes.</summary>
    public void Dispose()
    {
        if (!disposed)
        {
            disposed = true;
            info.Dispose();
        }
    }
}
