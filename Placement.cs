namespace ScratchGround;

/// <summary>
/// A rectangle in physical (device) pixels. Coordinates are signed because monitors
/// left of or above the primary monitor have negative virtual-desktop coordinates.
/// </summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;

    public int Bottom => Y + Height;

    /// <summary>The rectangle grown by <paramref name="amount"/> pixels on every side.</summary>
    public PixelRect Inflate(int amount)
    {
        return new PixelRect(X - amount, Y - amount, Width + 2 * amount, Height + 2 * amount);
    }
}

/// <summary>
/// Pure geometry for resolving window presets (logical units) to physical pixels.
/// Contains no native calls so it can be tested without a desktop.
/// </summary>
public static class Placement
{
    public const uint BaseDpi = 96;

    /// <summary>Converts a logical length (1 unit = 1 pixel at 96 DPI) to physical pixels.</summary>
    public static int ToPhysical(double logical, uint dpi)
    {
        return (int)Math.Round(logical * dpi / BaseDpi, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Returns a rectangle of the requested logical size centered in <paramref name="area"/>.
    /// The size is clamped so the result never exceeds the area.
    /// </summary>
    public static PixelRect Centered(
        PixelRect area,
        uint dpi,
        double logicalWidth,
        double logicalHeight)
    {
        int width = Math.Min(ToPhysical(logicalWidth, dpi), area.Width);
        int height = Math.Min(ToPhysical(logicalHeight, dpi), area.Height);

        return new PixelRect(
            area.X + (area.Width - width) / 2,
            area.Y + (area.Height - height) / 2,
            width,
            height);
    }
}
