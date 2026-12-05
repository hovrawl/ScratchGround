using ScratchGround;

namespace ScratchGround.Designer.Model;

public enum ShapeLayerKind
{
    Path,
    Ellipse
}

public enum ShapeSegmentKind
{
    Line,
    QuadraticBezier,
    CubicBezier,
    Arc
}

/// <summary>A normalized 2D point in 0..1 shape space.</summary>
public readonly record struct ShapePointSpec(float X, float Y);

public sealed record ShapeSegmentSpec(
    ShapeSegmentKind Kind,
    float EndX,
    float EndY,
    float Control1X = 0f,
    float Control1Y = 0f,
    float Control2X = 0f,
    float Control2Y = 0f,
    float RadiusX = 0.25f,
    float RadiusY = 0.25f,
    float RotationDegrees = 0f,
    bool IsLargeArc = false,
    bool SweepClockwise = true);

public sealed record ShapeLayerSpec(
    string Id,
    ShapeLayerKind Kind,
    DrawColorSpec? Fill = null,
    DrawColorSpec? Stroke = null,
    float StrokeWidth = 2f,
    bool IsClosed = true,
    PathFillRule FillRule = PathFillRule.EvenOdd,
    ShapePointSpec? Start = null,
    IReadOnlyList<ShapeSegmentSpec>? Segments = null,
    float EllipseX = 0.1f,
    float EllipseY = 0.1f,
    float EllipseWidth = 0.8f,
    float EllipseHeight = 0.8f)
{
    public IReadOnlyList<ShapeSegmentSpec> EffectiveSegments => Segments ?? Array.Empty<ShapeSegmentSpec>();
    public ShapePointSpec EffectiveStart => Start ?? new ShapePointSpec(0.2f, 0.2f);
}

public sealed record CustomShapeSpec(
    string Id,
    string Name,
    bool PreserveAspectRatio = true,
    IReadOnlyList<ShapeLayerSpec>? Layers = null)
{
    public IReadOnlyList<ShapeLayerSpec> EffectiveLayers => Layers ?? Array.Empty<ShapeLayerSpec>();
}

public static class ShapeGeometryMapper
{
    public static DrawRect ResolveContentBounds(DrawRect bounds, bool preserveAspectRatio)
    {
        if (!preserveAspectRatio || bounds.Width <= 0f || bounds.Height <= 0f)
        {
            return bounds;
        }

        float size = Math.Min(bounds.Width, bounds.Height);
        return new DrawRect(
            bounds.X + (bounds.Width - size) * 0.5f,
            bounds.Y + (bounds.Height - size) * 0.5f,
            size,
            size);
    }

    public static IReadOnlyList<DrawCommand> ToDrawCommands(CustomShapeSpec shape, DrawRect bounds)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (bounds.Width <= 0f || bounds.Height <= 0f || shape.EffectiveLayers.Count == 0)
        {
            return Array.Empty<DrawCommand>();
        }

        DrawRect area = ResolveContentBounds(bounds, shape.PreserveAspectRatio);
        var commands = new List<DrawCommand>(shape.EffectiveLayers.Count);
        foreach (ShapeLayerSpec layer in shape.EffectiveLayers)
        {
            DrawColor? fill = layer.Fill?.ToDrawColor();
            DrawColor? stroke = layer.Stroke?.ToDrawColor();
            float strokeWidth = Math.Max(0f, layer.StrokeWidth);

            if (layer.Kind == ShapeLayerKind.Ellipse)
            {
                DrawRect ellipseBounds = new(
                    area.X + layer.EllipseX * area.Width,
                    area.Y + layer.EllipseY * area.Height,
                    Math.Max(0f, layer.EllipseWidth * area.Width),
                    Math.Max(0f, layer.EllipseHeight * area.Height));
                commands.Add(new EllipseCommand(ellipseBounds, fill, stroke, strokeWidth));
                continue;
            }

            if (layer.EffectiveSegments.Count == 0)
            {
                continue;
            }

            ShapePointSpec start = layer.EffectiveStart;
            var segments = new List<PathSegment>(layer.EffectiveSegments.Count);
            foreach (ShapeSegmentSpec seg in layer.EffectiveSegments)
            {
                segments.Add(seg.Kind switch
                {
                    ShapeSegmentKind.Line => new LineToSegment(
                        MapX(seg.EndX, area),
                        MapY(seg.EndY, area)),
                    ShapeSegmentKind.QuadraticBezier => new QuadraticBezierToSegment(
                        MapX(seg.Control1X, area),
                        MapY(seg.Control1Y, area),
                        MapX(seg.EndX, area),
                        MapY(seg.EndY, area)),
                    ShapeSegmentKind.CubicBezier => new CubicBezierToSegment(
                        MapX(seg.Control1X, area),
                        MapY(seg.Control1Y, area),
                        MapX(seg.Control2X, area),
                        MapY(seg.Control2Y, area),
                        MapX(seg.EndX, area),
                        MapY(seg.EndY, area)),
                    ShapeSegmentKind.Arc => new ArcToSegment(
                        MapX(seg.EndX, area),
                        MapY(seg.EndY, area),
                        Math.Max(0f, seg.RadiusX * area.Width),
                        Math.Max(0f, seg.RadiusY * area.Height),
                        seg.RotationDegrees,
                        seg.IsLargeArc,
                        seg.SweepClockwise),
                    _ => new LineToSegment(MapX(seg.EndX, area), MapY(seg.EndY, area))
                });
            }

            var figure = new PathFigure(
                new DrawPoint(MapX(start.X, area), MapY(start.Y, area)),
                segments,
                layer.IsClosed);
            commands.Add(new PathCommand([figure], fill, stroke, strokeWidth, layer.FillRule));
        }

