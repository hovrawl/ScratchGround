using System.Collections.Concurrent;
using ScratchGround;
using ScratchGround.Kit;

namespace ScratchGround.Designer.Shell;

/// <summary>The Designer's own button icons, drawn as vector strokes so they stay sharp at any scale.</summary>
internal enum DesignerIcon
{
    Plus,
    Minus,
    Close,
    ChevronDown,
    ChevronRight,
    ChevronsLeft,
    ChevronsRight,
    ExpandAll,
    CollapseAll,
    ArrowUp,
    ArrowDown,
    ArrowRight,
    Undo,
    Redo,
    Home,
    Folder,
    Save,
    Commit,
    Trash,
    Copy,
    AddChild,
    AddSibling,
    Play,
    Pause,
    Restart,
    Loop,
    StepBack,
    StepForward,
    SkipToEnd,
    Pencil,
    Eye,
    Tree,
    Widgets,
    Bolt,
    Devices,
    Source,
    Code,
    Sliders,
    Droplet,
    Curve,
    Shapes,
    Minimize,
    Maximize,
    Restore,
    Sun,
    Moon,
    Screen,
    Check
}

/// <summary>Marks an element as the slot for one <see cref="DesignerIcon"/>; the scene draws it over the slot.</summary>
/// <param name="Icon">The icon to draw.</param>
/// <param name="Color">The stroke (and fill, for solid icons) colour.</param>
internal sealed record DesignerIconAspect(DesignerIcon Icon, DrawColor Color) : IElementPaintAspect;

/// <summary>A button's full name, shown in the status bar while the button is hovered or pressed.</summary>
/// <param name="Name">The name, such as "Move down".</param>
internal sealed record DesignerButtonName(string Name) : IElementPaintAspect;

/// <summary>
/// Icon geometry on a 16 by 16 grid, scaled into the slot it is drawn in. Strokes are 1.5 units wide at 16 DIPs.
/// </summary>
internal static class DesignerIcons
{
    private const float Grid = 16f;
    private const float StrokeAtGrid = 1.5f;

    // The renderer treats the same command list as unchanged, so an icon drawn at the same place and colour as last
    // frame reuses its commands. Shared by every Designer in the process (several windows, or tests in parallel).
    private static readonly ConcurrentDictionary<(DesignerIcon, DrawRect, DrawColor), IReadOnlyList<DrawCommand>> Cache = new();

    public static IReadOnlyList<DrawCommand> Draw(DesignerIcon icon, DrawRect slot, DrawColor color)
    {
        // The Kit's own icons keep their commands themselves.
        if (KitShape(icon) is { } shared)
        {
            return shared.Draw(slot, color);
        }

        if (Cache.TryGetValue((icon, slot, color), out IReadOnlyList<DrawCommand>? cached))
        {
            return cached;
        }

        if (Cache.Count > 2048)
        {
            Cache.Clear();
        }

        float size = MathF.Min(slot.Width, slot.Height);
        var pen = new IconPen(slot.X + (slot.Width - size) * 0.5f, slot.Y + (slot.Height - size) * 0.5f, size / Grid, color);
        Describe(icon, pen);
        IReadOnlyList<DrawCommand> commands = pen.Finish();
        return Cache.GetOrAdd((icon, slot, color), commands);
    }

    private static KitIconShape? KitShape(DesignerIcon icon) => icon switch
    {
        DesignerIcon.Sun => KitIcons.Sun,
        DesignerIcon.Moon => KitIcons.Moon,
        DesignerIcon.Screen => KitIcons.Screen,
        DesignerIcon.Check => KitIcons.Check,
        _ => null
    };

