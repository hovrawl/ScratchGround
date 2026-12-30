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
/// <item><description><c>"SGAT"</c>, then a <c>ushort</c> format version (1) and a <c>ushort</c> 0.</description></item>
/// <item><description><c>int</c> page width, <c>int</c> page height, <c>int</c> entry count.</description></item>
/// <item><description>Per entry: recipe, role, state and size class as one <c>byte</c> each; scale as a <c>float</c>;
/// slicing as a <c>byte</c>; a <c>byte</c> of flags (1 = repeat across, 2 = repeat down); x, y, width and height as
/// <c>int</c>s; then slices, outset and content padding as four <c>short</c>s each (left, top, right, bottom).</description></item>
/// <item><description><c>int</c> length of the pixels, then the page's premultiplied BGRA pixels (rows top to bottom)
/// compressed with zlib.</description></item>
/// </list>
/// <para>It is not a PNG on purpose: the pixels are already premultiplied (PNG has no such form, so a PNG would need
/// converting and could round), the table travels with them, and reading it needs nothing but the base library.</para>
/// </remarks>
public sealed class StyleAtlas
{
    /// <summary>The format version <see cref="Write"/> writes and <see cref="Read"/> reads up to.</summary>
    public const ushort FormatVersion = 1;

    private static ReadOnlySpan<byte> Magic => "SGAT"u8;
    private readonly byte[] page;
    private readonly Dictionary<(StyleFrameKey, float), StyleAtlasEntry> byKey = [];
    private readonly Dictionary<StyleAtlasEntry, SlicedFrame> sliced = [];

    private StyleAtlas(int width, int height, byte[] page, IReadOnlyList<StyleAtlasEntry> entries)
    {
        PageWidth = width;
        PageHeight = height;
        this.page = page;
        Entries = entries;
        foreach (StyleAtlasEntry entry in entries)
        {
            byKey[(entry.Key, entry.Scale)] = entry;
        }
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

    /// <summary>Paints every frame a style file asks for, at every scale, and packs them.</summary>
    /// <param name="document">The style file.</param>
    /// <returns>The atlas.</returns>
    public static StyleAtlas Bake(StyleDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var frames = new List<PaintedFrame>();
        foreach (float scale in document.Scales)
        {
            foreach (StyleFrameKey key in document.FrameKeys())
            {
                frames.Add(StylePainter.Paint(key, document.Theme, scale));
            }
        }

        return Pack(frames);
    }

    /// <summary>Packs painted frames into one page, tallest first in rows, one pixel apart.</summary>
    /// <param name="frames">The frames.</param>
    /// <returns>The atlas.</returns>
    /// <exception cref="ArgumentException">There are no frames, or two share a key and scale.</exception>
    public static StyleAtlas Pack(IReadOnlyList<PaintedFrame> frames)
    {
        ArgumentNullException.ThrowIfNull(frames);
        if (frames.Count == 0)
        {
            throw new ArgumentException("An atlas needs at least one frame.", nameof(frames));
        }

        const int gap = 1;
        long area = frames.Sum(f => (long)(f.Image.Width + gap) * (f.Image.Height + gap));
        int pageWidth = Math.Max(frames.Max(f => f.Image.Width), (int)Math.Ceiling(Math.Sqrt(area * 1.15)));
        var order = Enumerable.Range(0, frames.Count)
            .OrderByDescending(i => frames[i].Image.Height).ThenBy(i => i).ToArray();
        var positions = new (int X, int Y)[frames.Count];
        int x = 0, y = 0, rowHeight = 0;
        foreach (int i in order)
        {
            PixelImage image = frames[i].Image;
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
            ReadOnlySpan<byte> pixels = f.Image.Pixels;
            for (int row = 0; row < f.Image.Height; row++)
            {
                pixels.Slice(row * f.Image.Width * 4, f.Image.Width * 4)
                    .CopyTo(page.AsSpan(((py + row) * pageWidth + px) * 4));
            }

            entries.Add(new StyleAtlasEntry(f.Key, f.Scale, f.Slicing, px, py, f.Image.Width, f.Image.Height, f.Slices,
                f.Outset, f.ContentPadding, f.TileX, f.TileY));
        }

        return new StyleAtlas(pageWidth, pageHeight, page, entries);
    }

    /// <summary>Finds a frame painted for <paramref name="scale"/>, or else the nearest denser one, or else the densest.</summary>
    /// <param name="key">The frame.</param>
    /// <param name="scale">The density it will be drawn at.</param>
    /// <param name="frame">The frame, cut and ready to draw; the same instance on every call.</param>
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
            var bytes = new byte[best.Width * best.Height * 4];
            for (int row = 0; row < best.Height; row++)
            {
                page.AsSpan(((best.Y + row) * PageWidth + best.X) * 4, best.Width * 4).CopyTo(bytes.AsSpan(row * best.Width * 4));
            }

            frame = new SlicedFrame(best.Key, new PixelImage(best.Width, best.Height, bytes), best.Scale, best.Slicing,
                best.Slices, best.Outset, best.ContentPadding, best.TileX, best.TileY);
            sliced[best] = frame;
        }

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

        return new StyleAtlas(width, height, page, entries);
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
