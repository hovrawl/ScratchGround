namespace ScratchGround;

/// <summary>Immutable, tightly packed top-down 32-bit premultiplied BGRA pixels; no native resources.</summary>
public sealed class PixelImage
{
    private readonly byte[] pixels;
    private readonly int byteLength;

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
        byteLength = length;
        CacheKey = this;
        Version = 0;
    }

    internal PixelImage(int width, int height, byte[] sharedBuffer, int byteLength, object cacheKey, ulong version)
    {
        Width = width;
        Height = height;
        pixels = sharedBuffer;
        this.byteLength = byteLength;
        CacheKey = cacheKey;
        Version = version;
    }

    public int Width { get; }
    public int Height { get; }
    public int Stride => Width * 4;
    public ReadOnlySpan<byte> Pixels => pixels.AsSpan(0, byteLength);

    internal object CacheKey { get; }
    internal ulong Version { get; }
}

/// <summary>
/// Reusable UI-thread buffer for streaming premultiplied BGRA8888 frames without per-frame array allocations
/// or GPU texture reallocations. Call <see cref="BeginWrite"/>, fill the returned span with premultiplied BGRA8888
/// bytes, and call <see cref="Commit"/> to obtain a versioned <see cref="PixelImage"/> view for the current frame.
/// </summary>
public sealed class PixelSurface
{
    private byte[] buffer = [];
    private int width;
    private int height;
    private int byteLength;
    private ulong version;

    public int Width => width;
    public int Height => height;
    public ulong Version => version;

    public Span<byte> BeginWrite(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if ((long)width * height > int.MaxValue / 4)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "The surface exceeds the supported buffer size.");
        }

        int requiredBytes = width * height * 4;
        if (buffer.Length < requiredBytes)
        {
            buffer = new byte[requiredBytes];
        }

        this.width = width;
        this.height = height;
        byteLength = requiredBytes;
        return buffer.AsSpan(0, requiredBytes);
    }

    public PixelImage Commit()
    {
        if (width <= 0 || height <= 0 || byteLength <= 0)
        {
            throw new InvalidOperationException("Call BeginWrite before Commit.");
        }

        version++;
        return new PixelImage(width, height, buffer, byteLength, this, version);
    }
}