    private static void Describe(DesignerIcon icon, IconPen p)
    {
        switch (icon)
        {
            case DesignerIcon.Plus:
                p.Line(8, 3, 8, 13);
                p.Line(3, 8, 13, 8);
                break;
            case DesignerIcon.Minus:
                p.Line(3, 8, 13, 8);
                break;
            case DesignerIcon.Close:
                p.Line(4, 4, 12, 12);
                p.Line(12, 4, 4, 12);
                break;
            case DesignerIcon.ChevronDown:
                p.Poly(4, 6, 8, 10, 12, 6);
                break;
            case DesignerIcon.ChevronRight:
                p.Poly(6, 4, 10, 8, 6, 12);
                break;
            case DesignerIcon.ChevronsLeft:
                p.Poly(8, 4, 4, 8, 8, 12);
                p.Poly(12.5f, 4, 8.5f, 8, 12.5f, 12);
                break;
            case DesignerIcon.ChevronsRight:
                p.Poly(8, 4, 12, 8, 8, 12);
                p.Poly(3.5f, 4, 7.5f, 8, 3.5f, 12);
                break;
            case DesignerIcon.ExpandAll:
                p.Poly(4, 6, 8, 2.5f, 12, 6);
                p.Poly(4, 10, 8, 13.5f, 12, 10);
                break;
            case DesignerIcon.CollapseAll:
                p.Poly(4, 2.5f, 8, 6, 12, 2.5f);
                p.Poly(4, 13.5f, 8, 10, 12, 13.5f);
                break;
            case DesignerIcon.ArrowUp:
                p.Line(8, 13.5f, 8, 3);
                p.Poly(3.5f, 7.5f, 8, 3, 12.5f, 7.5f);
                break;
            case DesignerIcon.ArrowDown:
                p.Line(8, 2.5f, 8, 13);
                p.Poly(3.5f, 8.5f, 8, 13, 12.5f, 8.5f);
                break;
            case DesignerIcon.ArrowRight:
                p.Line(2.5f, 8, 13, 8);
                p.Poly(8.5f, 3.5f, 13, 8, 8.5f, 12.5f);
                break;
            case DesignerIcon.Undo:
                p.Poly(5.5f, 2.5f, 2.5f, 5.5f, 5.5f, 8.5f);
                p.Figure(2.5f, 5.5f).To(10, 5.5f).Arc(10, 13, 3.75f, clockwise: true).To(5.5f, 13).Open();
                break;
            case DesignerIcon.Redo:
                p.Poly(10.5f, 2.5f, 13.5f, 5.5f, 10.5f, 8.5f);
                p.Figure(13.5f, 5.5f).To(6, 5.5f).Arc(6, 13, 3.75f, clockwise: false).To(10.5f, 13).Open();
                break;
            case DesignerIcon.Home:
                p.Poly(1.5f, 8, 8, 2, 14.5f, 8);
                p.Poly(3.5f, 6.5f, 3.5f, 13.5f, 12.5f, 13.5f, 12.5f, 6.5f);
                p.Poly(6.5f, 13.5f, 6.5f, 9.5f, 9.5f, 9.5f, 9.5f, 13.5f);
                break;
            case DesignerIcon.Folder:
                p.Closed(1.5f, 3, 6, 3, 7.5f, 4.75f, 14.5f, 4.75f, 14.5f, 13, 1.5f, 13);
                p.Line(1.5f, 6.75f, 14.5f, 6.75f);
                break;
            case DesignerIcon.Save:
                p.Closed(2.5f, 2.5f, 11, 2.5f, 13.5f, 5, 13.5f, 13.5f, 2.5f, 13.5f);
                p.Poly(5, 2.5f, 5, 5.75f, 10, 5.75f, 10, 2.5f);
                p.Poly(5, 13.5f, 5, 9.25f, 11, 9.25f, 11, 13.5f);
                break;
            case DesignerIcon.Commit:
                p.Circle(8, 8, 2.75f);
                p.Line(0.75f, 8, 5.25f, 8);
                p.Line(10.75f, 8, 15.25f, 8);
                break;
            case DesignerIcon.Trash:
                p.Line(2, 4, 14, 4);
                p.Poly(6, 4, 6, 2, 10, 2, 10, 4);
                p.Poly(3.75f, 4, 4.5f, 14, 11.5f, 14, 12.25f, 4);
                p.Line(6.5f, 6.75f, 6.5f, 11.25f);
                p.Line(9.5f, 6.75f, 9.5f, 11.25f);
                break;
            case DesignerIcon.Copy:
                p.Closed(5.5f, 5.5f, 13.5f, 5.5f, 13.5f, 13.5f, 5.5f, 13.5f);
                p.Poly(2.5f, 10.5f, 2.5f, 2.5f, 10.5f, 2.5f);
                break;
            case DesignerIcon.AddChild:
                p.Poly(2.5f, 2, 2.5f, 8.5f, 6.5f, 8.5f);
                p.Line(11.25f, 5, 11.25f, 12);
                p.Line(7.75f, 8.5f, 14.75f, 8.5f);
                break;
            case DesignerIcon.AddSibling:
                p.Line(2.5f, 2, 2.5f, 14);
                p.Line(10, 4.5f, 10, 11.5f);
                p.Line(6.5f, 8, 13.5f, 8);
                break;
            case DesignerIcon.Play:
                p.Solid(4.5f, 2.75f, 13, 8, 4.5f, 13.25f);
                break;
            case DesignerIcon.Pause:
                p.Solid(3.75f, 3, 6.75f, 3, 6.75f, 13, 3.75f, 13);
                p.Solid(9.25f, 3, 12.25f, 3, 12.25f, 13, 9.25f, 13);
                break;
            case DesignerIcon.Restart:
                p.Line(3.5f, 3, 3.5f, 13);
                p.Solid(12.75f, 3, 5.5f, 8, 12.75f, 13);
                break;
            case DesignerIcon.Loop:
                p.Poly(2.5f, 10, 2.5f, 5, 12.5f, 5);
                p.Poly(10.5f, 2.75f, 12.75f, 5, 10.5f, 7.25f);
                p.Poly(13.5f, 6, 13.5f, 11, 3.5f, 11);
                p.Poly(5.5f, 8.75f, 3.25f, 11, 5.5f, 13.25f);
                break;
            case DesignerIcon.StepBack:
                p.Poly(10, 4, 6, 8, 10, 12);
                break;
            case DesignerIcon.StepForward:
                p.Poly(6, 4, 10, 8, 6, 12);
                break;
            case DesignerIcon.SkipToEnd:
                p.Line(12.5f, 3, 12.5f, 13);
                p.Solid(3.25f, 3, 10.5f, 8, 3.25f, 13);
                break;
            case DesignerIcon.Pencil:
                p.Closed(10.75f, 2.25f, 13.75f, 5.25f, 5.5f, 13.5f, 2.5f, 13.5f, 2.5f, 10.5f);
                p.Line(9, 4, 12, 7);
                break;
            case DesignerIcon.Eye:
                p.Figure(1.25f, 8).Quad(8, 1.5f, 14.75f, 8).Quad(8, 14.5f, 1.25f, 8).Close();
                p.Circle(8, 8, 2.25f);
                break;
            case DesignerIcon.Tree:
                p.Closed(2, 1.75f, 7, 1.75f, 7, 5.25f, 2, 5.25f);
                p.Closed(9, 6.25f, 14, 6.25f, 14, 9.75f, 9, 9.75f);
                p.Closed(9, 10.75f, 14, 10.75f, 14, 14.25f, 9, 14.25f);
                p.Poly(4.5f, 5.25f, 4.5f, 12.5f, 9, 12.5f);
                p.Line(4.5f, 8, 9, 8);
                break;
            case DesignerIcon.Widgets:
                p.Closed(2, 2, 7, 2, 7, 7, 2, 7);
                p.Closed(9, 2, 14, 2, 14, 7, 9, 7);
                p.Closed(2, 9, 7, 9, 7, 14, 2, 14);
                p.Closed(9, 9, 14, 9, 14, 14, 9, 14);
                break;
            case DesignerIcon.Bolt:
                p.Closed(9.5f, 1.25f, 3, 9, 7.75f, 9, 6.5f, 14.75f, 13, 7, 8.25f, 7);
                break;
            case DesignerIcon.Devices:
                p.Closed(1.25f, 2.75f, 10.75f, 2.75f, 10.75f, 9.75f, 1.25f, 9.75f);
                p.Line(4, 12.5f, 8, 12.5f);
                p.Closed(12, 5.5f, 15, 5.5f, 15, 13.5f, 12, 13.5f);
                break;
            case DesignerIcon.Source:
                p.Closed(3, 1.5f, 9.5f, 1.5f, 13, 5, 13, 14.5f, 3, 14.5f);
                p.Poly(9.5f, 1.5f, 9.5f, 5, 13, 5);
                p.Poly(6.75f, 8, 5.25f, 10, 6.75f, 12);
                p.Poly(9.25f, 8, 10.75f, 10, 9.25f, 12);
                break;
            case DesignerIcon.Code:
                p.Poly(5.5f, 4, 1.75f, 8, 5.5f, 12);
                p.Poly(10.5f, 4, 14.25f, 8, 10.5f, 12);
                p.Line(9.25f, 2.5f, 6.75f, 13.5f);
                break;
            case DesignerIcon.Sliders:
                p.Line(1.5f, 4.5f, 7.75f, 4.5f);
                p.Circle(10, 4.5f, 2.25f);
                p.Line(12.25f, 4.5f, 14.5f, 4.5f);
                p.Line(1.5f, 11.5f, 3.75f, 11.5f);
                p.Circle(6, 11.5f, 2.25f);
                p.Line(8.25f, 11.5f, 14.5f, 11.5f);
                break;
            case DesignerIcon.Droplet:
                p.Figure(8, 1.5f).Cubic(5.5f, 4.75f, 3.25f, 7.25f, 3.25f, 9.75f).Cubic(3.25f, 12.5f, 5.25f, 14.5f, 8, 14.5f)
                    .Cubic(10.75f, 14.5f, 12.75f, 12.5f, 12.75f, 9.75f).Cubic(12.75f, 7.25f, 10.5f, 4.75f, 8, 1.5f).Close();
                break;
            case DesignerIcon.Curve:
                p.Poly(1.75f, 1.75f, 1.75f, 14.25f, 14.25f, 14.25f);
                p.Figure(3.5f, 12.5f).Cubic(8, 12.5f, 8, 3.5f, 14, 3.5f).Open();
                break;
            case DesignerIcon.Shapes:
                p.Closed(8, 1.25f, 11.75f, 7, 4.25f, 7);
                p.Circle(5, 11.25f, 3.25f);
                p.Closed(9.5f, 8.5f, 14.5f, 8.5f, 14.5f, 13.5f, 9.5f, 13.5f);
                break;
            case DesignerIcon.Minimize:
                p.Line(3, 11.5f, 13, 11.5f);
                break;
            case DesignerIcon.Maximize:
                p.Closed(3, 3, 13, 3, 13, 13, 3, 13);
                break;
            case DesignerIcon.Restore:
                p.Closed(2.5f, 5.5f, 10.5f, 5.5f, 10.5f, 13.5f, 2.5f, 13.5f);
                p.Poly(5.5f, 5.5f, 5.5f, 2.5f, 13.5f, 2.5f, 13.5f, 10.5f, 10.5f, 10.5f);
                break;
        }
    }

