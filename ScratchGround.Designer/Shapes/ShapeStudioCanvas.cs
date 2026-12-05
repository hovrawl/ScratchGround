using ScratchGround;
using ScratchGround.Designer.Model;

namespace ScratchGround.Designer.Shapes;

public enum ShapeToolKind
{
    SelectMove,
    AddPoint,
    AddCurve,
    AddEllipse
}

public enum ShapeHandleKind
{
    StartPoint,
    SegmentEnd,
    Control1,
    Control2,
    EllipseCenter,
    EllipseResize
}

public readonly record struct ShapeHandleRef(int LayerIndex, int SegmentIndex, ShapeHandleKind Kind);

public sealed class ShapeStudioCanvas
{
    private static readonly DrawColor BackdropColor = new(0.05f, 0.065f, 0.10f);
    private static readonly DrawColor CanvasBgColor = new(0.08f, 0.10f, 0.15f);
    private static readonly DrawColor CanvasBorderColor = new(0.28f, 0.36f, 0.52f);
    private static readonly DrawColor GridColor = new(0.15f, 0.19f, 0.28f, 0.65f);
    private static readonly DrawColor MajorGridColor = new(0.22f, 0.28f, 0.40f, 0.85f);
    private static readonly DrawColor GuideLineColor = new(0.95f, 0.72f, 0.28f, 0.75f);
    private static readonly DrawColor VertexFillColor = new(0.32f, 0.72f, 1.00f);
    private static readonly DrawColor SelectedHandleFillColor = new(1.00f, 0.78f, 0.24f);
    private static readonly DrawColor ControlFillColor = new(0.96f, 0.48f, 0.74f);
    private static readonly DrawColor HandleStrokeColor = new(0.04f, 0.05f, 0.08f);
    private static readonly DrawColor TitleColor = new(0.90f, 0.94f, 1.00f);
    private static readonly DrawColor MutedColor = new(0.62f, 0.70f, 0.82f);
    private static readonly TextStyle TitleStyle = new("Segoe UI", 12, 600);
    private static readonly TextStyle HintStyle = new("Segoe UI", 11, 400);

    public ShapeToolKind ActiveTool { get; set; } = ShapeToolKind.SelectMove;
    public bool SnapToGrid { get; set; } = true;
    public float GridStep { get; set; } = 0.05f;
    public int SelectedLayerIndex { get; set; }
    public int SelectedSegmentIndex { get; set; } = -1;
    public ShapeHandleRef? ActiveDragHandle { get; private set; }
    public DrawRect LastCanvasRect { get; private set; }

    public ElementFrame ComposeIntoViewport(
        ElementFrame shellFrame,
        string viewportElementId,
        CustomShapeSpec? shape)
    {
        ArrangedElement? viewport = shellFrame.Elements.FirstOrDefault(e =>
            string.Equals(e.Id, viewportElementId, StringComparison.Ordinal));
        if (viewport is null)
        {
            return shellFrame;
        }

        DrawRect vp = viewport.Bounds;
        var commands = new List<DrawCommand>
        {
            new PushClipCommand(vp),
            new RoundedRectangleCommand(vp, 0f, BackdropColor)
        };

        float headerH = 28f;
        float pad = 20f;
        float availW = Math.Max(40f, vp.Width - pad * 2f);
        float availH = Math.Max(40f, vp.Height - headerH - pad * 2f);
        float side = Math.Min(availW, availH);
        DrawRect canvas = new(
            vp.X + (vp.Width - side) * 0.5f,
            vp.Y + headerH + (vp.Height - headerH - side) * 0.5f,
            side,
            side);
        LastCanvasRect = canvas;

        string headerText = shape is null
            ? "Shape Studio — Create or select a custom shape"
            : $"Shape Studio: {shape.Name} ({shape.EffectiveLayers.Count} layer(s))  •  Tool: {ActiveTool}  •  Snap: {(SnapToGrid ? "ON" : "OFF")}";
        commands.Add(new TextBoxCommand(
            headerText,
            TitleStyle,
            new DrawRect(vp.X + 12f, vp.Y + 6f, Math.Max(0f, vp.Width - 24f), 20f),
            Wrap: false,
            TitleColor));

        commands.Add(new RoundedRectangleCommand(canvas, 6f, CanvasBgColor));
        DrawGrid(commands, canvas);

        if (shape is not null)
        {
            // Render the actual vector shape in the canvas
            commands.AddRange(ShapeGeometryMapper.ToDrawCommands(shape, canvas));

            // Render interactive handles for the selected layer
            if (SelectedLayerIndex >= 0 && SelectedLayerIndex < shape.EffectiveLayers.Count)
            {
                DrawLayerHandles(commands, canvas, shape.EffectiveLayers[SelectedLayerIndex], SelectedLayerIndex);
            }
        }
        else
        {
            commands.Add(new TextBoxCommand(
                "Use the Shape toolbar to add a preset or blank vector shape.",
                HintStyle,
                new DrawRect(canvas.X + 16f, canvas.Y + canvas.Height * 0.45f, Math.Max(0f, canvas.Width - 32f), 24f),
                Wrap: false,
                MutedColor));
        }

        commands.Add(new RoundedBorderCommand(canvas, 6f, 1.5f, CanvasBorderColor));
        commands.Add(new PopClipCommand());

        return SpliceIntoViewport(shellFrame, viewport, commands);
    }

