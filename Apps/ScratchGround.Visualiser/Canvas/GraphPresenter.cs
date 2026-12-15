using ScratchGround;
using ScratchGround.Visualiser.Graph;

namespace ScratchGround.Visualiser.Canvas;

internal sealed class GraphPresenter
{
    private const int CurveSegments = 24;
    private const int PulseSegments = 48;
    private const double PulsePeriodSeconds = 1.8;
    private const double ArrowSizeDips = 10;
    private static readonly DrawColor EdgeColor = new(.39f, .52f, .68f, .92f);
    private static readonly DrawColor PulseColor = new(.98f, .83f, .36f);
    private static readonly DrawColor CardSurface = new(.075f, .095f, .145f);
    private static readonly DrawColor CardBorder = new(.25f, .32f, .44f);
    private static readonly TextStyle TitleStyle = new("Segoe UI", 14, 600);
    private static readonly TextStyle DetailStyle = new("Segoe UI", 11);

    internal GraphNode? HitTestNode(GraphModel graph, CanvasCamera camera, DrawRect viewport,
        double xDips, double yDips)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(camera);
        if (!Contains(viewport, xDips, yDips))
        {
            return null;
        }

        for (int index = graph.Nodes.Count - 1; index >= 0; index--)
        {
            GraphNode node = graph.Nodes[index];
            ViewBounds bounds = Project(node.Bounds, camera, viewport);
            if (TryToDrawRect(bounds, out _) && ContainsRounded(bounds, xDips, yDips, Math.Min(10 * camera.Zoom,
                    Math.Min(bounds.Width, bounds.Height) / 2)))
            {
                return node;
            }
        }

