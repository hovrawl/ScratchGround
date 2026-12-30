namespace ScratchGround.Style;

/// <summary>
/// A picture being painted: one premultiplied red, green, blue and alpha value per pixel, as floats from 0 to 1.
/// </summary>
/// <remarks>
/// <para>Floats keep many thin layers (a 10% gloss over a 20% rim over a gradient) from losing precision before the
/// final picture is rounded to bytes once, in <see cref="ToPixelImage"/>.</para>
/// <para>Colour is stored premultiplied (each channel already scaled by alpha). That makes "paint this over that" one
/// line, <c>result = source + destination * (1 - source alpha)</c>, and it is the form
/// <see cref="PixelImage"/> wants, so no conversion is lost at the end.</para>
/// <para>Painting is pure and deterministic: the same calls on the same size give the same bytes.</para>
/// </remarks>
public sealed class PaintBuffer
{
    private readonly float[] values;

    /// <summary>Creates a fully transparent picture.</summary>
    /// <param name="width">Width in pixels; above 0.</param>
    /// <param name="height">Height in pixels; above 0.</param>
    /// <exception cref="ArgumentOutOfRangeException">A size is 0 or less, or the picture is too large.</exception>
    public PaintBuffer(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if ((long)width * height > int.MaxValue / 4)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "The picture is too large.");
        }

        Width = width;
        Height = height;
        values = new float[width * height * 4];
    }

    /// <summary>Width in pixels.</summary>
    public int Width { get; }
    /// <summary>Height in pixels.</summary>
    public int Height { get; }

    /// <summary>Reads one pixel, premultiplied.</summary>
    /// <param name="x">Column, from 0.</param>
    /// <param name="y">Row, from 0 at the top.</param>
    /// <returns>The pixel's premultiplied red, green, blue and alpha.</returns>
    public DrawColor GetPremultiplied(int x, int y)
    {
        int i = Index(x, y);
        return new DrawColor(values[i], values[i + 1], values[i + 2], values[i + 3]);
    }

    /// <summary>Paints a colour over one pixel, partly covered.</summary>
    /// <param name="x">Column, from 0.</param>
    /// <param name="y">Row, from 0 at the top.</param>
    /// <param name="color">The colour, not premultiplied (as <see cref="DrawColor"/> always is).</param>
    /// <param name="coverage">How much of the pixel the colour covers, from 0 (none) to 1 (all); clamped.</param>
    public void Blend(int x, int y, DrawColor color, float coverage)
    {
        float a = Math.Clamp(color.A, 0, 1) * Math.Clamp(coverage, 0, 1);
        if (a <= 0)
        {
            return;
        }

        int i = Index(x, y);
        float keep = 1 - a;
        values[i] = Math.Clamp(color.R, 0, 1) * a + values[i] * keep;
        values[i + 1] = Math.Clamp(color.G, 0, 1) * a + values[i + 1] * keep;
        values[i + 2] = Math.Clamp(color.B, 0, 1) * a + values[i + 2] * keep;
        values[i + 3] = a + values[i + 3] * keep;
    }

    /// <summary>Paints another picture of the same size over this one, pixel for pixel.</summary>
    /// <param name="source">The picture to paint on top.</param>
    /// <exception cref="ArgumentException">The sizes differ.</exception>
    public void Composite(PaintBuffer source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Width != Width || source.Height != Height)
        {
            throw new ArgumentException("Both pictures must be the same size.", nameof(source));
        }

        for (int i = 0; i < values.Length; i += 4)
        {
            float keep = 1 - source.values[i + 3];
            values[i] = source.values[i] + values[i] * keep;
            values[i + 1] = source.values[i + 1] + values[i + 1] * keep;
            values[i + 2] = source.values[i + 2] + values[i + 2] * keep;
            values[i + 3] = source.values[i + 3] + values[i + 3] * keep;
        }
    }

    /// <summary>The picture as premultiplied BGRA bytes, rows from top to bottom, as <see cref="PixelImage"/> takes.</summary>
    /// <remarks>
    /// Each value is rounded to the nearest of 256 steps, and a colour byte is never above its alpha byte, so the
    /// bytes always satisfy <see cref="PixelImage"/>'s premultiplied rule.
    /// </remarks>
    /// <returns>A new array of <c>Width * Height * 4</c> bytes.</returns>
    public byte[] ToPremultipliedBgra()
    {
        var bytes = new byte[values.Length];
        for (int i = 0; i < values.Length; i += 4)
        {
            byte alpha = ToByte(values[i + 3]);
            bytes[i] = Math.Min(ToByte(values[i + 2]), alpha);
            bytes[i + 1] = Math.Min(ToByte(values[i + 1]), alpha);
            bytes[i + 2] = Math.Min(ToByte(values[i]), alpha);
            bytes[i + 3] = alpha;
        }

        return bytes;
    }

    /// <summary>The picture as an image to draw with an <see cref="ImageCommand"/> or <see cref="ElementImage"/>.</summary>
    /// <returns>A new image; keep the instance and draw it every frame, so the host uploads it once.</returns>
    public PixelImage ToPixelImage() => new(Width, Height, ToPremultipliedBgra());

    private int Index(int x, int y)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
        {
            throw new ArgumentOutOfRangeException(x >= Width || x < 0 ? nameof(x) : nameof(y),
                "The pixel is outside the picture.");
        }

        return (y * Width + x) * 4;
    }

    private static byte ToByte(float value) => (byte)MathF.Round(Math.Clamp(value, 0, 1) * 255);
}
