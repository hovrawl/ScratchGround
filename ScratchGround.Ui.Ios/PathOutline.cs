namespace ScratchGround;

/// <summary>What the next numbers in a <see cref="PathOutline"/> are.</summary>
internal enum PathStep : byte
{
    Move,
    Line,
    Cubic,
    Close,
}

/// <summary>
/// A path's figures as moves, lines and cubic curves in physical pixels, relative to a whole-pixel corner of their
/// bounds. Two paths of the same shape are equal wherever they are drawn, so one picture serves both.
/// </summary>
internal sealed class PathOutline : IEquatable<PathOutline>
{
    private readonly List<PathStep> steps = [];
    private readonly List<float> numbers = [];
    private readonly float originX;
    private readonly float originY;
    private readonly int hash;

    internal PathOutline(IReadOnlyList<PathFigure> figures, float scale)
    {
        foreach (PathFigure figure in figures)
        {
            Add(figure, scale);
        }

        if (numbers.Count == 0)
        {
            return;
        }

        float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
        for (int i = 0; i < numbers.Count; i += 2)
        {
            if (!float.IsFinite(numbers[i]) || !float.IsFinite(numbers[i + 1]))
            {
                throw new ArgumentOutOfRangeException(nameof(figures), "Path coordinates must be finite.");
            }

            // A curve stays inside the box of its control points.
            (left, right) = (Math.Min(left, numbers[i]), Math.Max(right, numbers[i]));
            (top, bottom) = (Math.Min(top, numbers[i + 1]), Math.Max(bottom, numbers[i + 1]));
        }

        originX = MathF.Floor(left);
        originY = MathF.Floor(top);
        Width = right - originX;
        Height = bottom - originY;
        var combined = new HashCode();
        for (int i = 0; i < numbers.Count; i += 2)
        {
            // To a sixteenth of a pixel, so the sums' own noise doesn't make a new picture.
            numbers[i] = MathF.Round((numbers[i] - originX) * 16) / 16;
            numbers[i + 1] = MathF.Round((numbers[i + 1] - originY) * 16) / 16;
            combined.Add(numbers[i]);
            combined.Add(numbers[i + 1]);
        }

        hash = combined.ToHashCode();
    }

    internal float OriginX => originX;
    internal float OriginY => originY;

    /// <summary>How far the outline reaches right of the origin.</summary>
    internal float Width { get; }

    /// <summary>How far the outline reaches below the origin.</summary>
    internal float Height { get; }

    internal IReadOnlyList<PathStep> Steps => steps;

    /// <summary>x and y pairs: one for a move or a line, three for a curve, none for a close.</summary>
    internal IReadOnlyList<float> Numbers => numbers;

    public bool Equals(PathOutline? other) => other is not null && hash == other.hash &&
                                              steps.SequenceEqual(other.steps) && numbers.SequenceEqual(other.numbers);

    public override bool Equals(object? obj) => Equals(obj as PathOutline);

    public override int GetHashCode() => hash;

    private void Add(PathFigure figure, float scale)
    {
        float x = figure.Start.X * scale, y = figure.Start.Y * scale;
        Step(PathStep.Move, x, y);
        foreach (PathSegment segment in figure.Segments)
        {
            switch (segment)
            {
                case LineToSegment line:
                    (x, y) = (line.X * scale, line.Y * scale);
                    Step(PathStep.Line, x, y);
                    break;
                case QuadraticBezierToSegment q:
                {
                    float cx = q.ControlX * scale, cy = q.ControlY * scale, ex = q.EndX * scale, ey = q.EndY * scale;
                    Step(PathStep.Cubic, x + (cx - x) * 2 / 3, y + (cy - y) * 2 / 3, ex + (cx - ex) * 2 / 3, ey + (cy - ey) * 2 / 3, ex, ey);
                    (x, y) = (ex, ey);
                    break;
                }
                case CubicBezierToSegment c:
                    Step(PathStep.Cubic, c.Control1X * scale, c.Control1Y * scale, c.Control2X * scale, c.Control2Y * scale, c.EndX * scale, c.EndY * scale);
                    (x, y) = (c.EndX * scale, c.EndY * scale);
                    break;
                case ArcToSegment arc:
                    Arc(x, y, arc, scale);
                    (x, y) = (arc.EndX * scale, arc.EndY * scale);
                    break;
                default:
                    throw new NotSupportedException($"The iOS host can't draw {segment.GetType().Name}.");
            }
        }

        if (figure.IsClosed)
        {
            steps.Add(PathStep.Close);
        }
    }

