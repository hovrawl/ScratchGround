using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using ScratchGround.Style;

namespace ScratchGround.Tests.Style;

/// <summary>
/// Writes the style checkpoints' pictures: a PNG encoder with no dependency (zlib from the base library, the chunks
/// and CRC written here), and the place the pictures go (<c>artifacts/style/</c> at the repository root, ignored by
/// Git).
/// </summary>
internal static class StyleArtefacts
{
    public static string Directory
    {
        get
        {
            string dir = Path.Combine(RepositoryRoot(), "artifacts", "style");
            System.IO.Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string Write(string name, PixelImage image)
    {
        string path = Path.Combine(Directory, name);
        File.WriteAllBytes(path, Png.Encode(image));
        return path;
    }

    public static string RepositoryRoot()
    {
        for (string? dir = AppContext.BaseDirectory; dir is not null; dir = Path.GetDirectoryName(dir))
        {
            if (File.Exists(Path.Combine(dir, "ScratchGround.slnx")))
            {
                return dir;
            }
        }

        throw new DirectoryNotFoundException("Could not locate ScratchGround.slnx.");
    }
}

/// <summary>A minimal PNG writer and reader for 8-bit RGBA, enough for test pictures.</summary>
internal static class Png
{
    private static readonly byte[] Signature = [137, 80, 78, 71, 13, 10, 26, 10];

    /// <summary>Encodes premultiplied BGRA as a straight-alpha RGBA PNG (PNG has no premultiplied form).</summary>
    public static byte[] Encode(PixelImage image)
    {
        ReadOnlySpan<byte> bgra = image.Pixels;
        int width = image.Width, height = image.Height;
        var raw = new byte[height * (1 + width * 4)];
        for (int y = 0; y < height; y++)
        {
            int row = y * (1 + width * 4);
            raw[row] = 0; // no filter
            for (int x = 0; x < width; x++)
            {
                int s = (y * width + x) * 4, d = row + 1 + x * 4;
                byte a = bgra[s + 3];
                raw[d] = Unpremultiply(bgra[s + 2], a);
                raw[d + 1] = Unpremultiply(bgra[s + 1], a);
                raw[d + 2] = Unpremultiply(bgra[s], a);
                raw[d + 3] = a;
            }
        }

        using var output = new MemoryStream();
        output.Write(Signature);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; // bit depth
        header[9] = 6; // RGBA
        WriteChunk(output, "IHDR", header);
        using (var compressed = new MemoryStream())
        {
            using (var zlib = new ZLibStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true))
            {
                zlib.Write(raw);
            }

            WriteChunk(output, "IDAT", compressed.ToArray());
        }

        WriteChunk(output, "IEND", []);
        return output.ToArray();
    }

    /// <summary>Reads the size of a PNG, checking its signature and the header chunk's CRC.</summary>
    public static (int Width, int Height) ReadSize(byte[] png)
    {
        Assert.True(png.AsSpan(0, 8).SequenceEqual(Signature), "Not a PNG signature.");
        int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(8));
        Assert.Equal("IHDR", Encoding.ASCII.GetString(png, 12, 4));
        uint crc = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16 + length));
        Assert.Equal(Crc32(png.AsSpan(12, 4 + length)), crc);
        return (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));
    }

    private static byte Unpremultiply(byte value, byte alpha) =>
        alpha == 0 ? (byte)0 : (byte)Math.Min(255, (value * 255 + alpha / 2) / alpha);

    private static void WriteChunk(Stream output, string type, byte[] data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        output.Write(number);
        byte[] typeAndData = [.. Encoding.ASCII.GetBytes(type), .. data];
        output.Write(typeAndData);
        BinaryPrimitives.WriteUInt32BigEndian(number, Crc32(typeAndData));
        output.Write(number);
    }

    private static uint Crc32(ReadOnlySpan<byte> bytes)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in bytes)
        {
            crc ^= b;
            for (int k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }

        return ~crc;
    }
}