    public ShapeHandleRef? HitTestHandle(CustomShapeSpec shape, float viewportX, float viewportY, float tolerance = 10f)
    {
        if (LastCanvasRect.Width <= 0f || LastCanvasRect.Height <= 0f ||
            SelectedLayerIndex < 0 || SelectedLayerIndex >= shape.EffectiveLayers.Count)
        {
            return null;
        }

        ShapeLayerSpec layer = shape.EffectiveLayers[SelectedLayerIndex];
        float tolSq = tolerance * tolerance;
        ShapeHandleRef? best = null;
        float bestDistSq = tolSq;

        void Test(float nx, float ny, ShapeHandleRef candidate)
        {
            float px = LastCanvasRect.X + nx * LastCanvasRect.Width;
            float py = LastCanvasRect.Y + ny * LastCanvasRect.Height;
            float dx = viewportX - px;
            float dy = viewportY - py;
            float d2 = dx * dx + dy * dy;
            if (d2 <= bestDistSq)
            {
                bestDistSq = d2;
                best = candidate;
            }
        }

        if (layer.Kind == ShapeLayerKind.Ellipse)
        {
            Test(layer.EllipseX + layer.EllipseWidth * 0.5f, layer.EllipseY + layer.EllipseHeight * 0.5f,
                new ShapeHandleRef(SelectedLayerIndex, -1, ShapeHandleKind.EllipseCenter));
            Test(layer.EllipseX + layer.EllipseWidth, layer.EllipseY + layer.EllipseHeight,
                new ShapeHandleRef(SelectedLayerIndex, -1, ShapeHandleKind.EllipseResize));
            return best;
        }

        ShapePointSpec start = layer.EffectiveStart;
        Test(start.X, start.Y, new ShapeHandleRef(SelectedLayerIndex, -1, ShapeHandleKind.StartPoint));
        for (int i = 0; i < layer.EffectiveSegments.Count; i++)
        {
            ShapeSegmentSpec seg = layer.EffectiveSegments[i];
            Test(seg.EndX, seg.EndY, new ShapeHandleRef(SelectedLayerIndex, i, ShapeHandleKind.SegmentEnd));
            if (seg.Kind is ShapeSegmentKind.QuadraticBezier or ShapeSegmentKind.CubicBezier)
            {
                Test(seg.Control1X, seg.Control1Y, new ShapeHandleRef(SelectedLayerIndex, i, ShapeHandleKind.Control1));
            }

            if (seg.Kind == ShapeSegmentKind.CubicBezier)
            {
                Test(seg.Control2X, seg.Control2Y, new ShapeHandleRef(SelectedLayerIndex, i, ShapeHandleKind.Control2));
            }
        }

        return best;
    }

