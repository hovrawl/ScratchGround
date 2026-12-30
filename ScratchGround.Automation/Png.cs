using System.Buffers.Binary;
using System.IO.Compression;

namespace ScratchGround.Automation;

/// <summary>A picture as rows of RGBA bytes, and the little of the PNG format needed to keep one: 8 bits a channel, with
/// or without alpha, not interlaced. That is what browsers and the Windows host write.</summary>
internal sealed record Png(int Width, int Height, byte[] Rgba)
{
    private static ReadOnlySpan<byte> Signature => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    internal static Png Decode(ReadOnlySpan<byte> file)
    {
        if (!file.StartsWith(Signature))
        {
            throw new InvalidDataException("The picture isn't a PNG.");
        }

        int width = 0, height = 0, channels = 0;
        using var packed = new MemoryStream();
        for (int at = Signature.Length; at + 12 <= file.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(file[at..]);
            ReadOnlySpan<byte> type = file.Slice(at + 4, 4), data = file.Slice(at + 8, length);
            if (type.SequenceEqual("IHDR"u8))
            {
                width = BinaryPrimitives.ReadInt32BigEndian(data);
                height = BinaryPrimitives.ReadInt32BigEndian(data[4..]);
                channels = data[9] switch { 2 => 3, 6 => 4, _ => 0 };
                if (data[8] != 8 || channels == 0 || data[12] != 0)
                {
                    throw new InvalidDataException("The PNG must have 8 bits a channel, be RGB or RGBA, and not be interlaced.");
                }
            }
            else if (type.SequenceEqual("IDAT"u8))
            {
                packed.Write(data);
            }

            at += length + 12;
        }

        packed.Position = 0;
        int stride = width * channels;
        byte[] rgba = new byte[width * height * 4];
        byte[] row = new byte[stride], above = new byte[stride];
        using var pixels = new ZLibStream(packed, CompressionMode.Decompress);
        for (int y = 0; y < height; y++)
        {
            int filter = pixels.ReadByte();
            pixels.ReadExactly(row);
            Unfilter(filter, row, above, channels);
            for (int x = 0; x < width; x++)
            {
                int to = (y * width + x) * 4, from = x * channels;
                (rgba[to], rgba[to + 1], rgba[to + 2]) = (row[from], row[from + 1], row[from + 2]);
                rgba[to + 3] = channels == 4 ? row[from + 3] : (byte)255;
            }

            (row, above) = (above, row);
        }

        return new Png(width, height, rgba);
    }

    internal byte[] Encode()
    {
        using var packed = new MemoryStream();
        using (var pixels = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            for (int y = 0; y < Height; y++)
            {
                pixels.WriteByte(0);
                pixels.Write(Rgba, y * Width * 4, Width * 4);
            }
        }

        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), Height);
        (header[8], header[9]) = (8, 6);
        using var file = new MemoryStream();
        file.Write(Signature);
        Chunk(file, "IHDR"u8, header);
        Chunk(file, "IDAT"u8, packed.ToArray());
        Chunk(file, "IEND"u8, []);
        return file.ToArray();
    }

    private static void Unfilter(int filter, byte[] row, byte[] above, int channels)
    {
        if (filter is < 0 or > 4)
        {
            throw new InvalidDataException("The PNG is damaged.");
        }

        for (int at = 0; at < row.Length && filter != 0; at++)
        {
            int left = at >= channels ? row[at - channels] : 0;
            int corner = at >= channels ? above[at - channels] : 0;
            row[at] += (byte)(filter switch
            {
                1 => left,
                2 => above[at],
                3 => (left + above[at]) / 2,
                _ => Paeth(left, above[at], corner)
            });
        }
    }

    private static int Paeth(int left, int up, int corner)
    {
        int guess = left + up - corner;
        int toLeft = Math.Abs(guess - left), toUp = Math.Abs(guess - up), toCorner = Math.Abs(guess - corner);
        return toLeft <= toUp && toLeft <= toCorner ? left : toUp <= toCorner ? up : corner;
    }

    private static void Chunk(Stream file, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        file.Write(number);
        file.Write(type);
        file.Write(data);
        uint crc = Crc(Crc(uint.MaxValue, type), data) ^ uint.MaxValue;
        BinaryPrimitives.WriteUInt32BigEndian(number, crc);
        file.Write(number);
    }

    private static uint Crc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (byte value in data)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
            }
        }

        return crc;
    }
}
