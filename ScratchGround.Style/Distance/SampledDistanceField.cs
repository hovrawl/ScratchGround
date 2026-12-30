namespace ScratchGround.Style;

/// <summary>
/// Another field read once per pixel and kept, so layers that read it many times (outline, body, shadow) cost one
/// lookup each. Between pixel centres it interpolates; outside the grid it uses the nearest edge value.
/// </summary>
/// <remarks>
/// Use it for fields that are slow to ask, such as a <see cref="PolygonField"/> of a glyph with hundreds of edges.
/// Sampling is exact at pixel centres, which is where every layer reads, unless a layer moves the field by a
/// fraction of a pixel (a shadow offset), where it interpolates.
/// </remarks>
public sealed class SampledDistanceField : DistanceField
{
    private readonly float[] values;
    private readonly int width;
    private readonly int height;

    /// <summary>Reads <paramref name="source"/> at the centre of every pixel of a <paramref name="width"/> by
    /// <paramref name="height"/> picture.</summary>
    /// <param name="source">The field to read.</param>
    /// <param name="width">The picture's width; above 0.</param>
    /// <param name="height">The picture's height; above 0.</param>
    public SampledDistanceField(DistanceField source, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        this.width = width;
        this.height = height;
        values = new float[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                values[y * width + x] = source.Distance(x + 0.5f, y + 0.5f);
            }
        }
    }

    /// <inheritdoc/>
    public override float Distance(float x, float y)
    {
        float u = Math.Clamp(x - 0.5f, 0, width - 1), v = Math.Clamp(y - 0.5f, 0, height - 1);
        int x0 = (int)u, y0 = (int)v;
        int x1 = Math.Min(x0 + 1, width - 1), y1 = Math.Min(y0 + 1, height - 1);
        float fx = u - x0, fy = v - y0;
        float top = values[y0 * width + x0] + (values[y0 * width + x1] - values[y0 * width + x0]) * fx;
        float bottom = values[y1 * width + x0] + (values[y1 * width + x1] - values[y1 * width + x0]) * fx;
        return top + (bottom - top) * fy;
    }
}