    public bool TryToNormalized(float viewportX, float viewportY, out ShapePointSpec point)
    {
        if (LastCanvasRect.Width <= 0f || LastCanvasRect.Height <= 0f ||
            viewportX < LastCanvasRect.X || viewportX > LastCanvasRect.Right ||
            viewportY < LastCanvasRect.Y || viewportY > LastCanvasRect.Bottom)
        {
            point = default;
            return false;
        }

        float nx = Math.Clamp((viewportX - LastCanvasRect.X) / LastCanvasRect.Width, 0f, 1f);
        float ny = Math.Clamp((viewportY - LastCanvasRect.Y) / LastCanvasRect.Height, 0f, 1f);
        if (SnapToGrid && GridStep > 0f)
        {
            nx = MathF.Round(nx / GridStep) * GridStep;
            ny = MathF.Round(ny / GridStep) * GridStep;
        }

        point = new ShapePointSpec(Math.Clamp(nx, 0f, 1f), Math.Clamp(ny, 0f, 1f));
        return true;
    }

    public bool BeginPointer(CustomShapeSpec shape, float viewportX, float viewportY, out CustomShapeSpec updatedShape)
    {
        updatedShape = shape;
        if (!TryToNormalized(viewportX, viewportY, out ShapePointSpec norm))
        {
            return false;
        }

        if (ActiveTool == ShapeToolKind.SelectMove)
        {
            ShapeHandleRef? hit = HitTestHandle(shape, viewportX, viewportY);
            ActiveDragHandle = hit;
            if (hit is { } handle)
            {
                SelectedLayerIndex = handle.LayerIndex;
                SelectedSegmentIndex = handle.SegmentIndex;
                return true;
            }

            return false;
        }

        if (ActiveTool is ShapeToolKind.AddPoint or ShapeToolKind.AddCurve)
        {
            updatedShape = AppendPoint(
                shape,
                SelectedLayerIndex,
                norm,
                ActiveTool == ShapeToolKind.AddCurve ? ShapeSegmentKind.QuadraticBezier : ShapeSegmentKind.Line);
            SelectedLayerIndex = Math.Clamp(SelectedLayerIndex, 0, Math.Max(0, updatedShape.EffectiveLayers.Count - 1));
            if (SelectedLayerIndex < updatedShape.EffectiveLayers.Count)
            {
                SelectedSegmentIndex = updatedShape.EffectiveLayers[SelectedLayerIndex].EffectiveSegments.Count - 1;
            }

            return true;
        }

        if (ActiveTool == ShapeToolKind.AddEllipse)
        {
            var layers = shape.EffectiveLayers.ToList();
            float size = 0.30f;
            float ex = Math.Clamp(norm.X - size * 0.5f, 0f, 1f - size);
            float ey = Math.Clamp(norm.Y - size * 0.5f, 0f, 1f - size);
            layers.Add(new ShapeLayerSpec(
                $"ellipse-{layers.Count + 1}",
                ShapeLayerKind.Ellipse,
                Fill: new DrawColorSpec(0.20f, 0.44f, 0.80f, 0.65f),
                Stroke: new DrawColorSpec(0.56f, 0.82f, 1.00f, 1f),
                StrokeWidth: 2f,
                EllipseX: ex,
                EllipseY: ey,
                EllipseWidth: size,
                EllipseHeight: size));
            updatedShape = shape with { Layers = layers };
            SelectedLayerIndex = layers.Count - 1;
            SelectedSegmentIndex = -1;
            return true;
        }

        return false;
    }

    public bool DragPointer(CustomShapeSpec shape, float viewportX, float viewportY, out CustomShapeSpec updatedShape)
    {
        updatedShape = shape;
        if (ActiveDragHandle is not { } handle || LastCanvasRect.Width <= 0f || LastCanvasRect.Height <= 0f)
        {
            return false;
        }

        float nx = Math.Clamp((viewportX - LastCanvasRect.X) / LastCanvasRect.Width, 0f, 1f);
        float ny = Math.Clamp((viewportY - LastCanvasRect.Y) / LastCanvasRect.Height, 0f, 1f);
        if (SnapToGrid && GridStep > 0f)
        {
            nx = MathF.Round(nx / GridStep) * GridStep;
            ny = MathF.Round(ny / GridStep) * GridStep;
        }

        updatedShape = UpdateHandle(shape, handle, new ShapePointSpec(Math.Clamp(nx, 0f, 1f), Math.Clamp(ny, 0f, 1f)));
        return !ReferenceEquals(updatedShape, shape);
    }

    public void EndPointer() => ActiveDragHandle = null;

