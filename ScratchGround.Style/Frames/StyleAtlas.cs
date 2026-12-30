using System.Buffers.Binary;
using System.IO.Compression;

namespace ScratchGround.Style;

/// <summary>Where one frame sits in an atlas page, and how to draw it.</summary>
/// <param name="Key">What it is.</param>
/// <param name="Scale">The pixel density it was painted for.</param>
/// <param name="Slicing">How it is cut.</param>
/// <param name="X">Its left in the page, in pixels.</param>
/// <param name="Y">Its top in the page.</param>
/// <param name="Width">Its width.</param>
/// <param name="Height">Its height.</param>
/// <param name="Slices">Nine-slice insets, in pixels.</param>
/// <param name="Outset">Shadow room past the component, in pixels.</param>
/// <param name="ContentPadding">Where content goes inside the component, in pixels.</param>
/// <param name="TileX">Repeat the middle across.</param>
/// <param name="TileY">Repeat the middle down.</param>
public sealed record StyleAtlasEntry(
    StyleFrameKey Key,
    float Scale,
    StyleSlicing Slicing,
    int X,
    int Y,
    int Width,
    int Height,
    PixelInsets Slices,
    PixelInsets Outset,
    PixelInsets ContentPadding,
    bool TileX,
    bool TileY);

/// <summary>
/// Many painted frames packed into one picture (a page), with a table of where each one is: what a style file
/// bakes to, and what an app ships and loads instead of painting at startup.
/// </summary>
/// <remarks>
/// <para><b>File format</b> (all numbers little-endian):</para>
/// <list type="number">
/// <item><description><c>"SGAT"</c>, then a <c>ushort</c> format version (3) and a <c>ushort</c> 0.</description></item>
/// <item><description>(Version 3.) 32 bytes: the SHA-256 of what it was baked from (<see cref="SourceHash"/>), or
/// zeros.</description></item>
/// <item><description><c>int</c> page width, <c>int</c> page height, <c>int</c> entry count.</description></item>
/// <item><description>Per entry: recipe, role, state and size class as one <c>byte</c> each; scale as a <c>float</c>;
/// slicing as a <c>byte</c>; a <c>byte</c> of flags (1 = repeat across, 2 = repeat down); x, y, width and height as
/// <c>int</c>s; then slices, outset and content padding as four <c>short</c>s each (left, top, right, bottom).</description></item>
/// <item><description>(Version 2.) <c>int</c> glyph set count; per set: name (<c>ushort</c> byte length, UTF-8),
/// then size, scale, ascent, descent, cap height and line height as <c>float</c>s (logical units); <c>int</c> glyph
/// count, and per glyph its code point (<c>int</c>), a <c>byte</c> 1 when it has a picture followed by its x, y,
/// width and height in the page (<c>int</c>s), then its x offset, y offset and advance (<c>float</c>s); <c>int</c>
/// kerning pair count and per pair two code points and the adjustment; <c>int</c> missing count and the missing code
/// points.</description></item>
/// <item><description><c>int</c> length of the pixels, then the page's premultiplied BGRA pixels (rows top to bottom)
/// compressed with zlib.</description></item>
/// </list>
/// <para>It is not a PNG on purpose: the pixels are already premultiplied (PNG has no such form, so a PNG would need
/// converting and could round), the table travels with them, and reading it needs nothing but the base library.</para>
/// </remarks>
public sealed class StyleAtlas
{
    /// <summary>The format version <see cref="Write"/> writes and <see cref="Read"/> reads up to.</summary>
    /// <remarks>Version 2 added glyph sets and version 3 the source hash; older files are still read.</remarks>
    public const ushort FormatVersion = 3;

    private static ReadOnlySpan<byte> Magic => "SGAT"u8;
    private readonly byte[] page;
    private readonly Dictionary<(StyleFrameKey, float), StyleAtlasEntry> byKey = [];
    private readonly Dictionary<StyleAtlasEntry, SlicedFrame> sliced = [];
    private readonly Dictionary<(StyleAtlasEntry Entry, float PixelScale), SlicedFrame> snapped = [];
    private readonly IReadOnlyList<PlacedGlyphSet> glyphSets;

