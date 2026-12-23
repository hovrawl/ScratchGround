using System.Collections.Concurrent;
using ScratchGround;

namespace Scratch.Library;

/// <summary>The library's button and row icons, drawn as vector strokes so they stay sharp at any scale.</summary>
internal enum LibraryIcon
{
    Books,
    Plus,
    Download,
    Tag,
    Unlock,
    Close,
    Minimize,
    Folder,
    Person,
    Building,
    Sparkle,
    Trash,
    Check,
    Link,
}

/// <summary>Marks an element as the slot for one icon; the scene draws it over the slot after layout.</summary>
internal sealed record LibraryIconAspect(LibraryIcon Icon, DrawColor Color) : IElementPaintAspect;

/// <summary>Icon geometry on a 16 by 16 grid, scaled into its slot; strokes are 1.5 units wide at 16 DIPs. The same
/// pen as the Designer's icons, kept here so the example app stands alone.</summary>
internal static class LibraryIcons
{
    private const float Grid = 16f;
    private const float StrokeAtGrid = 1.5f;
    private static readonly ConcurrentDictionary<(LibraryIcon, DrawRect, DrawColor), IReadOnlyList<DrawCommand>> Cache = new();

    public static IReadOnlyList<DrawCommand> Draw(LibraryIcon icon, DrawRect slot, DrawColor color)
    {
        if (Cache.TryGetValue((icon, slot, color), out IReadOnlyList<DrawCommand>? cached))
        {
            return cached;
        }

        if (Cache.Count > 1024)
        {
            Cache.Clear();
        }

        float size = MathF.Min(slot.Width, slot.Height);
        var pen = new Pen(slot.X + (slot.Width - size) * 0.5f, slot.Y + (slot.Height - size) * 0.5f, size / Grid, color);
        Describe(icon, pen);
        return Cache.GetOrAdd((icon, slot, color), pen.Finish());
    }

    private static void Describe(LibraryIcon icon, Pen p)
    {
        switch (icon)
        {
            case LibraryIcon.Books:
                p.Closed(2, 2.5f, 5.5f, 2.5f, 5.5f, 13.5f, 2, 13.5f);
                p.Closed(6.5f, 2.5f, 10, 2.5f, 10, 13.5f, 6.5f, 13.5f);
                p.Closed(10.6f, 3.6f, 13.6f, 2.8f, 15.2f, 12.9f, 12.2f, 13.7f);
                break;
            case LibraryIcon.Plus:
                p.Line(8, 3, 8, 13);
                p.Line(3, 8, 13, 8);
                break;
            case LibraryIcon.Download:
                p.Line(8, 2, 8, 10.5f);
                p.Poly(4.5f, 7, 8, 10.5f, 11.5f, 7);
                p.Poly(2.5f, 11, 2.5f, 13.5f, 13.5f, 13.5f, 13.5f, 11);
                break;
            case LibraryIcon.Tag:
                p.Closed(2, 2, 8.5f, 2, 14.5f, 8, 8, 14.5f, 2, 8.5f);
                p.Circle(5.5f, 5.5f, 1.1f);
                break;
            case LibraryIcon.Unlock:
                p.Closed(3, 7.5f, 13, 7.5f, 13, 14, 3, 14);
                p.Figure(5.5f, 7.5f).To(5.5f, 5).Arc(10.5f, 5, 2.5f, clockwise: true).Open();
                p.Line(8, 10, 8, 11.75f);
                break;
            case LibraryIcon.Close:
                p.Line(4, 4, 12, 12);
                p.Line(12, 4, 4, 12);
                break;
            case LibraryIcon.Minimize:
                p.Line(3.5f, 8, 12.5f, 8);
                break;
            case LibraryIcon.Folder:
                p.Closed(1.5f, 3, 6, 3, 7.5f, 4.75f, 14.5f, 4.75f, 14.5f, 13, 1.5f, 13);
                p.Line(1.5f, 6.75f, 14.5f, 6.75f);
                break;
            case LibraryIcon.Person:
                p.Circle(8, 5, 2.75f);
                p.Figure(2.5f, 14).To(2.5f, 13).Arc(13.5f, 13, 5.5f, clockwise: true).To(13.5f, 14).Open();
                break;
            case LibraryIcon.Building:
                p.Closed(3, 2.5f, 13, 2.5f, 13, 14, 3, 14);
                p.Line(6, 5.5f, 6.75f, 5.5f);
                p.Line(9.25f, 5.5f, 10, 5.5f);
                p.Line(6, 8.5f, 6.75f, 8.5f);
                p.Line(9.25f, 8.5f, 10, 8.5f);
                p.Poly(6.75f, 14, 6.75f, 11.5f, 9.25f, 11.5f, 9.25f, 14);
                break;
            case LibraryIcon.Sparkle:
                p.Closed(8, 1.5f, 9.5f, 6.5f, 14.5f, 8, 9.5f, 9.5f, 8, 14.5f, 6.5f, 9.5f, 1.5f, 8, 6.5f, 6.5f);
                break;
            case LibraryIcon.Trash:
                p.Line(2, 4, 14, 4);
                p.Poly(6, 4, 6, 2, 10, 2, 10, 4);
                p.Poly(3.75f, 4, 4.5f, 14, 11.5f, 14, 12.25f, 4);
                break;
            case LibraryIcon.Link:
                p.Poly(9, 2.5f, 13.5f, 2.5f, 13.5f, 7);
                p.Line(13.5f, 2.5f, 7.5f, 8.5f);
                p.Poly(11.5f, 9.5f, 11.5f, 13.5f, 2.5f, 13.5f, 2.5f, 4.5f, 6.5f, 4.5f);
                break;
            case LibraryIcon.Check:
                p.Poly(3, 8.5f, 6.5f, 12, 13, 4.5f);
                break;
        }
    }