    public static CustomShapeSpec UpdateHandle(CustomShapeSpec shape, ShapeHandleRef handle, ShapePointSpec point)
    {
        var layers = shape.EffectiveLayers.ToList();
        if (handle.LayerIndex < 0 || handle.LayerIndex >= layers.Count)
        {
            return shape;
        }

        ShapeLayerSpec layer = layers[handle.LayerIndex];
        if (layer.Kind == ShapeLayerKind.Ellipse)
        {
            if (handle.Kind == ShapeHandleKind.EllipseCenter)
            {
                float ex = Math.Clamp(point.X - layer.EllipseWidth * 0.5f, 0f, Math.Max(0f, 1f - layer.EllipseWidth));
                float ey = Math.Clamp(point.Y - layer.EllipseHeight * 0.5f, 0f, Math.Max(0f, 1f - layer.EllipseHeight));
                layers[handle.LayerIndex] = layer with { EllipseX = ex, EllipseY = ey };
            }
            else if (handle.Kind == ShapeHandleKind.EllipseResize)
            {
                float w = Math.Clamp(point.X - layer.EllipseX, 0.04f, 1f - layer.EllipseX);
                float h = Math.Clamp(point.Y - layer.EllipseY, 0.04f, 1f - layer.EllipseY);
                layers[handle.LayerIndex] = layer with { EllipseWidth = w, EllipseHeight = h };
            }

            return shape with { Layers = layers };
        }

        if (handle.Kind == ShapeHandleKind.StartPoint)
        {
            layers[handle.LayerIndex] = layer with { Start = point };
            return shape with { Layers = layers };
        }

        var segments = layer.EffectiveSegments.ToList();
        if (handle.SegmentIndex < 0 || handle.SegmentIndex >= segments.Count)
        {
            return shape;
        }

        ShapeSegmentSpec seg = segments[handle.SegmentIndex];
        segments[handle.SegmentIndex] = handle.Kind switch
        {
            ShapeHandleKind.SegmentEnd => seg with { EndX = point.X, EndY = point.Y },
            ShapeHandleKind.Control1 => seg with { Control1X = point.X, Control1Y = point.Y },
            ShapeHandleKind.Control2 => seg with { Control2X = point.X, Control2Y = point.Y },
            _ => seg
        };
        layers[handle.LayerIndex] = layer with { Segments = segments };
        return shape with { Layers = layers };
    }

    public static CustomShapeSpec AppendPoint(
        CustomShapeSpec shape,
        int layerIndex,
        ShapePointSpec point,
        ShapeSegmentKind segmentKind = ShapeSegmentKind.Line)
    {
        var layers = shape.EffectiveLayers.ToList();
        if (layers.Count == 0 || layerIndex < 0 || layerIndex >= layers.Count || layers[layerIndex].Kind != ShapeLayerKind.Path)
        {
            layers.Add(new ShapeLayerSpec(
                $"path-{layers.Count + 1}",
                ShapeLayerKind.Path,
                Fill: new DrawColorSpec(0.22f, 0.48f, 0.88f, 0.65f),
                Stroke: new DrawColorSpec(0.60f, 0.84f, 1.00f, 1f),
                StrokeWidth: 2f,
                IsClosed: true,
                Start: point,
                Segments: Array.Empty<ShapeSegmentSpec>()));
            return shape with { Layers = layers };
        }

        ShapeLayerSpec layer = layers[layerIndex];
        var segments = layer.EffectiveSegments.ToList();
        ShapePointSpec prev = segments.Count == 0
            ? layer.EffectiveStart
            : new ShapePointSpec(segments[^1].EndX, segments[^1].EndY);

        float midX = (prev.X + point.X) * 0.5f;
        float midY = Math.Clamp((prev.Y + point.Y) * 0.5f - 0.12f, 0f, 1f);
        ShapeSegmentSpec next = segmentKind switch
        {
            ShapeSegmentKind.QuadraticBezier => new ShapeSegmentSpec(
                ShapeSegmentKind.QuadraticBezier, point.X, point.Y, Control1X: midX, Control1Y: midY),
            ShapeSegmentKind.CubicBezier => new ShapeSegmentSpec(
                ShapeSegmentKind.CubicBezier,
                point.X,
                point.Y,
                Control1X: prev.X + (point.X - prev.X) * 0.33f,
                Control1Y: Math.Clamp(prev.Y - 0.12f, 0f, 1f),
                Control2X: prev.X + (point.X - prev.X) * 0.67f,
                Control2Y: Math.Clamp(point.Y + 0.12f, 0f, 1f)),
            ShapeSegmentKind.Arc => new ShapeSegmentSpec(
                ShapeSegmentKind.Arc, point.X, point.Y, RadiusX: 0.25f, RadiusY: 0.25f),
            _ => new ShapeSegmentSpec(ShapeSegmentKind.Line, point.X, point.Y)
        };

        segments.Add(next);
        layers[layerIndex] = layer with { Segments = segments };
        return shape with { Layers = layers };
    }