    // Collects an icon's strokes (one path command for all of them) and solid shapes, in grid units.
    private sealed class IconPen(float originX, float originY, float scale, DrawColor color)
    {
        private readonly List<PathFigure> strokes = [];
        private readonly List<PathFigure> solids = [];
        private readonly List<DrawCommand> circles = [];

        public DrawPoint Map(float x, float y) => new(originX + x * scale, originY + y * scale);

        public void Line(float x1, float y1, float x2, float y2) =>
            strokes.Add(new PathFigure(Map(x1, y1), [ToSegment(x2, y2)], IsClosed: false));

        public void Poly(params float[] xy) => strokes.Add(Build(xy, closed: false));

        public void Closed(params float[] xy) => strokes.Add(Build(xy, closed: true));

        public void Solid(params float[] xy) => solids.Add(Build(xy, closed: true));

        public void Circle(float cx, float cy, float r)
        {
            DrawPoint centre = Map(cx, cy);
            float radius = r * scale;
            circles.Add(new EllipseCommand(new DrawRect(centre.X - radius, centre.Y - radius, radius * 2, radius * 2),
                Stroke: color, StrokeWidth: StrokeAtGrid * scale));
        }

        public FigureBuilder Figure(float x, float y) => new(this, x, y);

        public IReadOnlyList<DrawCommand> Finish()
        {
            List<DrawCommand> commands = [];
            if (solids.Count > 0)
            {
                commands.Add(new PathCommand(solids.ToArray(), Fill: color, FillRule: PathFillRule.NonZero));
            }

            if (strokes.Count > 0)
            {
                commands.Add(new PathCommand(strokes.ToArray(), Stroke: color, StrokeWidth: StrokeAtGrid * scale));
            }

            commands.AddRange(circles);
            return commands.ToArray();
        }

