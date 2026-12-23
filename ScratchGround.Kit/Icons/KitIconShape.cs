using System.Collections.Concurrent;

namespace ScratchGround.Kit;

/// <summary>
/// A stroke icon on a 16 by 16 grid, scaled into whatever square it is drawn in, so it stays sharp at any size.
/// </summary>
/// <remarks>
/// <para>
/// Make an icon once and keep it in a static field: <c>static readonly KitIconShape Books = KitIconShape.Create(p =&gt;
/// { p.Closed(2, 2.5f, 5.5f, 2.5f, 5.5f, 13.5f, 2, 13.5f); });</c>. Strokes are 1.5 grid units wide, so 1.5 DIPs at
/// 16 DIPs. <see cref="KitIcons"/> has the icons most apps repeat; draw one with <see cref="KitIconAspect"/> and
/// <see cref="KitAspectRenderer"/>, or call <see cref="Draw"/> yourself.
/// </para>
/// <para>The commands for each size and colour are kept, so redrawing an unchanged icon builds nothing.</para>
/// </remarks>
public sealed class KitIconShape
{
    /// <summary>The grid the icon is drawn on, in units.</summary>
    public const float Grid = 16;

    /// <summary>The default stroke width, in grid units.</summary>
    public const float DefaultStrokeWidth = 1.5f;

    private const int CacheLimit = 256;

    private readonly PathFigure[] strokes;
    private readonly KitIconPen.Round[] rounds;
    private readonly ConcurrentDictionary<(DrawRect Slot, DrawColor Color), IReadOnlyList<DrawCommand>> cache = new();

    private KitIconShape(PathFigure[] strokes, KitIconPen.Round[] rounds, float strokeWidth)
    {
        this.strokes = strokes;
        this.rounds = rounds;
        StrokeWidth = strokeWidth;
    }

    /// <summary>The stroke width, in grid units.</summary>
    public float StrokeWidth { get; }

    /// <summary>Makes an icon from the strokes <paramref name="draw"/> gives the pen, in grid units.</summary>
    /// <param name="draw">Draws the icon on the 16 by 16 grid.</param>
    /// <param name="strokeWidth">The stroke width in grid units; 1.5 when not given.</param>
    public static KitIconShape Create(Action<KitIconPen> draw, float strokeWidth = DefaultStrokeWidth)
    {
        ArgumentNullException.ThrowIfNull(draw);
        if (!float.IsFinite(strokeWidth) || strokeWidth <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(strokeWidth), strokeWidth, "The stroke width must be finite and above 0.");
        }

        var pen = new KitIconPen();
        draw(pen);
        return new KitIconShape([.. pen.Strokes], [.. pen.Rounds], strokeWidth);
    }

    /// <summary>The commands that draw the icon centred in the largest square inside <paramref name="slot"/>.</summary>
    /// <param name="slot">Where to draw, in DIPs. An empty or non-finite slot draws nothing.</param>
    /// <param name="color">The stroke colour.</param>
    public IReadOnlyList<DrawCommand> Draw(DrawRect slot, DrawColor color)
    {
        if (!(float.IsFinite(slot.X) && float.IsFinite(slot.Y) && float.IsFinite(slot.Width) && float.IsFinite(slot.Height))
            || slot.Width <= 0 || slot.Height <= 0)
        {
            return Array.Empty<DrawCommand>();
        }

        if (cache.TryGetValue((slot, color), out IReadOnlyList<DrawCommand>? kept))
        {
            return kept;
        }

        if (cache.Count >= CacheLimit)
        {
            cache.Clear();
        }

        float size = MathF.Min(slot.Width, slot.Height);
        float scale = size / Grid;
        float x = slot.X + (slot.Width - size) * 0.5f;
        float y = slot.Y + (slot.Height - size) * 0.5f;
        DrawPoint Map(float gx, float gy) => new(x + gx * scale, y + gy * scale);

        List<DrawCommand> commands = new(1 + rounds.Length);
        if (strokes.Length > 0)
        {
            var figures = new PathFigure[strokes.Length];
            for (int index = 0; index < strokes.Length; index++)
            {
                PathFigure figure = strokes[index];
                var segments = new PathSegment[figure.Segments.Count];
                for (int part = 0; part < segments.Length; part++)
                {
                    segments[part] = figure.Segments[part] switch
                    {
                        LineToSegment line => Line(Map(line.X, line.Y)),
                        ArcToSegment arc => Arc(arc, Map(arc.EndX, arc.EndY), scale),
                        CubicBezierToSegment curve => Curve(Map(curve.Control1X, curve.Control1Y), Map(curve.Control2X, curve.Control2Y),
                            Map(curve.EndX, curve.EndY)),
                        QuadraticBezierToSegment curve => Quad(Map(curve.ControlX, curve.ControlY), Map(curve.EndX, curve.EndY)),
                        PathSegment other => other,
                    };
                }

                figures[index] = new PathFigure(Map(figure.Start.X, figure.Start.Y), segments, figure.IsClosed);
            }

            commands.Add(new PathCommand(figures, Stroke: color, StrokeWidth: StrokeWidth * scale));
        }

        foreach (KitIconPen.Round round in rounds)
        {
            DrawPoint centre = Map(round.X, round.Y);
            float radius = round.Radius * scale;
            var bounds = new DrawRect(centre.X - radius, centre.Y - radius, radius * 2, radius * 2);
            commands.Add(round.Filled
                ? new EllipseCommand(bounds, Fill: color)
                : new EllipseCommand(bounds, Stroke: color, StrokeWidth: StrokeWidth * scale));
        }

        IReadOnlyList<DrawCommand> built = commands.ToArray();
        return cache.GetOrAdd((slot, color), built);

        static LineToSegment Line(DrawPoint end) => new(end.X, end.Y);

        static ArcToSegment Arc(ArcToSegment arc, DrawPoint end, float scale) =>
            arc with { EndX = end.X, EndY = end.Y, RadiusX = arc.RadiusX * scale, RadiusY = arc.RadiusY * scale };

        static CubicBezierToSegment Curve(DrawPoint first, DrawPoint second, DrawPoint end) =>
            new(first.X, first.Y, second.X, second.Y, end.X, end.Y);

        static QuadraticBezierToSegment Quad(DrawPoint control, DrawPoint end) => new(control.X, control.Y, end.X, end.Y);
    }
}

