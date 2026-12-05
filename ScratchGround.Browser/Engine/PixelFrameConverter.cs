using ScratchGround;

namespace ScratchGround.Browser.Engine;

public readonly record struct RgbaFrame(int Width, int Height, byte[] Rgba);

public static class PixelFrameConverter
{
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

        int length = (int)expectedLong;
        byte[] bgra = new byte[length];

        for (int i = 0; i < length; i += 4)
        {
            byte r = rgbaPixels[i];
            byte g = rgbaPixels[i + 1];
            byte b = rgbaPixels[i + 2];
            byte a = rgbaPixels[i + 3];

            if (a == 255)
            {
                bgra[i] = b;
                bgra[i + 1] = g;
                bgra[i + 2] = r;
                bgra[i + 3] = 255;
            }
            else if (a == 0)
            {
                bgra[i] = 0;
                bgra[i + 1] = 0;
                bgra[i + 2] = 0;
                bgra[i + 3] = 0;
            }
            else
            {
                bgra[i] = (byte)((b * a + 127) / 255);
                bgra[i + 1] = (byte)((g * a + 127) / 255);
                bgra[i + 2] = (byte)((r * a + 127) / 255);
                bgra[i + 3] = a;
            }
        }

        return new PixelImage(width, height, bgra);
    }

    public static PixelImage ToPremultipliedBgra(RgbaFrame frame)
    {
        return ToPremultipliedBgra(frame.Width, frame.Height, frame.Rgba);
    }
}
