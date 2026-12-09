using System.Runtime.Intrinsics;
using ScratchGround;

namespace ScratchGround.Browser.Engine;

public readonly record struct RgbaFrame(int Width, int Height, byte[] Rgba);

public static class PixelFrameConverter
{
    private static readonly Vector128<byte> AlphaMask = Vector128.Create(
        (byte)0, 0, 0, 255,
        0, 0, 0, 255,
        0, 0, 0, 255,
        0, 0, 0, 255);

    private static readonly Vector128<byte> RgbaToBgraShuffle = Vector128.Create(
        (byte)2, 1, 0, 3,
        6, 5, 4, 7,
        10, 9, 8, 11,
        14, 13, 12, 15);

    /// <summary>
    /// Converts a tightly packed top-down straight-alpha RGBA buffer into premultiplied BGRA8888
    /// inside <paramref name="destinationBgra"/> without allocating.
    /// </summary>
    public static void WritePremultipliedBgra(
        int width,
        int height,
        ReadOnlySpan<byte> rgbaPixels,
        Span<byte> destinationBgra)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        long expectedLong = (long)width * height * 4L;
        if (expectedLong > int.MaxValue || rgbaPixels.Length != (int)expectedLong)
        {
            throw new ArgumentException(
                $"Expected exactly {expectedLong} RGBA bytes for a {width}x{height} frame, got {rgbaPixels.Length}.",
                nameof(rgbaPixels));
        }

        int length = (int)expectedLong;
        if (destinationBgra.Length < length)
        {
            throw new ArgumentException(
                $"Destination BGRA span must be at least {length} bytes, got {destinationBgra.Length}.",
                nameof(destinationBgra));
        }

        int i = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            int simdLimit = length - 16;
            while (i <= simdLimit)
            {
                Vector128<byte> v = Vector128.Create(rgbaPixels.Slice(i, 16));
                if (Vector128.EqualsAll(Vector128.BitwiseAnd(v, AlphaMask), AlphaMask))
                {
                    Vector128.Shuffle(v, RgbaToBgraShuffle).CopyTo(destinationBgra.Slice(i, 16));
                    i += 16;
                    continue;
                }

                ConvertScalarRange(rgbaPixels, destinationBgra, i, i + 16);
                i += 16;
            }
        }

        if (i < length)
        {
            ConvertScalarRange(rgbaPixels, destinationBgra, i, length);
        }
    }

    /// <summary>
    /// Converts a tightly packed top-down straight-alpha RGBA buffer into an immutable
    /// premultiplied BGRA <see cref="PixelImage"/> suitable for Direct2D / <see cref="ElementImage"/>.
    /// </summary>
    public static PixelImage ToPremultipliedBgra(int width, int height, ReadOnlySpan<byte> rgbaPixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        long expectedLong = (long)width * height * 4L;
        if (expectedLong > int.MaxValue || rgbaPixels.Length != (int)expectedLong)
        {
            throw new ArgumentException(
                $"Expected exactly {expectedLong} RGBA bytes for a {width}x{height} frame, got {rgbaPixels.Length}.",
                nameof(rgbaPixels));
        }

        byte[] bgra = new byte[(int)expectedLong];
        WritePremultipliedBgra(width, height, rgbaPixels, bgra);
        return new PixelImage(width, height, bgra);
    }

    public static PixelImage ToPremultipliedBgra(RgbaFrame frame)
    {
        return ToPremultipliedBgra(frame.Width, frame.Height, frame.Rgba);
    }

    /// <summary>
    /// Converts a tightly packed top-down straight-alpha RGBA buffer into a reusable
    /// <see cref="PixelSurface"/> and returns its versioned <see cref="PixelImage"/> view.
    /// </summary>
    public static PixelImage ToPremultipliedBgra(PixelSurface surface, int width, int height, ReadOnlySpan<byte> rgbaPixels)
    {
        ArgumentNullException.ThrowIfNull(surface);
        Span<byte> dest = surface.BeginWrite(width, height);
        WritePremultipliedBgra(width, height, rgbaPixels, dest);
        return surface.Commit();
    }

    public static PixelImage ToPremultipliedBgra(PixelSurface surface, RgbaFrame frame)
    {
        return ToPremultipliedBgra(surface, frame.Width, frame.Height, frame.Rgba);
    }

    private static void ConvertScalarRange(ReadOnlySpan<byte> rgbaPixels, Span<byte> destinationBgra, int start, int end)
    {
        for (int i = start; i < end; i += 4)
        {
            byte r = rgbaPixels[i];
            byte g = rgbaPixels[i + 1];
            byte b = rgbaPixels[i + 2];
            byte a = rgbaPixels[i + 3];

            if (a == 255)
            {
                destinationBgra[i] = b;
                destinationBgra[i + 1] = g;
                destinationBgra[i + 2] = r;
                destinationBgra[i + 3] = 255;
            }
            else if (a == 0)
            {
                destinationBgra[i] = 0;
                destinationBgra[i + 1] = 0;
                destinationBgra[i + 2] = 0;
                destinationBgra[i + 3] = 0;
            }
            else
            {
                destinationBgra[i] = (byte)((b * a + 127) / 255);
                destinationBgra[i + 1] = (byte)((g * a + 127) / 255);
                destinationBgra[i + 2] = (byte)((r * a + 127) / 255);
                destinationBgra[i + 3] = a;
            }
        }
    }
}
