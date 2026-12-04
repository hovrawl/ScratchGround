namespace ScratchGround;

/// <summary>Immutable, tightly packed top-down 32-bit premultiplied BGRA pixels; no native resources.</summary>
public sealed class PixelImage
{
    private readonly byte[] pixels;

    public PixelImage(int width, int height, ReadOnlySpan<byte> premultipliedBgraPixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if ((long)width * height > int.MaxValue / 4)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "The image exceeds the supported buffer size.");
        }

        int length = width * height * 4;
        if (premultipliedBgraPixels.Length != length)
        {
            throw new ArgumentException("Supply exactly width * height * 4 packed BGRA bytes.",
                nameof(premultipliedBgraPixels));
        }

        pixels = premultipliedBgraPixels.ToArray();
        for (int index = 0; index < pixels.Length; index += 4)
        {
            byte alpha = pixels[index + 3];
            if (pixels[index] > alpha || pixels[index + 1] > alpha || pixels[index + 2] > alpha)
            {
                throw new ArgumentException("BGRA channels must be premultiplied by alpha.",
                    nameof(premultipliedBgraPixels));
            }
        }

        Width = width;
        Height = height;
    }

    public int Width { get; }
    public int Height { get; }
    public int Stride => Width * 4;
    public ReadOnlySpan<byte> Pixels => pixels;
}