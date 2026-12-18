namespace ScratchGround;

/// <summary>Immutable, tightly packed top-down 32-bit premultiplied BGRA pixels; no native resources.</summary>
/// <remarks>
/// Show one with <see cref="ElementOptions.Image"/> or an <see cref="ImageCommand"/>. To load an image file, use
/// <see cref="WindowsImageDecoder"/>; for pixels that change every frame, use a <see cref="PixelSurface"/>. Direct2D
/// limits bitmaps to the GPU's maximum texture size (commonly 16384 pixels per side), so keep images within that.
/// </remarks>
public sealed class PixelImage
{
    private readonly byte[] pixels;
    private readonly int byteLength;

    /// <summary>Copies premultiplied BGRA pixels into a new image.</summary>
    /// <remarks>
    /// Each pixel is four bytes in the order blue, green, red, alpha, with rows from top to bottom and no padding.
    /// Premultiplied means each colour byte is already scaled by alpha (colour * alpha / 255), so no colour byte may
    /// be greater than its alpha. Every pixel is checked, which costs time for large images.
    /// </remarks>
    /// <param name="width">Width in pixels; above 0.</param>
    /// <param name="height">Height in pixels; above 0.</param>
    /// <param name="premultipliedBgraPixels">Exactly <c>width * height * 4</c> bytes. They are copied.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="width"/> or <paramref name="height"/> is 0 or less, or the image needs more than
    /// <see cref="int.MaxValue"/> bytes.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="premultipliedBgraPixels"/> is not exactly <c>width * height * 4</c> bytes, or a pixel has a
    /// colour byte greater than its alpha (the pixels are not premultiplied).
    /// </exception>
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

    /// <summary>Width in pixels.</summary>
    public int Width { get; }
    /// <summary>Height in pixels.</summary>
    public int Height { get; }
    /// <summary>Bytes per row: <see cref="Width"/> times 4, as rows have no padding.</summary>
    public int Stride => Width * 4;
    /// <summary>The pixel bytes: blue, green, red, alpha (premultiplied) per pixel, rows from top to bottom.</summary>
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

    /// <summary>Width in pixels of the frame from the last <see cref="BeginWrite"/>; 0 before the first.</summary>
    public int Width => width;
    /// <summary>Height in pixels of the frame from the last <see cref="BeginWrite"/>; 0 before the first.</summary>
    public int Height => height;
    /// <summary>How many times <see cref="Commit"/> has been called; the renderer uses it to see new pixels.</summary>
    public ulong Version => version;

    /// <summary>Starts a frame of the given size and returns the buffer to fill.</summary>
    /// <remarks>
    /// The buffer still holds the previous frame's bytes, so write every byte. Write premultiplied BGRA (see
    /// <see cref="PixelImage"/>); unlike the <see cref="PixelImage"/> constructor, nothing checks it here. The buffer
    /// only grows, so changing size does not allocate unless the frame is larger than any before.
    /// </remarks>
    /// <param name="width">Width in pixels; above 0.</param>
    /// <param name="height">Height in pixels; above 0.</param>
    /// <returns>A span of exactly <c>width * height * 4</c> bytes to fill before calling <see cref="Commit"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="width"/> or <paramref name="height"/> is 0 or less, or the frame needs more than
    /// <see cref="int.MaxValue"/> bytes.
    /// </exception>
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

    /// <summary>Finishes the frame and returns an image of it to put in <see cref="ElementOptions.Image"/>.</summary>
    /// <remarks>
    /// The image shares this surface's buffer rather than copying it: the next <see cref="BeginWrite"/> overwrites
    /// it, so draw only the latest committed image. The renderer reuses one GPU bitmap per surface and uploads the
    /// pixels again when <see cref="Version"/> changes.
    /// </remarks>
    /// <returns>An image of the frame, with a new version.</returns>
    /// <exception cref="InvalidOperationException"><see cref="BeginWrite"/> has not been called yet.</exception>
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