/// <summary>Draws an icon's strokes on the 16 by 16 grid, for <see cref="KitIconShape.Create"/>.</summary>
public sealed class KitIconPen
{
    internal readonly record struct Round(float X, float Y, float Radius, bool Filled);

    internal KitIconPen()
    {
    }

    internal List<PathFigure> Strokes { get; } = [];

    internal List<Round> Rounds { get; } = [];

    /// <summary>A straight stroke.</summary>
    public void Line(float x1, float y1, float x2, float y2) =>
        Strokes.Add(new PathFigure(new DrawPoint(x1, y1), [new LineToSegment(x2, y2)], IsClosed: false));

    /// <summary>An open stroke through points given as x, y pairs.</summary>
    public void Poly(params float[] xy) => Strokes.Add(Build(xy, closed: false));

    /// <summary>A closed outline through points given as x, y pairs.</summary>
    public void Closed(params float[] xy) => Strokes.Add(Build(xy, closed: true));

    /// <summary>A circle outline.</summary>
    public void Circle(float x, float y, float radius) => Rounds.Add(new Round(x, y, Positive(radius), Filled: false));

    /// <summary>A filled dot, such as the dots of a "more" icon.</summary>
    public void Dot(float x, float y, float radius) => Rounds.Add(new Round(x, y, Positive(radius), Filled: true));

    /// <summary>Starts a stroke with lines, arcs and curves; finish it with <see cref="KitIconFigure.Open"/> or
    /// <see cref="KitIconFigure.Close"/>.</summary>
    public KitIconFigure Figure(float x, float y) => new(this, x, y);

    private static float Positive(float radius) =>
        float.IsFinite(radius) && radius > 0 ? radius : throw new ArgumentOutOfRangeException(nameof(radius), radius, "A radius must be finite and above 0.");

    private static PathFigure Build(float[] xy, bool closed)
    {
        ArgumentNullException.ThrowIfNull(xy);
        if (xy.Length < 4 || xy.Length % 2 != 0)
        {
            throw new ArgumentException("Give at least two points as x, y pairs.", nameof(xy));
        }

        var segments = new PathSegment[xy.Length / 2 - 1];
        for (int index = 2; index + 1 < xy.Length; index += 2)
        {
            segments[index / 2 - 1] = new LineToSegment(xy[index], xy[index + 1]);
        }

        return new PathFigure(new DrawPoint(xy[0], xy[1]), segments, closed);
    }
}

/// <summary>One stroke being drawn with <see cref="KitIconPen.Figure"/>, in grid units.</summary>
public sealed class KitIconFigure
{
    private readonly KitIconPen pen;
    private readonly DrawPoint start;
    private readonly List<PathSegment> segments = [];

    internal KitIconFigure(KitIconPen pen, float x, float y)
    {
        this.pen = pen;
        start = new DrawPoint(x, y);
    }

    /// <summary>A straight line to a point.</summary>
    public KitIconFigure To(float x, float y)
    {
        segments.Add(new LineToSegment(x, y));
        return this;
    }

    /// <summary>A circular arc to a point.</summary>
    /// <param name="x">The end's x.</param>
    /// <param name="y">The end's y.</param>
    /// <param name="radius">The circle's radius.</param>
    /// <param name="clockwise">True to sweep clockwise.</param>
    /// <param name="large">True for the arc longer than half the circle.</param>
    public KitIconFigure Arc(float x, float y, float radius, bool clockwise, bool large = false)
    {
        segments.Add(new ArcToSegment(x, y, radius, radius, IsLargeArc: large, SweepClockwise: clockwise));
        return this;
    }

    /// <summary>A cubic Bézier curve to a point.</summary>
    public KitIconFigure Curve(float control1X, float control1Y, float control2X, float control2Y, float x, float y)
    {
        segments.Add(new CubicBezierToSegment(control1X, control1Y, control2X, control2Y, x, y));
        return this;
    }

    /// <summary>Ends the stroke where it is.</summary>
    public void Open() => pen.Strokes.Add(new PathFigure(start, segments.ToArray(), IsClosed: false));

    /// <summary>Ends the stroke by joining it back to its start.</summary>
    public void Close() => pen.Strokes.Add(new PathFigure(start, segments.ToArray(), IsClosed: true));
}