    private StyleAtlas(int width, int height, byte[] page, IReadOnlyList<StyleAtlasEntry> entries,
        IReadOnlyList<PlacedGlyphSet> glyphSets)
    {
        PageWidth = width;
        PageHeight = height;
        this.page = page;
        Entries = entries;
        this.glyphSets = glyphSets;
        GlyphSets = [.. glyphSets.Select(g => g.Set)];
        foreach (StyleAtlasEntry entry in entries)
        {
            byKey[(entry.Key, entry.Scale)] = entry;
        }
    }

    /// <summary>Every baked glyph set, in the order they were added.</summary>
    public IReadOnlyList<BakedGlyphSet> GlyphSets { get; }

    /// <summary>The SHA-256 of the style file, fonts and painter version it was baked from (see
    /// <see cref="StyleBake.ComputeHash"/>), so a stale atlas can be found; empty when unknown.</summary>
    public IReadOnlyList<byte> SourceHash { get; private set; } = [];

    /// <summary>The same atlas marked with the hash of what it was baked from.</summary>
    /// <param name="hash">32 bytes.</param>
    /// <returns>This atlas.</returns>
    /// <exception cref="ArgumentException">The hash is not 32 bytes.</exception>
    public StyleAtlas WithSourceHash(IReadOnlyList<byte> hash)
    {
        ArgumentNullException.ThrowIfNull(hash);
        if (hash.Count != 32)
        {
            throw new ArgumentException("A source hash is 32 bytes (SHA-256).", nameof(hash));
        }

        SourceHash = [.. hash];
        return this;
    }

    /// <summary>The page's width in pixels.</summary>
    public int PageWidth { get; }
    /// <summary>The page's height in pixels.</summary>
    public int PageHeight { get; }
    /// <summary>Every frame, in the order they were added.</summary>
    public IReadOnlyList<StyleAtlasEntry> Entries { get; }

    /// <summary>The page as a picture, for checking what was baked.</summary>
    /// <returns>A new image of the whole page.</returns>
    public PixelImage PageImage() => new(PageWidth, PageHeight, page);

    /// <summary>Paints every frame a style file asks for, and bakes its glyph sets, at every scale, and packs them.</summary>
    /// <param name="document">The style file.</param>
    /// <param name="readFont">Reads a font file named in the style file's fonts (its <c>File</c>) and returns its
    /// bytes; needed only when the file has glyph sets.</param>
    /// <returns>The atlas.</returns>
    /// <exception cref="InvalidOperationException">A glyph set names a font the file doesn't list, or there is text
    /// but no <paramref name="readFont"/>.</exception>
    public static StyleAtlas Bake(StyleDocument document, Func<string, byte[]>? readFont = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var frames = new List<PaintedFrame>();
        var sets = new List<BakedGlyphSet>();
        var fonts = new Dictionary<string, StyleFont>();
        try
        {
            foreach (float scale in document.Scales)
            {
                foreach (StyleFrameKey key in document.FrameKeys())
                {
                    frames.Add(StylePainter.Paint(key, document.Theme, scale));
                }

                foreach (StyleGlyphSetEntry text in document.Text ?? [])
                {
                    if (!fonts.TryGetValue(text.Font, out StyleFont? font))
                    {
                        StyleFontEntry entry = document.Fonts?.FirstOrDefault(f => f.Name == text.Font)
                            ?? throw new InvalidOperationException($"The glyph set '{text.Name}' uses the font '{text.Font}', which the style file doesn't list.");
                        if (readFont is null)
                        {
                            throw new InvalidOperationException("The style file has glyph sets; pass a way to read its fonts.");
                        }

                        font = new StyleFont(readFont(entry.File));
                        fonts[text.Font] = font;
                    }

                    sets.Add(GlyphBaker.Bake(font, text.Name, text.Characters ?? GlyphBaker.Ascii, text.Size,
                        text.ResolveStyle(document.Theme), scale));
                }
            }
        }
        finally
        {
            foreach (StyleFont font in fonts.Values)
            {
                font.Dispose();
            }
        }

        return Pack(frames, sets);
    }