    public static CustomShapeSpec ConvertSegmentKind(
        CustomShapeSpec shape, int layerIndex, int segmentIndex, ShapeSegmentKind newKind)
    {
        var layers = shape.EffectiveLayers.ToList();
        if (layerIndex < 0 || layerIndex >= layers.Count || layers[layerIndex].Kind != ShapeLayerKind.Path)
        {
            return shape;
        }

        ShapeLayerSpec layer = layers[layerIndex];
        var segments = layer.EffectiveSegments.ToList();
        if (segmentIndex < 0 || segmentIndex >= segments.Count)
        {
            return shape;
        }

        ShapePointSpec prev = segmentIndex == 0
            ? layer.EffectiveStart
            : new ShapePointSpec(segments[segmentIndex - 1].EndX, segments[segmentIndex - 1].EndY);
        ShapeSegmentSpec seg = segments[segmentIndex];
        float midX = (prev.X + seg.EndX) * 0.5f;
        float midY = Math.Clamp((prev.Y + seg.EndY) * 0.5f - 0.10f, 0f, 1f);

        segments[segmentIndex] = newKind switch
        {
            ShapeSegmentKind.Line => new ShapeSegmentSpec(ShapeSegmentKind.Line, seg.EndX, seg.EndY),
            ShapeSegmentKind.QuadraticBezier => new ShapeSegmentSpec(
                ShapeSegmentKind.QuadraticBezier, seg.EndX, seg.EndY,
                Control1X: seg.Kind is ShapeSegmentKind.QuadraticBezier or ShapeSegmentKind.CubicBezier ? seg.Control1X : midX,
                Control1Y: seg.Kind is ShapeSegmentKind.QuadraticBezier or ShapeSegmentKind.CubicBezier ? seg.Control1Y : midY),
            ShapeSegmentKind.CubicBezier => new ShapeSegmentSpec(
                ShapeSegmentKind.CubicBezier, seg.EndX, seg.EndY,
                Control1X: prev.X + (seg.EndX - prev.X) * 0.33f,
                Control1Y: midY,
                Control2X: prev.X + (seg.EndX - prev.X) * 0.67f,
                Control2Y: Math.Clamp((prev.Y + seg.EndY) * 0.5f + 0.10f, 0f, 1f)),
            ShapeSegmentKind.Arc => new ShapeSegmentSpec(
                ShapeSegmentKind.Arc, seg.EndX, seg.EndY, RadiusX: 0.25f, RadiusY: 0.25f),
            _ => seg
        };

        layers[layerIndex] = layer with { Segments = segments };
        return shape with { Layers = layers };
    }

    private static void DrawGrid(List<DrawCommand> commands, DrawRect canvas)
    {
        for (int i = 1; i < 10; i++)
        {
            float t = i / 10f;
            DrawColor color = i == 5 ? MajorGridColor : GridColor;
            float x = canvas.X + canvas.Width * t;
            float y = canvas.Y + canvas.Height * t;
            commands.Add(new LineSegmentCommand(x, canvas.Y, x, canvas.Bottom, 1f, color));
            commands.Add(new LineSegmentCommand(canvas.X, y, canvas.Right, y, 1f, color));
        }
    }