        return null;
    }

    internal ElementFrame PresentFrame(ElementFrame frame, GraphModel graph, CanvasCamera camera,
        string? selectedNodeId, double timeSeconds)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(camera);
        if (frame.Commands.Count != frame.CommandSources.Count)
        {
            throw new InvalidOperationException("Command provenance must align before graph commands are composed.");
        }

        ArrangedElement viewport = frame.Elements.SingleOrDefault(element => element.Id == "graph-viewport")
                                   ?? throw new InvalidOperationException("The graph viewport is missing from the frame.");
        IReadOnlyList<DrawCommand> graphCommands = CreateCommands(
            graph, camera, viewport.Bounds, selectedNodeId, timeSeconds);
        int insertionIndex = -1;
        int lastViewportCommandIndex = -1;
        for (int index = 0; index < frame.CommandSources.Count; index++)
        {
            if (frame.CommandSources[index].ElementPath == viewport.Path)
            {
                lastViewportCommandIndex = index + 1;
                if (frame.Commands[index] is RoundedBorderCommand)
                {
                    insertionIndex = index;
                    break;
                }
            }
        }

        if (insertionIndex < 0)
        {
            insertionIndex = lastViewportCommandIndex;
        }

        if (insertionIndex < 0)
        {
            throw new InvalidOperationException("The graph viewport must produce a drawing command before composition.");
        }

        var commands = new List<DrawCommand>(frame.Commands.Count + graphCommands.Count);
        commands.AddRange(frame.Commands.Take(insertionIndex));
        commands.AddRange(graphCommands);
        commands.AddRange(frame.Commands.Skip(insertionIndex));

        var sources = new List<DrawCommandSource>(frame.CommandSources.Count + graphCommands.Count);
        sources.AddRange(frame.CommandSources.Take(insertionIndex));
        sources.AddRange(Enumerable.Repeat(new DrawCommandSource(viewport.Path), graphCommands.Count));
        sources.AddRange(frame.CommandSources.Skip(insertionIndex));

        return frame with
        {
            Commands = Array.AsReadOnly(commands.ToArray()),
            CommandSources = Array.AsReadOnly(sources.ToArray())
        };
    }

    internal IReadOnlyList<DrawCommand> CreateCommands(GraphModel graph, CanvasCamera camera, DrawRect viewport,
        string? selectedNodeId, double timeSeconds)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(camera);
        if (!double.IsFinite(timeSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(timeSeconds));
        }

        if (!float.IsFinite(viewport.X) || !float.IsFinite(viewport.Y) ||
            !float.IsFinite(viewport.Width) || !float.IsFinite(viewport.Height) ||
            viewport.Width <= 0 || viewport.Height <= 0 ||
            !float.IsFinite(viewport.Right) || !float.IsFinite(viewport.Bottom))
        {
            return Array.Empty<DrawCommand>();
        }

        var commands = new List<DrawCommand>();
        commands.Add(new PushClipCommand(viewport));

        for (int edgeIndex = 0; edgeIndex < graph.Edges.Count; edgeIndex++)
        {
            GraphEdge edge = graph.Edges[edgeIndex];
            CubicCurve worldCurve = GraphLayout.Route(edge, graph.FindNode(edge.SourceId)!,
                graph.FindNode(edge.TargetId)!, edgeIndex);
            CubicCurve viewCurve = Project(worldCurve, camera, viewport);
            if (!Intersects(viewCurve.ControlBounds, viewport, ArrowSizeDips + 2))
            {
                continue;
            }

            IReadOnlyList<WorldPoint> samples = viewCurve.Sample(CurveSegments);
            float lineWidth = (float)Math.Clamp(camera.Zoom * 2.2, 1.2, 4.5);
            for (int sampleIndex = 1; sampleIndex < samples.Count; sampleIndex++)
            {
                AddClippedLine(commands, samples[sampleIndex - 1], samples[sampleIndex], viewport,
                    lineWidth, EdgeColor);
            }

            foreach ((WorldPoint start, WorldPoint end) in CreateArrowhead(viewCurve, ArrowSizeDips))
            {
                AddClippedLine(commands, start, end, viewport, lineWidth, EdgeColor);
            }

            double pulseFraction = PulseFraction(timeSeconds, edgeIndex);
            WorldPoint pulse = viewCurve.PointAtLengthFraction(pulseFraction, PulseSegments);
            AddPulse(commands, pulse, 7.5 + 3 * (.5 + .5 * Math.Sin(timeSeconds * 2.4 + edgeIndex)));
        }

        foreach (GraphNode node in graph.Nodes)
        {
            ViewBounds projected = Project(node.Bounds, camera, viewport);
            if (!Intersects(projected, viewport) || !TryToDrawRect(projected, out DrawRect bounds))
            {
                continue;
            }

            float radius = MathF.Min(10 * (float)camera.Zoom, MathF.Min(bounds.Width, bounds.Height) / 2);
            commands.Add(new RoundedRectangleCommand(bounds, radius, CardSurface));
            bool selected = node.Id == selectedNodeId;
            commands.Add(new RoundedBorderCommand(bounds, radius, selected ? 2.5f : 1, selected
                ? new(.45f, .78f, .98f)
                : CardBorder));

            float padding = MathF.Min(12 * (float)camera.Zoom, MathF.Min(bounds.Width, bounds.Height) * .16f);
            float textWidth = MathF.Max(0, bounds.Width - padding * 2);
            float titleSize = (float)Math.Clamp(14 * camera.Zoom, 8, 15);
            float detailSize = (float)Math.Clamp(11 * camera.Zoom, 7, 12);
            float titleHeight = MathF.Min(bounds.Height - padding, titleSize + 4);
            var titleBounds = new DrawRect(bounds.X + padding, bounds.Y + padding, textWidth, MathF.Max(0, titleHeight));
            float detailY = titleBounds.Bottom + MathF.Min(3, padding / 3);
            var detailBounds = new DrawRect(bounds.X + padding, detailY, textWidth,
                MathF.Max(0, bounds.Bottom - padding - detailY));
            commands.Add(new TextBoxCommand(node.Title, TitleStyle with { Size = titleSize }, titleBounds, false,
                new(.92f, .95f, .99f)));
            commands.Add(new TextBoxCommand(node.Detail, DetailStyle with { Size = detailSize }, detailBounds, false,
                node.Accent));
        }

        commands.Add(new PopClipCommand());
        return Array.AsReadOnly(commands.ToArray());
    }

    internal static double PulseFraction(double timeSeconds, int edgeIndex)
    {
        if (!double.IsFinite(timeSeconds) || edgeIndex < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(timeSeconds));
        }

        double progress = timeSeconds / PulsePeriodSeconds + edgeIndex * .17320508;
        return progress - Math.Floor(progress);
    }

    internal static IReadOnlyList<(WorldPoint Start, WorldPoint End)> CreateArrowhead(CubicCurve curve, double size)
    {
        if (!double.IsFinite(size) || size <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(size));
        }

        WorldPoint tangent = curve.TangentAt(1);
        double largest = Math.Max(Math.Abs(tangent.X), Math.Abs(tangent.Y));
        double length = largest == 0
            ? 0
            : largest * Math.Sqrt(Math.Pow(tangent.X / largest, 2) + Math.Pow(tangent.Y / largest, 2));
        if (!double.IsFinite(length) || length == 0)
        {
            return Array.Empty<(WorldPoint Start, WorldPoint End)>();
        }

        double directionX = tangent.X / length;
        double directionY = tangent.Y / length;
        double baseX = curve.End.X - directionX * size;
        double baseY = curve.End.Y - directionY * size;
        double halfWidth = size * .48;
        WorldPoint left = new(baseX - directionY * halfWidth, baseY + directionX * halfWidth);
        WorldPoint right = new(baseX + directionY * halfWidth, baseY - directionX * halfWidth);
        return Array.AsReadOnly(new[] { (curve.End, left), (curve.End, right) });
    }

    private static CubicCurve Project(CubicCurve curve, CanvasCamera camera, DrawRect viewport) => new(
        camera.WorldToView(curve.Start, viewport), camera.WorldToView(curve.Control1, viewport),
        camera.WorldToView(curve.Control2, viewport), camera.WorldToView(curve.End, viewport));

    private static ViewBounds Project(WorldRect bounds, CanvasCamera camera, DrawRect viewport)
    {
        WorldPoint topLeft = camera.WorldToView(new(bounds.X, bounds.Y), viewport);
        return new(topLeft.X, topLeft.Y, bounds.Width * camera.Zoom, bounds.Height * camera.Zoom);
    }

    private static bool Contains(DrawRect viewport, double x, double y) =>
        double.IsFinite(x) && double.IsFinite(y) && x >= viewport.X && x < viewport.Right &&
        y >= viewport.Y && y < viewport.Bottom;

    private static bool ContainsRounded(ViewBounds bounds, double x, double y, double radius)
    {
        if (!bounds.Contains(x, y))
        {
            return false;
        }

        if (radius <= 0)
        {
            return true;
        }

        double nearestX = Math.Clamp(x, bounds.X + radius, bounds.Right - radius);
        double nearestY = Math.Clamp(y, bounds.Y + radius, bounds.Bottom - radius);
        double dx = x - nearestX;
        double dy = y - nearestY;
        return dx * dx + dy * dy <= radius * radius;
    }

    private static bool Intersects(ViewBounds bounds, DrawRect viewport, double padding = 0) =>
        double.IsFinite(bounds.X) && double.IsFinite(bounds.Y) && double.IsFinite(bounds.Width) &&
        double.IsFinite(bounds.Height) && bounds.X <= viewport.Right + padding &&
        bounds.Right >= viewport.X - padding && bounds.Y <= viewport.Bottom + padding &&
        bounds.Bottom >= viewport.Y - padding;

    private static bool Intersects(WorldRect bounds, DrawRect viewport, double padding = 0) =>
        Intersects(new ViewBounds(bounds.X, bounds.Y, bounds.Width, bounds.Height), viewport, padding);

    private static void AddPulse(List<DrawCommand> commands, WorldPoint point, double diameter)
    {
        if (!TryFloat(point.X, out float x) || !TryFloat(point.Y, out float y) ||
            !TryFloat(diameter, out float size))
        {
            return;
        }

        commands.Add(new RoundedRectangleCommand(new(x - size / 2, y - size / 2, size, size), size / 2, PulseColor));
    }

    private static void AddClippedLine(List<DrawCommand> commands, WorldPoint start, WorldPoint end,
        DrawRect viewport, float width, DrawColor color)
    {
        if (!TryClipSegment(start, end, viewport, out WorldPoint clippedStart, out WorldPoint clippedEnd) ||
            !TryFloat(clippedStart.X, out float startX) || !TryFloat(clippedStart.Y, out float startY) ||
            !TryFloat(clippedEnd.X, out float endX) || !TryFloat(clippedEnd.Y, out float endY))
        {
            return;
        }

        commands.Add(new LineSegmentCommand(startX, startY, endX, endY, width, color));
    }

    private static bool TryClipSegment(WorldPoint start, WorldPoint end, DrawRect viewport,
        out WorldPoint clippedStart, out WorldPoint clippedEnd)
    {
        clippedStart = default;
        clippedEnd = default;
        double dx = end.X - start.X;
        double dy = end.Y - start.Y;
        if (!double.IsFinite(start.X) || !double.IsFinite(start.Y) || !double.IsFinite(dx) || !double.IsFinite(dy))
        {
            return false;
        }

        double first = 0;
        double last = 1;
        if (!ClipTest(-dx, start.X - viewport.X, ref first, ref last) ||
            !ClipTest(dx, viewport.Right - start.X, ref first, ref last) ||
            !ClipTest(-dy, start.Y - viewport.Y, ref first, ref last) ||
            !ClipTest(dy, viewport.Bottom - start.Y, ref first, ref last))
        {
            return false;
        }

        clippedStart = new(start.X + first * dx, start.Y + first * dy);
        clippedEnd = new(start.X + last * dx, start.Y + last * dy);
        return double.IsFinite(clippedStart.X) && double.IsFinite(clippedStart.Y) &&
               double.IsFinite(clippedEnd.X) && double.IsFinite(clippedEnd.Y);
    }

    private static bool ClipTest(double p, double q, ref double first, ref double last)
    {
        if (p == 0)
        {
            return q >= 0;
        }

        double ratio = q / p;
        if (p < 0)
        {
            if (ratio > last)
            {
                return false;
            }

            first = Math.Max(first, ratio);
        }
        else
        {
            if (ratio < first)
            {
                return false;
            }

            last = Math.Min(last, ratio);
        }

        return true;
    }

    private static bool TryToDrawRect(ViewBounds bounds, out DrawRect rectangle)
    {
        rectangle = default;
        if (bounds.Width <= 0 || bounds.Height <= 0 || !TryFloat(bounds.X, out float x) ||
            !TryFloat(bounds.Y, out float y) || !TryFloat(bounds.Width, out float width) ||
            !TryFloat(bounds.Height, out float height) || !float.IsFinite(x + width) ||
            !float.IsFinite(y + height))
        {
            return false;
        }

        rectangle = new(x, y, width, height);
        return true;
    }

    private static bool TryFloat(double value, out float result)
    {
        result = (float)value;
        return double.IsFinite(value) && float.IsFinite(result);
    }

    private readonly record struct ViewBounds(double X, double Y, double Width, double Height)
    {
        internal double Right => X + Width;
        internal double Bottom => Y + Height;

        internal bool Contains(double x, double y) =>
            x >= X && x < Right && y >= Y && y < Bottom;
    }
}