    /// <summary>Packs painted frames and baked glyph sets into one page, tallest first in rows, one pixel apart.</summary>
    /// <param name="frames">The frames.</param>
    /// <param name="glyphSets">The glyph sets; null for none.</param>
    /// <returns>The atlas.</returns>
    /// <exception cref="ArgumentException">There is nothing to pack, or two frames (or two glyph sets) share a key (or
    /// name) and scale.</exception>
    public static StyleAtlas Pack(IReadOnlyList<PaintedFrame> frames, IReadOnlyList<BakedGlyphSet>? glyphSets = null)
    {
        ArgumentNullException.ThrowIfNull(frames);
        glyphSets ??= [];
        var images = new List<PixelImage>(frames.Select(f => f.Image));
        foreach (BakedGlyphSet set in glyphSets)
        {
            images.AddRange(set.Glyphs.Values.Where(g => g.Image is not null).OrderBy(g => g.Codepoint).Select(g => g.Image!));
        }

        if (images.Count == 0)
        {
            throw new ArgumentException("An atlas needs at least one frame or glyph.", nameof(frames));
        }

        const int gap = 1;
        long area = images.Sum(f => (long)(f.Width + gap) * (f.Height + gap));
        int pageWidth = Math.Max(images.Max(f => f.Width), (int)Math.Ceiling(Math.Sqrt(area * 1.15)));
        var order = Enumerable.Range(0, images.Count)
            .OrderByDescending(i => images[i].Height).ThenBy(i => i).ToArray();
        var positions = new (int X, int Y)[images.Count];
        int x = 0, y = 0, rowHeight = 0;
        foreach (int i in order)
        {
            PixelImage image = images[i];
            if (x + image.Width > pageWidth)
            {
                x = 0;
                y += rowHeight + gap;
                rowHeight = 0;
            }

            positions[i] = (x, y);
            x += image.Width + gap;
            rowHeight = Math.Max(rowHeight, image.Height);
        }

        int pageHeight = y + rowHeight;
        var page = new byte[pageWidth * pageHeight * 4];
        for (int i = 0; i < images.Count; i++)
        {
            Blit(images[i], page, pageWidth, positions[i].X, positions[i].Y);
        }

        var entries = new List<StyleAtlasEntry>(frames.Count);
        var seen = new HashSet<(StyleFrameKey, float)>();
        for (int i = 0; i < frames.Count; i++)
        {
            PaintedFrame f = frames[i];
            if (!seen.Add((f.Key, f.Scale)))
            {
                throw new ArgumentException($"{f.Key} at {f.Scale}x is in the list twice.", nameof(frames));
            }

            (int px, int py) = positions[i];
            entries.Add(new StyleAtlasEntry(f.Key, f.Scale, f.Slicing, px, py, f.Image.Width, f.Image.Height, f.Slices,
                f.Outset, f.ContentPadding, f.TileX, f.TileY));
        }

        var placed = new List<PlacedGlyphSet>(glyphSets.Count);
        var seenSets = new HashSet<(string, float)>();
        int next = frames.Count;
        foreach (BakedGlyphSet set in glyphSets)
        {
            if (!seenSets.Add((set.Name, set.Scale)))
            {
                throw new ArgumentException($"The glyph set '{set.Name}' at {set.Scale}x is in the list twice.", nameof(glyphSets));
            }

            var where = new Dictionary<int, (int, int)>();
            foreach (BakedGlyph glyph in set.Glyphs.Values.Where(g => g.Image is not null).OrderBy(g => g.Codepoint))
            {
                where[glyph.Codepoint] = positions[next++];
            }

            placed.Add(new PlacedGlyphSet(set, where));
        }

        return new StyleAtlas(pageWidth, pageHeight, page, entries, placed);
    }

