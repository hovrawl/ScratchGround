namespace ScratchGround.Style;

/// <summary>
/// Signed distance functions: for a point, how far it is from a shape's edge. Negative inside, 0 on the edge,
/// positive outside.
/// </summary>
/// <remarks>
/// <para>Every function takes the point relative to the shape's centre, in the same units as the sizes (device pixels
/// when painting), with y growing downwards as on screen. The answers are exact Euclidean distances, so a band of the
/// field (for example "between 0 and -3") is the same width all the way round, corners included. That is what lets
/// every painted layer (edge, outline, rim, shadow) be a simple rule on one number.</para>
/// <para>The formulas are the well-known 2D ones (Inigo Quilez's catalogue), written out so each line can be
/// followed.</para>
/// </remarks>
public static class ShapeDistance
{
    /// <summary>Distance to a rectangle with sharp corners.</summary>
    /// <param name="x">Point x, relative to the centre.</param>
    /// <param name="y">Point y, relative to the centre.</param>
    /// <param name="halfWidth">Half the width; 0 or more.</param>
    /// <param name="halfHeight">Half the height; 0 or more.</param>
    /// <returns>The signed distance.</returns>
    public static float Box(float x, float y, float halfWidth, float halfHeight)
    {
        // q is how far the point is past each edge (negative when within it on that axis).
        float qx = MathF.Abs(x) - halfWidth;
        float qy = MathF.Abs(y) - halfHeight;
        // Outside: the length of the part past the edges. Inside: the nearer edge, as a negative number.
        float outside = Length(MathF.Max(qx, 0), MathF.Max(qy, 0));
        float inside = MathF.Min(MathF.Max(qx, qy), 0);
        return outside + inside;
    }

    /// <summary>Distance to a rectangle with round corners.</summary>
    /// <remarks>
    /// A rounded box is a smaller sharp box, grown outwards by <paramref name="radius"/>:
    /// <c>q = abs(p) - half + r; d = length(max(q, 0)) + min(max(q.x, q.y), 0) - r</c>.
    /// </remarks>
    /// <param name="x">Point x, relative to the centre.</param>
    /// <param name="y">Point y, relative to the centre.</param>
    /// <param name="halfWidth">Half the width.</param>
    /// <param name="halfHeight">Half the height.</param>
    /// <param name="radius">Corner radius; clamped to 0 and the smaller half size.</param>
    /// <returns>The signed distance.</returns>
    public static float RoundedBox(float x, float y, float halfWidth, float halfHeight, float radius)
    {
        float r = Math.Clamp(radius, 0, MathF.Min(halfWidth, halfHeight));
        return Box(x, y, halfWidth - r, halfHeight - r) - r;
    }

    /// <summary>Distance to a pill: a rounded box whose radius is half its smaller side.</summary>
    /// <param name="x">Point x, relative to the centre.</param>
    /// <param name="y">Point y, relative to the centre.</param>
    /// <param name="halfWidth">Half the width.</param>
    /// <param name="halfHeight">Half the height.</param>
    /// <returns>The signed distance.</returns>
    public static float Pill(float x, float y, float halfWidth, float halfHeight) =>
        RoundedBox(x, y, halfWidth, halfHeight, MathF.Min(halfWidth, halfHeight));

    /// <summary>Distance to a circle.</summary>
    /// <param name="x">Point x, relative to the centre.</param>
    /// <param name="y">Point y, relative to the centre.</param>
    /// <param name="radius">Radius.</param>
    /// <returns>The signed distance.</returns>
    public static float Circle(float x, float y, float radius) => Length(x, y) - radius;