        return commands;
    }

    private static float MapX(float normX, DrawRect area) => area.X + normX * area.Width;
    private static float MapY(float normY, DrawRect area) => area.Y + normY * area.Height;
}

public static class ShapePresets
{
    public static CustomShapeSpec CreateStarBadge(string id = "star-badge") => new(
        id,
        "Star Badge",
        PreserveAspectRatio: true,
        Layers:
        [
            new ShapeLayerSpec(
                "ring",
                ShapeLayerKind.Ellipse,
                Fill: new DrawColorSpec(0.14f, 0.24f, 0.44f, 0.90f),
                Stroke: new DrawColorSpec(0.42f, 0.68f, 1.00f, 1f),
                StrokeWidth: 2f,
                EllipseX: 0.05f,
                EllipseY: 0.05f,
                EllipseWidth: 0.90f,
                EllipseHeight: 0.90f),
            new ShapeLayerSpec(
                "star",
                ShapeLayerKind.Path,
                Fill: new DrawColorSpec(0.98f, 0.78f, 0.24f, 1f),
                Stroke: new DrawColorSpec(1.00f, 0.93f, 0.64f, 1f),
                StrokeWidth: 1.5f,
                IsClosed: true,
                Start: new ShapePointSpec(0.50f, 0.16f),
                Segments:
                [
                    new ShapeSegmentSpec(ShapeSegmentKind.Line, 0.60f, 0.38f),
                    new ShapeSegmentSpec(ShapeSegmentKind.Line, 0.84f, 0.41f),
                    new ShapeSegmentSpec(ShapeSegmentKind.Line, 0.66f, 0.58f),
                    new ShapeSegmentSpec(ShapeSegmentKind.Line, 0.71f, 0.82f),
                    new ShapeSegmentSpec(ShapeSegmentKind.Line, 0.50f, 0.70f),
                    new ShapeSegmentSpec(ShapeSegmentKind.Line, 0.29f, 0.82f),
                    new ShapeSegmentSpec(ShapeSegmentKind.Line, 0.34f, 0.58f),
                    new ShapeSegmentSpec(ShapeSegmentKind.Line, 0.16f, 0.41f),
                    new ShapeSegmentSpec(ShapeSegmentKind.Line, 0.40f, 0.38f)
                ])
        ]);

    public static CustomShapeSpec CreateWaveRibbon(string id = "wave-ribbon") => new(
        id,
        "Wave Ribbon",
        PreserveAspectRatio: false,
        Layers:
        [
            new ShapeLayerSpec(
                "wave",
                ShapeLayerKind.Path,
                Fill: new DrawColorSpec(0.20f, 0.46f, 0.88f, 0.75f),
                Stroke: new DrawColorSpec(0.58f, 0.82f, 1.00f, 1f),
                StrokeWidth: 2f,
                IsClosed: true,
                Start: new ShapePointSpec(0.05f, 0.65f),
                Segments:
                [
                    new ShapeSegmentSpec(ShapeSegmentKind.CubicBezier, 0.95f, 0.45f, Control1X: 0.32f, Control1Y: 0.10f, Control2X: 0.68f, Control2Y: 0.90f),
                    new ShapeSegmentSpec(ShapeSegmentKind.Line, 0.95f, 0.85f),
                    new ShapeSegmentSpec(ShapeSegmentKind.Line, 0.05f, 0.85f)
                ])
        ]);

    public static CustomShapeSpec CreateCircleGlyph(string id = "circle-glyph") => new(
        id,
        "Circle Glyph",
        PreserveAspectRatio: true,
        Layers:
        [
            new ShapeLayerSpec(
                "outer",
                ShapeLayerKind.Ellipse,
                Fill: new DrawColorSpec(0.16f, 0.38f, 0.66f, 0.85f),
                Stroke: new DrawColorSpec(0.54f, 0.82f, 1.00f, 1f),
                StrokeWidth: 2f,
                EllipseX: 0.08f,
                EllipseY: 0.08f,
                EllipseWidth: 0.84f,
                EllipseHeight: 0.84f)
        ]);
}