    /// <summary>Finds a glyph set baked for <paramref name="scale"/>, or else the nearest denser one, or else the densest.</summary>
    /// <param name="name">The set's name.</param>
    /// <param name="scale">The density it will be drawn at.</param>
    /// <param name="set">The set.</param>
    /// <returns>Whether the atlas has a set of that name at any scale.</returns>
    public bool TryGetGlyphSet(string name, float scale, out BakedGlyphSet set)
    {
        BakedGlyphSet? denser = null, densest = null;
        foreach (BakedGlyphSet candidate in GlyphSets)
        {
            if (candidate.Name != name)
            {
                continue;
            }

            if (candidate.Scale >= scale && (denser is null || candidate.Scale < denser.Scale))
            {
                denser = candidate;
            }

            if (densest is null || candidate.Scale > densest.Scale)
            {
                densest = candidate;
            }
        }

        set = (denser ?? densest)!;
        return set is not null;
    }

    private static void Blit(PixelImage image, byte[] page, int pageWidth, int x, int y)
    {
        ReadOnlySpan<byte> pixels = image.Pixels;
        for (int row = 0; row < image.Height; row++)
        {
            pixels.Slice(row * image.Width * 4, image.Width * 4).CopyTo(page.AsSpan(((y + row) * pageWidth + x) * 4));
        }
    }

    private PixelImage Cut(int x, int y, int width, int height)
    {
        var bytes = new byte[width * height * 4];
        for (int row = 0; row < height; row++)
        {
            page.AsSpan(((y + row) * PageWidth + x) * 4, width * 4).CopyTo(bytes.AsSpan(row * width * 4));
        }

        return new PixelImage(width, height, bytes);
    }

    /// <summary>A baked glyph set and where its glyphs sit in the page.</summary>
    private sealed record PlacedGlyphSet(BakedGlyphSet Set, IReadOnlyDictionary<int, (int X, int Y)> Positions);

    /// <summary>Finds a frame painted for <paramref name="scale"/>, or else the nearest denser one, or else the densest.</summary>
    /// <param name="key">The frame.</param>
    /// <param name="scale">The density it will be drawn at.</param>
    /// <param name="frame">The frame, cut and ready to draw and snapped to <paramref name="scale"/>'s pixels; its pieces are
    /// the same instances on every call, so a host uploads them once.</param>
    /// <returns>Whether the atlas has the frame at any scale.</returns>
    public bool TryGetFrame(StyleFrameKey key, float scale, out SlicedFrame frame)
    {
        if (!byKey.TryGetValue((key, scale), out StyleAtlasEntry? best))
        {
            StyleAtlasEntry? denser = null, densest = null;
            foreach (StyleAtlasEntry entry in Entries)
            {
                if (entry.Key != key)
                {
                    continue;
                }

                if (entry.Scale >= scale && (denser is null || entry.Scale < denser.Scale))
                {
                    denser = entry;
                }

                if (densest is null || entry.Scale > densest.Scale)
                {
                    densest = entry;
                }
            }

            best = denser ?? densest;
        }

        if (best is null)
        {
            frame = null!;
            return false;
        }

        if (!sliced.TryGetValue(best, out frame!))
        {
            frame = new SlicedFrame(best.Key, Cut(best.X, best.Y, best.Width, best.Height), best.Scale, best.Slicing,
                best.Slices, best.Outset, best.ContentPadding, best.TileX, best.TileY);
            sliced[best] = frame;
        }

        if (!snapped.TryGetValue((best, scale), out SlicedFrame? forScale))
        {
            snapped[(best, scale)] = forScale = frame.ForPixelScale(scale);
        }

        frame = forScale;
        return true;
    }

