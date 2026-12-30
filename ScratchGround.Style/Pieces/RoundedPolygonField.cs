namespace ScratchGround.Style;

/// <summary>The exact distance to a polygon whose corners are rounded one by one.</summary>
/// <remarks>
/// Each corner is a circle's arc touching both of its sides, and each side runs between its corners' touching points.
/// Inside and outside come from the nearest part: beside an arc, which side of it the point is on; anywhere else, how
/// many sides of the sharp polygon a ray crosses.
/// </remarks>
internal sealed class RoundedPolygonField : DistanceField
{
    // A corner: the arc's centre and radius, the way from the centre to the corner, the cosine of half its sweep, and
    // whether the inside of the shape is on the centre's side.
    private readonly record struct Arc(float X, float Y, float Radius, float OutX, float OutY, float Reach, bool Bulges);

    private readonly float[] sides; // x0, y0, x1, y1 per side
    private readonly float[] outline; // the same for the sharp polygon
    private readonly Arc[] arcs;

    /// <summary>Creates the field.</summary>
    /// <param name="points">The corners in order.</param>
    /// <param name="rounds">How far each is rounded; cut to what fits on half of each side it touches.</param>
    internal RoundedPolygonField(IReadOnlyList<DrawPoint> points, IReadOnlyList<float> rounds)
    {
        int n = points.Count;
        float[] touch = Touching(points, rounds);
        var enter = new DrawPoint[n];
        var leave = new DrawPoint[n];
        var arcList = new List<Arc>();
        float area = 0;
        for (int i = 0; i < n; i++)
        {
            DrawPoint a = points[i], b = points[(i + 1) % n];
            area += a.X * b.Y - b.X * a.Y;
        }

        for (int i = 0; i < n; i++)
        {
            DrawPoint v = points[i];
            enter[i] = leave[i] = v;
            if (touch[i] <= 0)
            {
                continue;
            }

            (float ax, float ay, _) = Way(v, points[(i + n - 1) % n]);
            (float bx, float by, _) = Way(v, points[(i + 1) % n]);
            enter[i] = new DrawPoint(v.X + ax * touch[i], v.Y + ay * touch[i]);
            leave[i] = new DrawPoint(v.X + bx * touch[i], v.Y + by * touch[i]);
            float half = HalfAngle(ax, ay, bx, by);
            float radius = touch[i] * MathF.Tan(half), away = touch[i] / MathF.Cos(half);
            (float mx, float my, _) = Way(default, new DrawPoint(ax + bx, ay + by));
            arcList.Add(new Arc(v.X + mx * away, v.Y + my * away, radius, -mx, -my, MathF.Sin(half),
                (bx * ay - by * ax) * area > 0));
        }

        arcs = [.. arcList];
        sides = new float[n * 4];
        outline = new float[n * 4];
        for (int i = 0; i < n; i++)
        {
            DrawPoint a = leave[i], b = enter[(i + 1) % n];
            (sides[i * 4], sides[i * 4 + 1], sides[i * 4 + 2], sides[i * 4 + 3]) = (a.X, a.Y, b.X, b.Y);
            (a, b) = (points[i], points[(i + 1) % n]);
            (outline[i * 4], outline[i * 4 + 1], outline[i * 4 + 2], outline[i * 4 + 3]) = (a.X, a.Y, b.X, b.Y);
        }
    }

    /// <summary>How far along its two sides each corner's rounding starts.</summary>
    /// <param name="points">The corners in order.</param>
    /// <param name="rounds">How far each is rounded.</param>
    /// <returns>One distance a corner; 0 for a sharp one.</returns>
    internal static float[] Touching(IReadOnlyList<DrawPoint> points, IReadOnlyList<float> rounds)
    {
        int n = points.Count;
        var touch = new float[n];
        for (int i = 0; i < n; i++)
        {
            (float ax, float ay, float before) = Way(points[i], points[(i + n - 1) % n]);
            (float bx, float by, float after) = Way(points[i], points[(i + 1) % n]);
            float half = HalfAngle(ax, ay, bx, by);
            // Nothing to round where the outline goes straight on, or straight back.
            touch[i] = !(rounds[i] > 0) || half > 1.56f || half < 0.01f || before <= 0 || after <= 0
                ? 0
                : MathF.Min(rounds[i] / MathF.Tan(half), MathF.Min(before, after) / 2);
        }

        return touch;
    }

    /// <inheritdoc/>
    public override float Distance(float x, float y)
    {
        float best = float.MaxValue;
        bool inside = false;
        for (int i = 0; i < sides.Length; i += 4)
        {
            float ax = sides[i], ay = sides[i + 1], ex = sides[i + 2] - ax, ey = sides[i + 3] - ay;
            float length = ex * ex + ey * ey;
            float t = length > 0 ? Math.Clamp(((x - ax) * ex + (y - ay) * ey) / length, 0, 1) : 0;
            float dx = x - (ax + ex * t), dy = y - (ay + ey * t);
            best = MathF.Min(best, dx * dx + dy * dy);
            inside ^= Crosses(outline, i, x, y);
        }

        best = MathF.Sqrt(best);
        for (int i = 0; i < arcs.Length; i++)
        {
            Arc arc = arcs[i];
            float dx = x - arc.X, dy = y - arc.Y;
            float length = MathF.Sqrt(dx * dx + dy * dy);
            float along = dx * arc.OutX + dy * arc.OutY;
            float off = MathF.Abs(length - arc.Radius);
            if (along >= length * arc.Reach && off <= best)
            {
                best = off;
                inside = length < arc.Radius == arc.Bulges;
            }
        }

        return inside ? -best : best;
    }

    private static bool Crosses(float[] lines, int i, float x, float y)
    {
        float ay = lines[i + 1], by = lines[i + 3];
        return (ay > y) != (by > y) && x < lines[i] + (y - ay) * (lines[i + 2] - lines[i]) / (by - ay);
    }

    // The direction and distance from one point to another; no direction between equal points.
    private static (float X, float Y, float Length) Way(DrawPoint from, DrawPoint to)
    {
        float dx = to.X - from.X, dy = to.Y - from.Y, length = MathF.Sqrt(dx * dx + dy * dy);
        return length > 1e-4f ? (dx / length, dy / length, length) : (0, 0, 0);
    }

    // Half the angle between two directions from a corner.
    private static float HalfAngle(float ax, float ay, float bx, float by) =>
        MathF.Acos(Math.Clamp(ax * bx + ay * by, -1, 1)) / 2;
}