    private void Step(PathStep step, params ReadOnlySpan<float> points)
    {
        steps.Add(step);
        numbers.AddRange(points);
    }

    /// <summary>An arc as curves of a quarter turn or less, by the steps in SVG's own notes on elliptical arcs.</summary>
    private void Arc(float x, float y, ArcToSegment arc, float scale)
    {
        if (ArcTurn.From(x, y, arc, scale) is not { } turn)
        {
            Step(PathStep.Line, arc.EndX * scale, arc.EndY * scale);
            return;
        }

        int parts = Math.Max(1, (int)MathF.Ceiling(MathF.Abs(turn.Sweep) / (MathF.PI / 2) - 0.001f));
        float part = turn.Sweep / parts, reach = 4f / 3 * MathF.Tan(part / 4);
        (float sin, float cos) = MathF.SinCos(turn.Rotation);
        for (int i = 0; i < parts; i++)
        {
            float a = turn.Start + part * i, b = a + part;
            (float sa, float ca) = MathF.SinCos(a);
            (float sb, float cb) = MathF.SinCos(b);
            (float X, float Y) At(float ex, float ey) => (
                turn.CentreX + cos * turn.RadiusX * ex - sin * turn.RadiusY * ey,
                turn.CentreY + sin * turn.RadiusX * ex + cos * turn.RadiusY * ey);
            (float x1, float y1) = At(ca - reach * sa, sa + reach * ca);
            (float x2, float y2) = At(cb + reach * sb, sb - reach * cb);
            (float x3, float y3) = i == parts - 1 ? (arc.EndX * scale, arc.EndY * scale) : At(cb, sb);
            Step(PathStep.Cubic, x1, y1, x2, y2, x3, y3);
        }
    }
}

/// <summary>An arc by its centre: where it starts and how far it turns, in radians, clockwise on the screen.</summary>
internal readonly record struct ArcTurn(float CentreX, float CentreY, float RadiusX, float RadiusY, float Rotation, float Start, float Sweep)
{
    /// <summary>The arc from a point in pixels, or null when it is a straight line.</summary>
    internal static ArcTurn? From(float x, float y, ArcToSegment arc, float scale)
    {
        float ex = arc.EndX * scale, ey = arc.EndY * scale;
        float rx = arc.RadiusX * scale, ry = arc.RadiusY * scale;
        if (rx <= 0 || ry <= 0 || (x == ex && y == ey))
        {
            return null;
        }

        float rotation = arc.RotationDegrees * MathF.PI / 180;
        (float sin, float cos) = MathF.SinCos(rotation);
        float dx = (x - ex) / 2, dy = (y - ey) / 2;
        float px = cos * dx + sin * dy, py = -sin * dx + cos * dy;
        // Radii too small to reach grow until they do.
        float reach = px * px / (rx * rx) + py * py / (ry * ry);
        if (reach > 1)
        {
            rx *= MathF.Sqrt(reach);
            ry *= MathF.Sqrt(reach);
        }

        float below = rx * rx * py * py + ry * ry * px * px;
        float root = MathF.Sqrt(MathF.Max(0, (rx * rx * ry * ry - below) / below));
        if (arc.IsLargeArc == arc.SweepClockwise)
        {
            root = -root;
        }

        float qx = root * rx * py / ry, qy = -root * ry * px / rx;
        float start = MathF.Atan2((py - qy) / ry, (px - qx) / rx);
        float sweep = MathF.Atan2((-py - qy) / ry, (-px - qx) / rx) - start;
        if (arc.SweepClockwise && sweep < 0)
        {
            sweep += MathF.Tau;
        }
        else if (!arc.SweepClockwise && sweep > 0)
        {
            sweep -= MathF.Tau;
        }

        return new ArcTurn(cos * qx - sin * qy + (x + ex) / 2, sin * qx + cos * qy + (y + ey) / 2, rx, ry, rotation, start, sweep);
    }
}