    /// <summary>Distance to a rectangle whose four corners are cut off at 45 degrees.</summary>
    /// <param name="x">Point x, relative to the centre.</param>
    /// <param name="y">Point y, relative to the centre.</param>
    /// <param name="halfWidth">Half the width.</param>
    /// <param name="halfHeight">Half the height.</param>
    /// <param name="chamfer">How far each cut reaches along both edges from the corner; clamped to 0 and the smaller half size.</param>
    /// <returns>The signed distance.</returns>
    public static float ChamferedBox(float x, float y, float halfWidth, float halfHeight, float chamfer)
    {
        float c = Math.Clamp(chamfer, 0, MathF.Min(halfWidth, halfHeight));
        // Work in one quarter (the shape is symmetric), measured from the corner.
        float px = MathF.Abs(x) - halfWidth;
        float py = MathF.Abs(y) - halfHeight;
        // Swap so px is the larger: the cut is symmetric about the corner's diagonal.
        if (py > px)
        {
            (px, py) = (py, px);
        }

        py += c;
        const float K = 1 - 1.41421356f; // 1 - sqrt(2)
        if (py < 0 && py + px * K < 0)
        {
            return px; // nearest to the straight edge
        }

        if (px < py)
        {
            return (px + py) * 0.70710678f; // nearest to the 45 degree cut
        }

        return Length(px, py); // nearest to the end of the cut
    }

    /// <summary>
    /// Distance to a parallelogram: a rectangle whose top edge is moved sideways by <paramref name="skew"/> and whose
    /// bottom edge is moved the other way, as for a slanted header band or meter.
    /// </summary>
    /// <param name="x">Point x, relative to the centre.</param>
    /// <param name="y">Point y, relative to the centre (y grows downwards).</param>
    /// <param name="halfWidth">Half the width of the top and bottom edges.</param>
    /// <param name="halfHeight">Half the height.</param>
    /// <param name="skew">How far the top edge's centre moves right of the shape's centre (the bottom moves left by
    /// the same amount). Negative leans the other way.</param>
    /// <returns>The signed distance.</returns>
    public static float SlantedBox(float x, float y, float halfWidth, float halfHeight, float skew)
    {
        if (halfHeight <= 0)
        {
            return Box(x, y, halfWidth, halfHeight);
        }

        // The formula below takes y upwards; flipping y keeps "positive skew leans the top right" on screen.
        float px = x, py = -y;
        float ex = skew, ey = halfHeight; // from the centre to the middle of the top edge
        if (py < 0)
        {
            px = -px;
            py = -py;
        }

        // Distance squared to the top edge, and which side of it the point is on.
        float wx = px - ex, wy = py - ey;
        wx -= Math.Clamp(wx, -halfWidth, halfWidth);
        float dx = wx * wx + wy * wy, dy = -wy;

        // The slanted side: which side of the line through the centre and the top edge's middle.
        float s = px * ey - py * ex;
        if (s < 0)
        {
            px = -px;
            py = -py;
        }

        float vx = px - halfWidth, vy = py;
        float t = Math.Clamp((vx * ex + vy * ey) / (ex * ex + ey * ey), -1, 1);
        vx -= ex * t;
        vy -= ey * t;
        dx = MathF.Min(dx, vx * vx + vy * vy);
        dy = MathF.Min(dy, halfWidth * halfHeight - MathF.Abs(s));
        return MathF.Sqrt(dx) * (dy > 0 ? -1 : 1);
    }

    /// <summary>Distance to a diamond (a rhombus) touching the middle of each side of its box.</summary>
    /// <param name="x">Point x, relative to the centre.</param>
    /// <param name="y">Point y, relative to the centre.</param>
    /// <param name="halfWidth">Half the width, centre to left or right point.</param>
    /// <param name="halfHeight">Half the height, centre to top or bottom point.</param>
    /// <returns>The signed distance.</returns>
    public static float Diamond(float x, float y, float halfWidth, float halfHeight)
    {
        float px = MathF.Abs(x), py = MathF.Abs(y);
        float bx = halfWidth, by = halfHeight;
        float lengthSquared = bx * bx + by * by;
        if (lengthSquared <= 0)
        {
            return Length(px, py);
        }

        // Where along the edge from (b.x, 0) to (0, b.y) the nearest point is, from -1 to 1.
        float h = Math.Clamp(((bx - 2 * px) * bx - (by - 2 * py) * by) / lengthSquared, -1, 1);
        float distance = Length(px - 0.5f * bx * (1 - h), py - 0.5f * by * (1 + h));
        float side = px * by + py * bx - bx * by;
        return side < 0 ? -distance : distance;
    }

    private static float Length(float x, float y) => MathF.Sqrt(x * x + y * y);
}