        internal void AddStroke(PathFigure figure) => strokes.Add(figure);

        private LineToSegment ToSegment(float x, float y)
        {
            DrawPoint point = Map(x, y);
            return new LineToSegment(point.X, point.Y);
        }

        private PathFigure Build(float[] xy, bool closed)
        {
            var segments = new PathSegment[xy.Length / 2 - 1];
            for (int i = 2; i + 1 < xy.Length; i += 2)
            {
                segments[i / 2 - 1] = ToSegment(xy[i], xy[i + 1]);
            }

            return new PathFigure(Map(xy[0], xy[1]), segments, closed);
        }

        internal sealed class FigureBuilder(IconPen pen, float x, float y)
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
                segments.Add(new ArcToSegment(point.X, point.Y, r * pen.ScaleFactor, r * pen.ScaleFactor,
                    SweepClockwise: clockwise));
                return this;
            }

            public FigureBuilder Quad(float cx, float cy, float tx, float ty)
            {
                DrawPoint control = pen.Map(cx, cy);
                DrawPoint end = pen.Map(tx, ty);
                segments.Add(new QuadraticBezierToSegment(control.X, control.Y, end.X, end.Y));
                return this;
            }

            public FigureBuilder Cubic(float c1x, float c1y, float c2x, float c2y, float tx, float ty)
            {
                DrawPoint c1 = pen.Map(c1x, c1y);
                DrawPoint c2 = pen.Map(c2x, c2y);
                DrawPoint end = pen.Map(tx, ty);
                segments.Add(new CubicBezierToSegment(c1.X, c1.Y, c2.X, c2.Y, end.X, end.Y));
                return this;
            }

            public void Open() => pen.AddStroke(new PathFigure(pen.Map(x, y), segments.ToArray(), IsClosed: false));

            public void Close() => pen.AddStroke(new PathFigure(pen.Map(x, y), segments.ToArray(), IsClosed: true));
        }

        public float ScaleFactor => scale;
    }
}
