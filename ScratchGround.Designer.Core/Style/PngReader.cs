using System.Buffers.Binary;
using System.IO.Compression;

namespace ScratchGround.Designer.Style;

/// <summary>
/// Reads a PNG into a premultiplied BGRA <see cref="PixelImage"/>, for reference pictures shown beside the Style Studio's
/// gallery.
/// </summary>
/// <remarks>
/// The Designer has no image decoder that works on every host, and a reference picture only has to be looked at, so
/// this reads the common PNGs only: 8 bits per channel, grey, grey with alpha, RGB, RGBA or a palette, not interlaced.
/// Anything else is refused with a message. Pictures larger than <see cref="MaxPixels"/> are refused too.
/// </remarks>
internal static class PngReader
{
    /// <summary>The most pixels a reference picture may have (about 4096 by 4096).</summary>
    internal const int MaxPixels = 16_777_216;

    private static ReadOnlySpan<byte> Signature => [137, 80, 78, 71, 13, 10, 26, 10];

    /// <summary>Reads a PNG.</summary>
    /// <param name="png">The file's bytes.</param>
    /// <returns>The picture.</returns>
    /// <exception cref="InvalidDataException">It isn't a PNG this reader handles.</exception>
    internal static PixelImage Read(byte[] png)
    {
        ArgumentNullException.ThrowIfNull(png);
        if (png.Length < 33 || !png.AsSpan(0, 8).SequenceEqual(Signature))
        {
            throw new InvalidDataException("This isn't a PNG file.");
        }

        int width = 0, height = 0, bitDepth = 0, colorType = -1, interlace = 0;
        byte[]? palette = null;
        byte[]? paletteAlpha = null;
        using var compressed = new MemoryStream();
        int at = 8;
        while (at + 8 <= png.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
            string type = System.Text.Encoding.ASCII.GetString(png, at + 4, 4);
            if (length < 0 || at + 12 + (long)length > png.Length)
            {
                throw new InvalidDataException("The PNG is cut short.");
            }

            ReadOnlySpan<byte> data = png.AsSpan(at + 8, length);
            switch (type)
            {
                case "IHDR":
                    width = BinaryPrimitives.ReadInt32BigEndian(data);
                    height = BinaryPrimitives.ReadInt32BigEndian(data[4..]);
                    bitDepth = data[8];
                    colorType = data[9];
                    interlace = data[12];
                    break;
                case "PLTE":
                    palette = data.ToArray();
                    break;
                case "tRNS":
                    paletteAlpha = data.ToArray();
                    break;
                case "IDAT":
                    compressed.Write(data);
                    break;
            }

            at += 12 + length;
            if (type == "IEND")
            {
                break;
            }
        }

        int channels = colorType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => 0 };
        if (width <= 0 || height <= 0 || (long)width * height > MaxPixels)
        {
            throw new InvalidDataException("The PNG is empty or too large for a reference picture.");
        }

        if (bitDepth != 8 || channels == 0 || interlace != 0 || (colorType == 3 && palette is null))
        {
            throw new InvalidDataException("Only 8-bit, non-interlaced PNGs can be shown; save it again as a plain RGBA PNG.");
        }

        int stride = width * channels;
        var raw = new byte[(long)(stride + 1) * height];
        compressed.Position = 0;
        using (var inflate = new ZLibStream(compressed, CompressionMode.Decompress))
        {
            inflate.ReadExactly(raw);
        }

        var pixels = new byte[width * height * 4];
        var previous = new byte[stride];
        var line = new byte[stride];
        for (int y = 0; y < height; y++)
        {
            int row = y * (stride + 1);
            byte filter = raw[row];
            raw.AsSpan(row + 1, stride).CopyTo(line);
            Unfilter(filter, line, previous, channels);
            for (int x = 0; x < width; x++)
            {
                int p = x * channels;
                byte r, g, b, a = 255;
                switch (colorType)
                {
                    case 0:
                        r = g = b = line[p];
                        break;
                    case 4:
                        r = g = b = line[p];
                        a = line[p + 1];
                        break;
                    case 2:
                        (r, g, b) = (line[p], line[p + 1], line[p + 2]);
                        break;
                    case 6:
                        (r, g, b, a) = (line[p], line[p + 1], line[p + 2], line[p + 3]);
                        break;
                    default:
                        int i = line[p];
                        if (i * 3 + 2 >= palette!.Length)
                        {
                            throw new InvalidDataException("The PNG's palette is too short.");
                        }

                        (r, g, b) = (palette[i * 3], palette[i * 3 + 1], palette[i * 3 + 2]);
                        a = paletteAlpha is not null && i < paletteAlpha.Length ? paletteAlpha[i] : (byte)255;
                        break;
                }

                int o = (y * width + x) * 4;
                pixels[o] = (byte)((b * a + 127) / 255);
                pixels[o + 1] = (byte)((g * a + 127) / 255);
                pixels[o + 2] = (byte)((r * a + 127) / 255);
                pixels[o + 3] = a;
            }

            (previous, line) = (line, previous);
        }

        return new PixelImage(width, height, pixels);
    }

    private static void Unfilter(byte filter, byte[] line, byte[] previous, int bpp)
    {
        for (int i = 0; i < line.Length; i++)
        {
            int left = i >= bpp ? line[i - bpp] : 0;
            int up = previous[i];
            int upLeft = i >= bpp ? previous[i - bpp] : 0;
            line[i] = filter switch
            {
                0 => line[i],
                1 => (byte)(line[i] + left),
                2 => (byte)(line[i] + up),
                3 => (byte)(line[i] + ((left + up) >> 1)),
                4 => (byte)(line[i] + Paeth(left, up, upLeft)),
                _ => throw new InvalidDataException("The PNG has an unknown row filter."),
            };
        }
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}