    private void DrawLayerHandles(List<DrawCommand> commands, DrawRect canvas, ShapeLayerSpec layer, int layerIndex)
    {
        if (layer.Kind == ShapeLayerKind.Ellipse)
        {
            float cx = canvas.X + (layer.EllipseX + layer.EllipseWidth * 0.5f) * canvas.Width;
            float cy = canvas.Y + (layer.EllipseY + layer.EllipseHeight * 0.5f) * canvas.Height;
            float rx = canvas.X + (layer.EllipseX + layer.EllipseWidth) * canvas.Width;
            float ry = canvas.Y + (layer.EllipseY + layer.EllipseHeight) * canvas.Height;
            commands.Add(new LineSegmentCommand(cx, cy, rx, ry, 1f, GuideLineColor));
            DrawHandleDot(commands, cx, cy, VertexFillColor, 5f);
            DrawHandleDot(commands, rx, ry, ControlFillColor, 5f);
            return;
        }

        ShapePointSpec prev = layer.EffectiveStart;
        float sx = canvas.X + prev.X * canvas.Width;
        float sy = canvas.Y + prev.Y * canvas.Height;
        DrawHandleDot(commands, sx, sy, SelectedSegmentIndex == -1 ? SelectedHandleFillColor : VertexFillColor, 5.5f);

        for (int i = 0; i < layer.EffectiveSegments.Count; i++)
        {
            ShapeSegmentSpec seg = layer.EffectiveSegments[i];
            float ex = canvas.X + seg.EndX * canvas.Width;
            float ey = canvas.Y + seg.EndY * canvas.Height;
            float px = canvas.X + prev.X * canvas.Width;
            float py = canvas.Y + prev.Y * canvas.Height;

            if (seg.Kind == ShapeSegmentKind.QuadraticBezier)
            {
                float c1x = canvas.X + seg.Control1X * canvas.Width;
                float c1y = canvas.Y + seg.Control1Y * canvas.Height;
                commands.Add(new LineSegmentCommand(px, py, c1x, c1y, 1f, GuideLineColor));
                commands.Add(new LineSegmentCommand(c1x, c1y, ex, ey, 1f, GuideLineColor));
                DrawHandleDot(commands, c1x, c1y, ControlFillColor, 4.5f);
            }
            else if (seg.Kind == ShapeSegmentKind.CubicBezier)
            {
                float c1x = canvas.X + seg.Control1X * canvas.Width;
                float c1y = canvas.Y + seg.Control1Y * canvas.Height;
                float c2x = canvas.X + seg.Control2X * canvas.Width;
                float c2y = canvas.Y + seg.Control2Y * canvas.Height;
                commands.Add(new LineSegmentCommand(px, py, c1x, c1y, 1f, GuideLineColor));
                commands.Add(new LineSegmentCommand(ex, ey, c2x, c2y, 1f, GuideLineColor));
                DrawHandleDot(commands, c1x, c1y, ControlFillColor, 4.5f);
                DrawHandleDot(commands, c2x, c2y, ControlFillColor, 4.5f);
            }

            bool isSelected = layerIndex == SelectedLayerIndex && i == SelectedSegmentIndex;
            DrawHandleDot(commands, ex, ey, isSelected ? SelectedHandleFillColor : VertexFillColor, isSelected ? 6f : 5f);
            prev = new ShapePointSpec(seg.EndX, seg.EndY);
        }
    }

    private static void DrawHandleDot(List<DrawCommand> commands, float cx, float cy, DrawColor fill, float radius)
    {
        var rect = new DrawRect(cx - radius, cy - radius, radius * 2f, radius * 2f);
        commands.Add(new EllipseCommand(rect, Fill: fill, Stroke: HandleStrokeColor, StrokeWidth: 1.5f));
    }

    private static ElementFrame SpliceIntoViewport(
        ElementFrame frame,
        ArrangedElement viewport,
        IReadOnlyList<DrawCommand> injectedCommands)
    {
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
            return frame;
        }

        var commands = new List<DrawCommand>(frame.Commands.Count + injectedCommands.Count);
        commands.AddRange(frame.Commands.Take(insertionIndex));
        commands.AddRange(injectedCommands);
        commands.AddRange(frame.Commands.Skip(insertionIndex));

        var sources = new List<DrawCommandSource>(frame.CommandSources.Count + injectedCommands.Count);
        sources.AddRange(frame.CommandSources.Take(insertionIndex));
        sources.AddRange(Enumerable.Repeat(new DrawCommandSource(viewport.Path), injectedCommands.Count));
        sources.AddRange(frame.CommandSources.Skip(insertionIndex));

        return frame with
        {
            Commands = Array.AsReadOnly(commands.ToArray()),
            CommandSources = Array.AsReadOnly(sources.ToArray())
        };
    }
}
