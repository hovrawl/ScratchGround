namespace ScratchGround.Visualiser.Graph;

internal static class GraphLayout
{
    internal static WorldRect? Bounds(GraphModel graph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        if (graph.Nodes.Count == 0)
        {
            return null;
        }

        double left = graph.Nodes.Min(node => node.Bounds.X);
        double top = graph.Nodes.Min(node => node.Bounds.Y);
        double right = graph.Nodes.Max(node => node.Bounds.Right);
        double bottom = graph.Nodes.Max(node => node.Bounds.Bottom);
        return new WorldRect(left, top, right - left, bottom - top);
    }

    internal static CubicCurve Route(GraphEdge edge, GraphNode source, GraphNode target, int routeIndex)
    {
        ArgumentNullException.ThrowIfNull(edge);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        if (source.Id == target.Id)
        {
            WorldRect bounds = source.Bounds;
            WorldPoint start = new(bounds.X + bounds.Width * .36, bounds.Y);
            WorldPoint end = new(bounds.X + bounds.Width * .64, bounds.Y);
            return new(start,
                new(bounds.X - bounds.Width * .25, bounds.Y - bounds.Height * 1.8),
                new(bounds.Right + bounds.Width * .25, bounds.Y - bounds.Height * 1.8), end);
        }

        WorldRect sourceBounds = source.Bounds;
        WorldRect targetBounds = target.Bounds;
        WorldPoint sourceCenter = new(sourceBounds.X + sourceBounds.Width / 2,
            sourceBounds.Y + sourceBounds.Height / 2);
        WorldPoint targetCenter = new(targetBounds.X + targetBounds.Width / 2,
            targetBounds.Y + targetBounds.Height / 2);
        double dx = targetCenter.X - sourceCenter.X;
        double dy = targetCenter.Y - sourceCenter.Y;
        double bend = routeIndex % 2 == 0 ? 1 : -1;

        if (Math.Abs(dx) >= Math.Abs(dy))
        {
            double direction = Math.Sign(dx);
            WorldPoint start = new(direction > 0 ? sourceBounds.Right : sourceBounds.X, sourceCenter.Y);
            WorldPoint end = new(direction > 0 ? targetBounds.X : targetBounds.Right, targetCenter.Y);
            double gap = Math.Abs(end.X - start.X);
            double handle = gap > 0 ? Math.Min(Math.Max(8, gap * .42), gap * .48) : Math.Max(44, Math.Abs(dx) * .2);
            double offset = bend * Math.Min(38, Math.Max(16, Math.Abs(dy) * .16 + 16));
            return new(start,
                new(start.X + direction * handle, start.Y + offset),
                new(end.X - direction * handle, end.Y + offset), end);
        }

        double verticalDirection = Math.Sign(dy);
        WorldPoint verticalStart = new(sourceCenter.X, verticalDirection > 0 ? sourceBounds.Bottom : sourceBounds.Y);
        WorldPoint verticalEnd = new(targetCenter.X, verticalDirection > 0 ? targetBounds.Y : targetBounds.Bottom);
        double verticalGap = Math.Abs(verticalEnd.Y - verticalStart.Y);
        double verticalHandle = verticalGap > 0
            ? Math.Min(Math.Max(8, verticalGap * .42), verticalGap * .48)
            : Math.Max(44, Math.Abs(dy) * .2);
        double horizontalOffset = bend * Math.Min(38, Math.Max(16, Math.Abs(dx) * .16 + 16));
        return new(verticalStart,
            new(verticalStart.X + horizontalOffset, verticalStart.Y + verticalDirection * verticalHandle),
            new(verticalEnd.X + horizontalOffset, verticalEnd.Y - verticalDirection * verticalHandle), verticalEnd);
    }
}

internal readonly record struct CubicCurve(
    WorldPoint Start,
    WorldPoint Control1,
    WorldPoint Control2,
    WorldPoint End)
{
    internal WorldPoint PointAt(double amount)
    {
        if (!double.IsFinite(amount))
        {
            throw new ArgumentOutOfRangeException(nameof(amount));
        }

        double t = Math.Clamp(amount, 0, 1);
        double inverse = 1 - t;
        return new(
            inverse * inverse * inverse * Start.X + 3 * inverse * inverse * t * Control1.X +
            3 * inverse * t * t * Control2.X + t * t * t * End.X,
            inverse * inverse * inverse * Start.Y + 3 * inverse * inverse * t * Control1.Y +
            3 * inverse * t * t * Control2.Y + t * t * t * End.Y);
    }

    internal WorldPoint TangentAt(double amount)
    {
        if (!double.IsFinite(amount))
        {
            throw new ArgumentOutOfRangeException(nameof(amount));
        }

        double t = Math.Clamp(amount, 0, 1);
        double inverse = 1 - t;
        return new(
            3 * inverse * inverse * (Control1.X - Start.X) +
            6 * inverse * t * (Control2.X - Control1.X) + 3 * t * t * (End.X - Control2.X),
            3 * inverse * inverse * (Control1.Y - Start.Y) +
            6 * inverse * t * (Control2.Y - Control1.Y) + 3 * t * t * (End.Y - Control2.Y));
    }

    internal WorldRect ControlBounds
    {
        get
        {
            double left = Math.Min(Math.Min(Start.X, End.X), Math.Min(Control1.X, Control2.X));
            double top = Math.Min(Math.Min(Start.Y, End.Y), Math.Min(Control1.Y, Control2.Y));
            double right = Math.Max(Math.Max(Start.X, End.X), Math.Max(Control1.X, Control2.X));
            double bottom = Math.Max(Math.Max(Start.Y, End.Y), Math.Max(Control1.Y, Control2.Y));
            return new(left, top, right - left, bottom - top);
        }
    }

    internal IReadOnlyList<WorldPoint> Sample(int segmentCount)
    {
        if (segmentCount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(segmentCount));
        }

        var points = new WorldPoint[segmentCount + 1];
        for (int index = 0; index <= segmentCount; index++)
        {
            points[index] = PointAt((double)index / segmentCount);
        }

        return Array.AsReadOnly(points);
    }

    internal WorldPoint PointAtLengthFraction(double fraction, int segmentCount = 64)
    {
        if (!double.IsFinite(fraction) || fraction < 0 || fraction > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(fraction));
        }

        WorldPoint[] points = Sample(segmentCount).ToArray();
        double total = 0;
        for (int index = 1; index < points.Length; index++)
        {
            total += Distance(points[index - 1], points[index]);
        }

        if (!double.IsFinite(total) || total == 0)
        {
            return PointAt(fraction);
        }

        double target = total * fraction;
        double traversed = 0;
        for (int index = 1; index < points.Length; index++)
        {
            double segmentLength = Distance(points[index - 1], points[index]);
            if (traversed + segmentLength >= target || index == points.Length - 1)
            {
                double part = segmentLength == 0 ? 0 : (target - traversed) / segmentLength;
                return Lerp(points[index - 1], points[index], Math.Clamp(part, 0, 1));
            }

            traversed += segmentLength;
        }

        return End;
    }

    private static double Distance(WorldPoint left, WorldPoint right)
    {
        double x = Math.Abs(right.X - left.X);
        double y = Math.Abs(right.Y - left.Y);
        double largest = Math.Max(x, y);
        if (largest == 0)
        {
            return 0;
        }

        double smallest = Math.Min(x, y) / largest;
        return largest * Math.Sqrt(1 + smallest * smallest);
    }

    private static WorldPoint Lerp(WorldPoint start, WorldPoint end, double amount) =>
        new(start.X + (end.X - start.X) * amount, start.Y + (end.Y - start.Y) * amount);
}
