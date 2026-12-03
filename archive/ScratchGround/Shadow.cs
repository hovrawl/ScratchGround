namespace ScratchGround;

/// <summary>
/// A soft drop shadow, in logical units. The shadow surface is the shape plus
/// <see cref="Margin"/> on every side. Pure description plus the pixel sizes derived from it.
/// </summary>
public readonly record struct ShadowStyle(
    float Sigma,
    float Margin,
    float Opacity,
    float CornerRadius)
{
    /// <summary>The transparent margin around the shape, in pixels.</summary>
    public int MarginPixels(uint dpi)
    {
        return Placement.ToPhysical(Margin, dpi);
    }

    /// <summary>
    /// How far the blur reaches inside the shape's edge, in pixels: two standard deviations, or the
    /// corner radius if that is larger, so the corner arcs fit inside the fixed border.
    /// </summary>
    public int ReachPixels(uint dpi)
    {
        return Placement.ToPhysical(Math.Max(2 * Sigma, CornerRadius), dpi);
    }

    /// <summary>The nine-slice border: the margin outside the edge plus the reach inside it.</summary>
    public int BorderPixels(uint dpi)
    {
        return MarginPixels(dpi) + ReachPixels(dpi);
    }

    /// <summary>The pre-blurred source tile: a border on each side around a 2-pixel flat center.</summary>
    public int TileSizePixels(uint dpi)
    {
        return 2 * BorderPixels(dpi) + 2;
    }
}

/// <summary>One of the nine regions: where it comes from in the tile and where it goes.</summary>
public readonly record struct SliceRect(PixelRect Source, PixelRect Destination);

/// <summary>
/// Pure nine-slice geometry. A square tile with a fixed border is stretched to any destination at
/// least twice the border in each direction: corners are copied 1:1 and the edges and center are
/// stretched.
/// </summary>
public static class NineSlice
{
    /// <summary>Returns the nine regions in row-major order (top-left first).</summary>
    public static IReadOnlyList<SliceRect> Compute(
        int destinationWidth,
        int destinationHeight,
        int tileSize,
        int border)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(border);
        ArgumentOutOfRangeException.ThrowIfLessThan(tileSize, 2 * border + 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(destinationWidth, 2 * border);
        ArgumentOutOfRangeException.ThrowIfLessThan(destinationHeight, 2 * border);

        int[] destinationX = [0, border, destinationWidth - border, destinationWidth];
        int[] destinationY = [0, border, destinationHeight - border, destinationHeight];
        int[] source = [0, border, tileSize - border, tileSize];

        var slices = new List<SliceRect>(9);

        for (int row = 0; row < 3; row++)
        {
            for (int column = 0; column < 3; column++)
            {
                slices.Add(new SliceRect(
                    new PixelRect(
                        source[column],
                        source[row],
                        source[column + 1] - source[column],
                        source[row + 1] - source[row]),
                    new PixelRect(
                        destinationX[column],
                        destinationY[row],
                        destinationX[column + 1] - destinationX[column],
                        destinationY[row + 1] - destinationY[row])));
            }
        }

        return slices;
    }
}