    private sealed class Pen(float originX, float originY, float scale, DrawColor color)
    {
        private readonly List<PathFigure> strokes = [];
        private readonly List<DrawCommand> circles = [];

        public DrawPoint Map(float x, float y) => new(originX + x * scale, originY + y * scale);

        public float Scale => scale;

        public void Line(float x1, float y1, float x2, float y2)
        {
            DrawPoint end = Map(x2, y2);
            strokes.Add(new PathFigure(Map(x1, y1), [new LineToSegment(end.X, end.Y)], IsClosed: false));
        }

        public void Poly(params float[] xy) => strokes.Add(Build(xy, closed: false));

        public void Closed(params float[] xy) => strokes.Add(Build(xy, closed: true));

        public void Circle(float cx, float cy, float r)
        {
            DrawPoint centre = Map(cx, cy);
            float radius = r * scale;
            circles.Add(new EllipseCommand(new DrawRect(centre.X - radius, centre.Y - radius, radius * 2, radius * 2),
                Stroke: color, StrokeWidth: StrokeAtGrid * scale));
        }

        public FigureBuilder Figure(float x, float y) => new(this, x, y);

        public void Add(PathFigure figure) => strokes.Add(figure);

        public IReadOnlyList<DrawCommand> Finish()
        {
            List<DrawCommand> commands = [];
            if (strokes.Count > 0)
            {
                commands.Add(new PathCommand(strokes.ToArray(), Stroke: color, StrokeWidth: StrokeAtGrid * scale));
            }

            commands.AddRange(circles);
            return commands.ToArray();
        }

        private PathFigure Build(float[] xy, bool closed)
        {
            var segments = new PathSegment[xy.Length / 2 - 1];
            for (int i = 2; i + 1 < xy.Length; i += 2)
            {
                DrawPoint point = Map(xy[i], xy[i + 1]);
                segments[i / 2 - 1] = new LineToSegment(point.X, point.Y);
            }

            return new PathFigure(Map(xy[0], xy[1]), segments, closed);
        }
    }

    private sealed class FigureBuilder(Pen pen, float x, float y)
    {
        private readonly List<PathSegment> segments = [];

        public FigureBuilder To(float tx, float ty)
        {
            DrawPoint point = pen.Map(tx, ty);
            segments.Add(new LineToSegment(point.X, point.Y));
            return this;
        }

        public FigureBuilder Arc(float tx, float ty, float r, bool clockwise)
        {
            DrawPoint point = pen.Map(tx, ty);
            segments.Add(new ArcToSegment(point.X, point.Y, r * pen.Scale, r * pen.Scale, SweepClockwise: clockwise));
            return this;
        }

        public void Open() => pen.Add(new PathFigure(pen.Map(x, y), segments.ToArray(), IsClosed: false));
    }
}
