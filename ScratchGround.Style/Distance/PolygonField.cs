namespace ScratchGround.Style;

/// <summary>
/// The field of any outline made of straight edges: the distance to the nearest edge, negative inside (even-odd).
/// </summary>
/// <remarks>
/// <see cref="FromFigures"/> turns path figures (lines, Bezier curves) into edges, so a speech bubble or a header band
/// built as a <see cref="PathCommand"/> can also be painted with outlines, gradients and dots. It checks every edge for
/// every pixel, so it suits shapes of tens of edges, painted once.
/// </remarks>
public sealed class PolygonField : DistanceField
{
    private readonly float[] edges; // x0, y0, x1, y1 per edge
    private readonly PathFillRule fillRule;

    /// <summary>Creates a field from closed outlines given as points.</summary>
    /// <param name="outlines">Each outline's corners in order; each is closed back to its first point.</param>
    /// <param name="fillRule">What counts as inside: <see cref="PathFillRule.EvenOdd"/> (as paths draw by default) or
    /// <see cref="PathFillRule.NonZero"/> (as fonts are filled).</param>
    public PolygonField(IEnumerable<IReadOnlyList<DrawPoint>> outlines, PathFillRule fillRule = PathFillRule.EvenOdd)
    {
        ArgumentNullException.ThrowIfNull(outlines);
        this.fillRule = fillRule;
        var list = new List<float>();
        foreach (IReadOnlyList<DrawPoint> outline in outlines)
        {
            for (int i = 0; i < outline.Count; i++)
            {
                DrawPoint a = outline[i], b = outline[(i + 1) % outline.Count];
                if (a != b)
                {
                    list.AddRange([a.X, a.Y, b.X, b.Y]);
                }
            }
        }

        edges = [.. list];
    }

    /// <summary>The number of straight edges.</summary>
    public int EdgeCount => edges.Length / 4;

    /// <summary>Creates a field from path figures, flattening curves into short straight edges.</summary>
    /// <param name="figures">The figures; open figures are closed for the purpose of inside and outside.</param>
    /// <param name="offsetX">Added to every x, to place logical coordinates in a picture.</param>
    /// <param name="offsetY">Added to every y.</param>
    /// <param name="scale">Multiplies every coordinate (after nothing else), such as the pixel density.</param>
    /// <returns>The field.</returns>
    /// <exception cref="NotSupportedException">A segment is an <see cref="ArcToSegment"/> or a type of your own.</exception>
    /// <param name="fillRule">What counts as inside.</param>
    public static PolygonField FromFigures(IEnumerable<PathFigure> figures, float offsetX = 0, float offsetY = 0,
        float scale = 1, PathFillRule fillRule = PathFillRule.EvenOdd)
    {
        ArgumentNullException.ThrowIfNull(figures);
        return new PolygonField(figures.Select(figure => Flatten(figure, offsetX, offsetY, scale)), fillRule);
    }

    /// <summary>Turns one figure into points, curves split into short lines.</summary>
    /// <param name="figure">The figure.</param>
    /// <param name="offsetX">Added to every x.</param>
    /// <param name="offsetY">Added to every y.</param>
    /// <param name="scale">Multiplies every coordinate.</param>
    /// <returns>The points, starting with the figure's start.</returns>
    /// <exception cref="NotSupportedException">A segment is an <see cref="ArcToSegment"/> or a type of your own.</exception>
    public static IReadOnlyList<DrawPoint> Flatten(PathFigure figure, float offsetX = 0, float offsetY = 0, float scale = 1)
    {
        ArgumentNullException.ThrowIfNull(figure);
        DrawPoint P(float x, float y) => new(x * scale + offsetX, y * scale + offsetY);
        var points = new List<DrawPoint> { P(figure.Start.X, figure.Start.Y) };
        float cx = figure.Start.X, cy = figure.Start.Y;
        foreach (PathSegment segment in figure.Segments)
        {
            switch (segment)
            {
                case LineToSegment line:
                    points.Add(P(line.X, line.Y));
                    (cx, cy) = (line.X, line.Y);
                    break;
                case QuadraticBezierToSegment q:
                    for (int i = 1; i <= 12; i++)
                    {
                        float t = i / 12f, u = 1 - t;
                        points.Add(P(u * u * cx + 2 * u * t * q.ControlX + t * t * q.EndX,
                            u * u * cy + 2 * u * t * q.ControlY + t * t * q.EndY));
                    }

                    (cx, cy) = (q.EndX, q.EndY);
                    break;
                case CubicBezierToSegment c:
                    for (int i = 1; i <= 16; i++)
                    {
                        float t = i / 16f, u = 1 - t;
                        points.Add(P(
                            u * u * u * cx + 3 * u * u * t * c.Control1X + 3 * u * t * t * c.Control2X + t * t * t * c.EndX,
                            u * u * u * cy + 3 * u * u * t * c.Control1Y + 3 * u * t * t * c.Control2Y + t * t * t * c.EndY));
                    }

                    (cx, cy) = (c.EndX, c.EndY);
                    break;
                default:
                    throw new NotSupportedException(
                        $"{segment.GetType().Name} can't be turned into edges; use lines or Bezier curves.");
            }
        }

        return points;
    }

    /// <inheritdoc/>
    public override float Distance(float x, float y)
    {
        float best = float.MaxValue;
        int winding = 0;
        for (int i = 0; i < edges.Length; i += 4)
        {
            float ax = edges[i], ay = edges[i + 1], bx = edges[i + 2], by = edges[i + 3];
            float ex = bx - ax, ey = by - ay;
            float t = Math.Clamp(((x - ax) * ex + (y - ay) * ey) / (ex * ex + ey * ey), 0, 1);
            float dx = x - (ax + ex * t), dy = y - (ay + ey * t);
            best = MathF.Min(best, dx * dx + dy * dy);
            // Count the edges a ray to the right crosses, with their direction (up or down).
            if ((ay > y) != (by > y) && x < ax + (y - ay) * ex / ey)
            {
                winding += by > ay ? 1 : -1;
            }
        }

        bool inside = fillRule == PathFillRule.NonZero ? winding != 0 : (winding & 1) != 0;
        float distance = MathF.Sqrt(best);
        return inside ? -distance : distance;
    }
}