    /// <summary>Writes the atlas in the format described on <see cref="StyleAtlas"/>.</summary>
    /// <param name="output">Where to write.</param>
    public void Write(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        using var writer = new BinaryWriter(output, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write(Magic);
        writer.Write(FormatVersion);
        writer.Write((ushort)0);
        var hash = new byte[32];
        for (int i = 0; i < SourceHash.Count; i++)
        {
            hash[i] = SourceHash[i];
        }

        writer.Write(hash);
        writer.Write(PageWidth);
        writer.Write(PageHeight);
        writer.Write(Entries.Count);
        foreach (StyleAtlasEntry e in Entries)
        {
            writer.Write((byte)e.Key.Recipe);
            writer.Write((byte)e.Key.Role);
            writer.Write((byte)e.Key.State);
            writer.Write((byte)e.Key.Size);
            writer.Write(e.Scale);
            writer.Write((byte)e.Slicing);
            writer.Write((byte)((e.TileX ? 1 : 0) | (e.TileY ? 2 : 0)));
            writer.Write(e.X);
            writer.Write(e.Y);
            writer.Write(e.Width);
            writer.Write(e.Height);
            WriteInsets(writer, e.Slices);
            WriteInsets(writer, e.Outset);
            WriteInsets(writer, e.ContentPadding);
        }

        writer.Write(glyphSets.Count);
        foreach (PlacedGlyphSet placed in glyphSets)
        {
            BakedGlyphSet set = placed.Set;
            byte[] name = System.Text.Encoding.UTF8.GetBytes(set.Name);
            writer.Write(checked((ushort)name.Length));
            writer.Write(name);
            writer.Write(set.Size);
            writer.Write(set.Scale);
            writer.Write(set.Ascent);
            writer.Write(set.Descent);
            writer.Write(set.CapHeight);
            writer.Write(set.LineHeight);
            writer.Write(set.Glyphs.Count);
            foreach (BakedGlyph glyph in set.Glyphs.Values.OrderBy(g => g.Codepoint))
            {
                writer.Write(glyph.Codepoint);
                writer.Write((byte)(glyph.Image is null ? 0 : 1));
                if (glyph.Image is { } image)
                {
                    (int gx, int gy) = placed.Positions[glyph.Codepoint];
                    writer.Write(gx);
                    writer.Write(gy);
                    writer.Write(image.Width);
                    writer.Write(image.Height);
                }

                writer.Write(glyph.OffsetX);
                writer.Write(glyph.OffsetY);
                writer.Write(glyph.Advance);
            }

            writer.Write(set.Kerning.Count);
            foreach (KeyValuePair<(int Left, int Right), float> pair in set.Kerning.OrderBy(p => p.Key.Left).ThenBy(p => p.Key.Right))
            {
                writer.Write(pair.Key.Left);
                writer.Write(pair.Key.Right);
                writer.Write(pair.Value);
            }

            writer.Write(set.Missing.Count);
            foreach (int codepoint in set.Missing)
            {
                writer.Write(codepoint);
            }
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(page);
        }

        writer.Write((int)compressed.Length);
        writer.Write(compressed.GetBuffer(), 0, (int)compressed.Length);
    }

    /// <summary>The atlas as bytes in its file format.</summary>
    /// <returns>The bytes.</returns>
    public byte[] ToBytes()
    {
        using var stream = new MemoryStream();
        Write(stream);
        return stream.ToArray();
    }

    /// <summary>Reads an atlas written by <see cref="Write"/>.</summary>
    /// <param name="bytes">The file's bytes.</param>
    /// <returns>The atlas.</returns>
    /// <exception cref="InvalidDataException">The bytes are not an atlas, are from a newer version, or are cut short.</exception>
    public static StyleAtlas Read(ReadOnlySpan<byte> bytes)
    {
        try
        {
            return ReadCore(bytes);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            throw new InvalidDataException("The atlas file is cut short or damaged.", exception);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException("The atlas file is damaged.", exception);
        }
        catch (EndOfStreamException exception)
        {
            throw new InvalidDataException("The atlas pixels are cut short.", exception);
        }
    }

    private static StyleAtlas ReadCore(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 20 || !bytes[..4].SequenceEqual(Magic))
        {
            throw new InvalidDataException("This is not a style atlas (it doesn't start with SGAT).");
        }

        int at = 4;
        ushort version = BinaryPrimitives.ReadUInt16LittleEndian(bytes[at..]);
        if (version > FormatVersion)
        {
            throw new InvalidDataException($"The atlas is format version {version}; this library reads up to {FormatVersion}.");
        }

        at += 4;
        byte[] sourceHash = [];
        if (version >= 3)
        {
            byte[] stored = bytes.Slice(at, 32).ToArray();
            at += 32;
            sourceHash = stored.All(b => b == 0) ? [] : stored;
        }

        int width = Int(bytes, ref at), height = Int(bytes, ref at), count = Int(bytes, ref at);
        if (width <= 0 || height <= 0 || count < 0 || (long)width * height > int.MaxValue / 4)
        {
            throw new InvalidDataException("The atlas page size is not valid.");
        }

        var entries = new List<StyleAtlasEntry>(Math.Min(count, 4096));
        for (int i = 0; i < count; i++)
        {
            var key = new StyleFrameKey((StyleRecipeKind)bytes[at], (StyleRole)bytes[at + 1], (StyleState)bytes[at + 2],
                (StyleSizeClass)bytes[at + 3]);
            at += 4;
            float scale = BinaryPrimitives.ReadSingleLittleEndian(bytes[at..]);
            at += 4;
            var slicing = (StyleSlicing)bytes[at];
            byte flags = bytes[at + 1];
            at += 2;
            int x = Int(bytes, ref at), y = Int(bytes, ref at), w = Int(bytes, ref at), h = Int(bytes, ref at);
            if (x < 0 || y < 0 || w <= 0 || h <= 0 || x + w > width || y + h > height)
            {
                throw new InvalidDataException($"Entry {i} lies outside the page.");
            }

            entries.Add(new StyleAtlasEntry(key, scale, slicing, x, y, w, h, Insets(bytes, ref at), Insets(bytes, ref at),
                Insets(bytes, ref at), (flags & 1) != 0, (flags & 2) != 0));
        }

        var pendingSets = new List<(BakedGlyphSet Set, Dictionary<int, (int X, int Y, int W, int H)> Rects)>();
        if (version >= 2)
        {
            int setCount = Int(bytes, ref at);
            for (int s = 0; s < setCount; s++)
            {
                int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes[at..]);
                at += 2;
                string name = System.Text.Encoding.UTF8.GetString(bytes.Slice(at, nameLength));
                at += nameLength;
                float size = Float(bytes, ref at), scale = Float(bytes, ref at), ascent = Float(bytes, ref at);
                float descent = Float(bytes, ref at), capHeight = Float(bytes, ref at), lineHeight = Float(bytes, ref at);
                int glyphCount = Int(bytes, ref at);
                var glyphs = new Dictionary<int, BakedGlyph>();
                var rects = new Dictionary<int, (int, int, int, int)>();
                for (int g = 0; g < glyphCount; g++)
                {
                    int codepoint = Int(bytes, ref at);
                    bool hasImage = bytes[at++] != 0;
                    if (hasImage)
                    {
                        int x = Int(bytes, ref at), y = Int(bytes, ref at), w = Int(bytes, ref at), h = Int(bytes, ref at);
                        if (x < 0 || y < 0 || w <= 0 || h <= 0 || x + w > width || y + h > height)
                        {
                            throw new InvalidDataException($"A glyph of '{name}' lies outside the page.");
                        }

                        rects[codepoint] = (x, y, w, h);
                    }

                    glyphs[codepoint] = new BakedGlyph(codepoint, null, Float(bytes, ref at), Float(bytes, ref at), Float(bytes, ref at));
                }

                int kernCount = Int(bytes, ref at);
                var kerning = new Dictionary<(int, int), float>();
                for (int k = 0; k < kernCount; k++)
                {
                    int left = Int(bytes, ref at), right = Int(bytes, ref at);
                    kerning[(left, right)] = Float(bytes, ref at);
                }

                int missingCount = Int(bytes, ref at);
                var missing = new List<int>();
                for (int m = 0; m < missingCount; m++)
                {
                    missing.Add(Int(bytes, ref at));
                }

                pendingSets.Add((new BakedGlyphSet(name, size, scale, ascent, descent, capHeight, lineHeight, glyphs,
                    kerning, missing), rects));
            }
        }

        int length = Int(bytes, ref at);
        if (length < 0 || at + length > bytes.Length)
        {
            throw new InvalidDataException("The atlas pixels are cut short.");
        }

        var page = new byte[width * height * 4];
        using (var input = new MemoryStream(bytes.Slice(at, length).ToArray()))
        using (var zlib = new ZLibStream(input, CompressionMode.Decompress))
        {
            zlib.ReadExactly(page);
        }

        // Glyph pictures are small and few, so cut them now and keep them, like a freshly baked set.
        var placed = new List<PlacedGlyphSet>(pendingSets.Count);
        foreach ((BakedGlyphSet set, Dictionary<int, (int X, int Y, int W, int H)> rects) in pendingSets)
        {
            var glyphs = new Dictionary<int, BakedGlyph>();
            foreach (BakedGlyph glyph in set.Glyphs.Values)
            {
                glyphs[glyph.Codepoint] = rects.TryGetValue(glyph.Codepoint, out var r)
                    ? glyph with { Image = CutFrom(page, width, r.X, r.Y, r.W, r.H) }
                    : glyph;
            }

            placed.Add(new PlacedGlyphSet(set with { Glyphs = glyphs },
                rects.ToDictionary(p => p.Key, p => (p.Value.X, p.Value.Y))));
        }

        var atlas = new StyleAtlas(width, height, page, entries, placed);
        if (sourceHash.Length == 32)
        {
            atlas.WithSourceHash(sourceHash);
        }

        return atlas;
    }

    private static PixelImage CutFrom(byte[] page, int pageWidth, int x, int y, int width, int height)
    {
        var bytes = new byte[width * height * 4];
        for (int row = 0; row < height; row++)
        {
            page.AsSpan(((y + row) * pageWidth + x) * 4, width * 4).CopyTo(bytes.AsSpan(row * width * 4));
        }

        return new PixelImage(width, height, bytes);
    }

    private static float Float(ReadOnlySpan<byte> bytes, ref int at)
    {
        float value = BinaryPrimitives.ReadSingleLittleEndian(bytes[at..]);
        at += 4;
        return value;
    }

    private static int Int(ReadOnlySpan<byte> bytes, ref int at)
    {
        int value = BinaryPrimitives.ReadInt32LittleEndian(bytes[at..]);
        at += 4;
        return value;
    }

    private static PixelInsets Insets(ReadOnlySpan<byte> bytes, ref int at)
    {
        var insets = new PixelInsets(
            BinaryPrimitives.ReadInt16LittleEndian(bytes[at..]), BinaryPrimitives.ReadInt16LittleEndian(bytes[(at + 2)..]),
            BinaryPrimitives.ReadInt16LittleEndian(bytes[(at + 4)..]), BinaryPrimitives.ReadInt16LittleEndian(bytes[(at + 6)..]));
        at += 8;
        return insets;
    }

    private static void WriteInsets(BinaryWriter writer, PixelInsets insets)
    {
        writer.Write(checked((short)insets.Left));
        writer.Write(checked((short)insets.Top));
        writer.Write(checked((short)insets.Right));
        writer.Write(checked((short)insets.Bottom));
    }
}
