namespace ScratchGround;

internal enum DirtyRegionKind
{
    Unchanged,
    Partial,
    FullSurface
}

internal readonly record struct PixelDirtyRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}

internal readonly record struct DirtyRegionResult(DirtyRegionKind Kind, PixelDirtyRect Rect)
{
    public static DirtyRegionResult Unchanged => new(DirtyRegionKind.Unchanged, default);
    public static DirtyRegionResult FullSurface => new(DirtyRegionKind.FullSurface, default);
    public static DirtyRegionResult Partial(PixelDirtyRect rect) => new(DirtyRegionKind.Partial, rect);
}

/// <summary>
/// Computes conservative physical-pixel dirty rectangles between two draw-command frames so
/// DirectComposition can update only the changed region via <c>IDCompositionSurface::BeginDraw(&amp;rect, ...)</c>.
/// </summary>
internal static class FrameDirtyRegion
{
    private const float AntialiasMarginDips = 2f;
    private const double FullRedrawAreaRatio = 0.75;

    public static DirtyRegionResult Compute(
        IReadOnlyList<DrawCommand>? previous,
        IReadOnlyList<DrawCommand> current,
        int pixelWidth,
        int pixelHeight,
        uint dpi)
    {
        if (previous is null || pixelWidth <= 0 || pixelHeight <= 0 || dpi == 0)
        {
            return DirtyRegionResult.FullSurface;
        }

        int prevCount = previous.Count;
        int currCount = current.Count;

        int prefix = 0;
        int minCount = Math.Min(prevCount, currCount);
        while (prefix < minCount && CommandsEqual(previous[prefix], current[prefix]))
        {
            prefix++;
        }

        if (prefix == prevCount && prefix == currCount)
        {
            return DirtyRegionResult.Unchanged;
        }

        int suffix = 0;
        int maxSuffix = minCount - prefix;
        while (suffix < maxSuffix &&
               CommandsEqual(previous[prevCount - 1 - suffix], current[currCount - 1 - suffix]))
        {
            suffix++;
        }

        int prevEnd = prevCount - suffix;
        int currEnd = currCount - suffix;

        // Bounds inside a transform aren't screen coordinates: a change there, or to a transform, redraws everything.
        if (ChangedUnderTransform(previous, prefix, prevEnd) || ChangedUnderTransform(current, prefix, currEnd))
        {
            return DirtyRegionResult.FullSurface;
        }

        bool hasBounds = false;
        float minX = 0;
        float minY = 0;
        float maxX = 0;
        float maxY = 0;

        for (int i = prefix; i < prevEnd; i++)
        {
            if (!TryGetLogicalBounds(previous[i], out float left, out float top, out float right, out float bottom))
            {
                return DirtyRegionResult.FullSurface;
            }

            if (right > left && bottom > top)
            {
                Union(ref hasBounds, ref minX, ref minY, ref maxX, ref maxY, left, top, right, bottom);
            }
        }

        for (int i = prefix; i < currEnd; i++)
        {
            if (!TryGetLogicalBounds(current[i], out float left, out float top, out float right, out float bottom))
            {
                return DirtyRegionResult.FullSurface;
            }

            if (right > left && bottom > top)
            {
                Union(ref hasBounds, ref minX, ref minY, ref maxX, ref maxY, left, top, right, bottom);
            }
        }

        if (!hasBounds)
        {
            return DirtyRegionResult.Unchanged;
        }

        double scale = dpi / 96.0;
        int pixelLeft = Math.Clamp((int)Math.Floor(minX * scale), 0, pixelWidth);
        int pixelTop = Math.Clamp((int)Math.Floor(minY * scale), 0, pixelHeight);
        int pixelRight = Math.Clamp((int)Math.Ceiling(maxX * scale), 0, pixelWidth);
        int pixelBottom = Math.Clamp((int)Math.Ceiling(maxY * scale), 0, pixelHeight);

        if (pixelRight <= pixelLeft || pixelBottom <= pixelTop)
        {
            return DirtyRegionResult.Unchanged;
        }

        long dirtyArea = (long)(pixelRight - pixelLeft) * (pixelBottom - pixelTop);
        long fullArea = (long)pixelWidth * pixelHeight;
        if (dirtyArea >= fullArea * FullRedrawAreaRatio)
        {
            return DirtyRegionResult.FullSurface;
        }

        return DirtyRegionResult.Partial(new PixelDirtyRect(pixelLeft, pixelTop, pixelRight, pixelBottom));
    }

    public static DirtyRegionResult Compute(
        ReadOnlySpan<RenderCommand> previous,
        ReadOnlySpan<RenderCommand> current,
        bool hasPrevious,
        int pixelWidth,
        int pixelHeight,
        uint dpi)
    {
        if (!hasPrevious || pixelWidth <= 0 || pixelHeight <= 0 || dpi == 0)
        {
            return DirtyRegionResult.FullSurface;
        }

        int prevCount = previous.Length;
        int currCount = current.Length;

        int prefix = 0;
        int minCount = Math.Min(prevCount, currCount);
        while (prefix < minCount && RenderCommandsEqual(in previous[prefix], in current[prefix]))
        {
            prefix++;
        }

        if (prefix == prevCount && prefix == currCount)
        {
            return DirtyRegionResult.Unchanged;
        }

        int suffix = 0;
        int maxSuffix = minCount - prefix;
        while (suffix < maxSuffix &&
               RenderCommandsEqual(in previous[prevCount - 1 - suffix], in current[currCount - 1 - suffix]))
        {
            suffix++;
        }

        int prevEnd = prevCount - suffix;
        int currEnd = currCount - suffix;

        // Bounds inside a transform aren't screen coordinates: a change there, or to a transform, redraws everything.
        if (ChangedUnderTransform(previous, prefix, prevEnd) || ChangedUnderTransform(current, prefix, currEnd))
        {
            return DirtyRegionResult.FullSurface;
        }

        bool hasBounds = false;
        float minX = 0;
        float minY = 0;
        float maxX = 0;
        float maxY = 0;

        for (int i = prefix; i < prevEnd; i++)
        {
            if (!TryGetLogicalBounds(in previous[i], out float left, out float top, out float right, out float bottom))
            {
                return DirtyRegionResult.FullSurface;
            }

            if (right > left && bottom > top)
            {
                Union(ref hasBounds, ref minX, ref minY, ref maxX, ref maxY, left, top, right, bottom);
            }
        }

        for (int i = prefix; i < currEnd; i++)
        {
            if (!TryGetLogicalBounds(in current[i], out float left, out float top, out float right, out float bottom))
            {
                return DirtyRegionResult.FullSurface;
            }

            if (right > left && bottom > top)
            {
                Union(ref hasBounds, ref minX, ref minY, ref maxX, ref maxY, left, top, right, bottom);
            }
        }

        if (!hasBounds)
        {
            return DirtyRegionResult.Unchanged;
        }

        double scale = dpi / 96.0;
        int pixelLeft = Math.Clamp((int)Math.Floor(minX * scale), 0, pixelWidth);
        int pixelTop = Math.Clamp((int)Math.Floor(minY * scale), 0, pixelHeight);
        int pixelRight = Math.Clamp((int)Math.Ceiling(maxX * scale), 0, pixelWidth);
        int pixelBottom = Math.Clamp((int)Math.Ceiling(maxY * scale), 0, pixelHeight);

        if (pixelRight <= pixelLeft || pixelBottom <= pixelTop)
        {
            return DirtyRegionResult.Unchanged;
        }

        long dirtyArea = (long)(pixelRight - pixelLeft) * (pixelBottom - pixelTop);
        long fullArea = (long)pixelWidth * pixelHeight;
        if (dirtyArea >= fullArea * FullRedrawAreaRatio)
        {
            return DirtyRegionResult.FullSurface;
        }

        return DirtyRegionResult.Partial(new PixelDirtyRect(pixelLeft, pixelTop, pixelRight, pixelBottom));
    }

    /// <summary>Whether a transform is open at <paramref name="start"/>, or opens or closes before <paramref name="end"/>.</summary>
    private static bool ChangedUnderTransform(IReadOnlyList<DrawCommand> commands, int start, int end)
    {
        int depth = 0;
        for (int i = 0; i < end && i < commands.Count; i++)
        {
            switch (commands[i])
            {
                case PushTransformCommand:
                    if (i >= start)
                    {
                        return true;
                    }

                    depth++;
                    break;
                case PopTransformCommand:
                    if (i >= start)
                    {
                        return true;
                    }

                    depth--;
                    break;
            }

            if (i + 1 == start && depth > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static bool ChangedUnderTransform(ReadOnlySpan<RenderCommand> commands, int start, int end)
    {
        int depth = 0;
        for (int i = 0; i < end && i < commands.Length; i++)
        {
            RenderCommandKind kind = commands[i].Kind;
            if (kind is RenderCommandKind.PushTransform or RenderCommandKind.PopTransform)
            {
                if (i >= start)
                {
                    return true;
                }

                depth += kind == RenderCommandKind.PushTransform ? 1 : -1;
            }

            if (i + 1 == start && depth > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static bool RenderCommandsEqual(in RenderCommand left, in RenderCommand right)
    {
        if (left.Kind != right.Kind ||
            left.Flags != right.Flags ||
            left.Bounds != right.Bounds ||
            left.PrimaryColor != right.PrimaryColor ||
            left.SecondaryColor != right.SecondaryColor ||
            !left.Scalar1.Equals(right.Scalar1) ||
            !left.Scalar2.Equals(right.Scalar2) ||
            left.TextStyle != right.TextStyle ||
            !Equals(left.TextRuns, right.TextRuns))
        {
            return false;
        }

        if (ReferenceEquals(left.Payload, right.Payload))
        {
            return true;
        }

        if (left.Kind == RenderCommandKind.Path &&
            left.Payload is PathCommand leftPath &&
            right.Payload is PathCommand rightPath)
        {
            return PathsEqual(leftPath, rightPath);
        }

        return Equals(left.Payload, right.Payload);
    }

    private static bool TryGetLogicalBounds(
        in RenderCommand command, out float left, out float top, out float right, out float bottom)
    {
        switch (command.Kind)
        {
            case RenderCommandKind.RoundedRectangle:
            case RenderCommandKind.RoundedBorder:
            case RenderCommandKind.LinearGradientRect:
            case RenderCommandKind.GradientBorder:
            case RenderCommandKind.Image:
            case RenderCommandKind.SharedTexture:
            case RenderCommandKind.TextBox:
            case RenderCommandKind.TextEditor:
                return TryInflateRect(command.Bounds, AntialiasMarginDips, out left, out top, out right, out bottom);

            case RenderCommandKind.BoxShadow:
                if (command.Payload is BoxShadowCommand shadowCmd)
                {
                    float expand = MathF.Max(0, shadowCmd.Spread) + MathF.Max(0, shadowCmd.BlurRadius) * 2.5f + AntialiasMarginDips;
                    return TryInflateRect(
                        new DrawRect(shadowCmd.Bounds.X + shadowCmd.OffsetX, shadowCmd.Bounds.Y + shadowCmd.OffsetY,
                            shadowCmd.Bounds.Width, shadowCmd.Bounds.Height),
                        expand, out left, out top, out right, out bottom);
                }

                return ZeroBounds(out left, out top, out right, out bottom);

            case RenderCommandKind.Surface:
                return command.Payload is SurfaceCommand surfaceCmd
                    ? TryInflateRect(surfaceCmd.ComputePaintBounds(), AntialiasMarginDips, out left, out top, out right, out bottom)
                    : ZeroBounds(out left, out top, out right, out bottom);

            case RenderCommandKind.Ellipse:
                if (!float.IsFinite(command.Scalar1) || command.Scalar1 < 0)
                {
                    left = top = right = bottom = 0;
                    return false;
                }

                float ellipseMargin = AntialiasMarginDips + (command.HasSecondary ? command.Scalar1 * 0.5f : 0f);
                return TryInflateRect(command.Bounds, ellipseMargin, out left, out top, out right, out bottom);

            case RenderCommandKind.LineSegment:
                float startX = command.Bounds.X;
                float startY = command.Bounds.Y;
                float endX = command.Bounds.Width;
                float endY = command.Bounds.Height;
                float width = command.Scalar1;
                if (!float.IsFinite(startX) || !float.IsFinite(startY) ||
                    !float.IsFinite(endX) || !float.IsFinite(endY) ||
                    !float.IsFinite(width) || width <= 0)
                {
                    left = top = right = bottom = 0;
                    return false;
                }

                float lineMargin = width * 0.5f + AntialiasMarginDips;
                left = MathF.Min(startX, endX) - lineMargin;
                top = MathF.Min(startY, endY) - lineMargin;
                right = MathF.Max(startX, endX) + lineMargin;
                bottom = MathF.Max(startY, endY) + lineMargin;
                return IsFiniteRect(left, top, right, bottom);

            case RenderCommandKind.Path:
                return command.Payload is PathCommand path && TryGetPathBounds(path, out left, out top, out right, out bottom)
                    ? true
                    : ZeroBounds(out left, out top, out right, out bottom);

            case RenderCommandKind.PushClip:
            case RenderCommandKind.PopClip:
            default:
                return ZeroBounds(out left, out top, out right, out bottom);
        }
    }

    private static bool ZeroBounds(out float left, out float top, out float right, out float bottom)
    {
        left = top = right = bottom = 0;
        return false;
    }

    private static bool CommandsEqual(DrawCommand left, DrawCommand right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is PathCommand leftPath && right is PathCommand rightPath)
        {
            return PathsEqual(leftPath, rightPath);
        }

        return Equals(left, right);
    }

    private static bool PathsEqual(PathCommand left, PathCommand right)
    {
        if (left.Fill != right.Fill ||
            left.Stroke != right.Stroke ||
            !left.StrokeWidth.Equals(right.StrokeWidth) ||
            left.FillRule != right.FillRule)
        {
            return false;
        }

        IReadOnlyList<PathFigure>? leftFigures = left.Figures;
        IReadOnlyList<PathFigure>? rightFigures = right.Figures;
        if (ReferenceEquals(leftFigures, rightFigures))
        {
            return true;
        }

        if (leftFigures is null || rightFigures is null || leftFigures.Count != rightFigures.Count)
        {
            return false;
        }

        for (int i = 0; i < leftFigures.Count; i++)
        {
            PathFigure leftFigure = leftFigures[i];
            PathFigure rightFigure = rightFigures[i];
            if (ReferenceEquals(leftFigure, rightFigure))
            {
                continue;
            }

            if (leftFigure.Start != rightFigure.Start || leftFigure.IsClosed != rightFigure.IsClosed)
            {
                return false;
            }

            IReadOnlyList<PathSegment>? leftSegments = leftFigure.Segments;
            IReadOnlyList<PathSegment>? rightSegments = rightFigure.Segments;
            if (ReferenceEquals(leftSegments, rightSegments))
            {
                continue;
            }

            if (leftSegments is null || rightSegments is null || leftSegments.Count != rightSegments.Count)
            {
                return false;
            }

            for (int j = 0; j < leftSegments.Count; j++)
            {
                if (!Equals(leftSegments[j], rightSegments[j]))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static void Union(
        ref bool hasBounds,
        ref float minX,
        ref float minY,
        ref float maxX,
        ref float maxY,
        float left,
        float top,
        float right,
        float bottom)
    {
        if (!hasBounds)
        {
            minX = left;
            minY = top;
            maxX = right;
            maxY = bottom;
            hasBounds = true;
            return;
        }

        if (left < minX) minX = left;
        if (top < minY) minY = top;
        if (right > maxX) maxX = right;
        if (bottom > maxY) maxY = bottom;
    }

    private static bool TryGetLogicalBounds(
        DrawCommand command, out float left, out float top, out float right, out float bottom)
    {
        switch (command)
        {
            case RoundedRectangleCommand rounded:
                return TryInflateRect(rounded.Bounds, AntialiasMarginDips, out left, out top, out right, out bottom);

            case LinearGradientRectCommand gradientRect:
                return TryInflateRect(gradientRect.Bounds, AntialiasMarginDips, out left, out top, out right, out bottom);

            case RoundedBorderCommand border:
                return TryInflateRect(border.Bounds, AntialiasMarginDips, out left, out top, out right, out bottom);

            case GradientBorderCommand gradientBorder:
                return TryInflateRect(gradientBorder.Bounds, AntialiasMarginDips, out left, out top, out right, out bottom);

            case BoxShadowCommand shadow:
                float shadowExpand = MathF.Max(0, shadow.Spread) + MathF.Max(0, shadow.BlurRadius) * 2.5f + AntialiasMarginDips;
                return TryInflateRect(
                    new DrawRect(shadow.Bounds.X + shadow.OffsetX, shadow.Bounds.Y + shadow.OffsetY, shadow.Bounds.Width, shadow.Bounds.Height),
                    shadowExpand, out left, out top, out right, out bottom);

            case SurfaceCommand surface:
                return TryInflateRect(surface.ComputePaintBounds(), AntialiasMarginDips, out left, out top, out right, out bottom);

            case ImageCommand image:
                return TryInflateRect(image.Bounds, AntialiasMarginDips, out left, out top, out right, out bottom);

            case SharedTextureCommand texture:
                return TryInflateRect(texture.Bounds, AntialiasMarginDips, out left, out top, out right, out bottom);

            case TextBoxCommand label:
                return TryInflateRect(label.Bounds, AntialiasMarginDips, out left, out top, out right, out bottom);

            case TextEditorCommand editor:
                return TryInflateRect(editor.Bounds, AntialiasMarginDips, out left, out top, out right, out bottom);

            case EllipseCommand ellipse:
                if (!float.IsFinite(ellipse.StrokeWidth) || ellipse.StrokeWidth < 0)
                {
                    left = top = right = bottom = 0;
                    return false;
                }

                float ellipseMargin = AntialiasMarginDips + (ellipse.Stroke is not null ? ellipse.StrokeWidth * 0.5f : 0f);
                return TryInflateRect(ellipse.Bounds, ellipseMargin, out left, out top, out right, out bottom);

            case LineSegmentCommand line:
                if (!float.IsFinite(line.StartX) || !float.IsFinite(line.StartY) ||
                    !float.IsFinite(line.EndX) || !float.IsFinite(line.EndY) ||
                    !float.IsFinite(line.Width) || line.Width <= 0)
                {
                    left = top = right = bottom = 0;
                    return false;
                }

                float lineMargin = line.Width * 0.5f + AntialiasMarginDips;
                left = MathF.Min(line.StartX, line.EndX) - lineMargin;
                top = MathF.Min(line.StartY, line.EndY) - lineMargin;
                right = MathF.Max(line.StartX, line.EndX) + lineMargin;
                bottom = MathF.Max(line.StartY, line.EndY) + lineMargin;
                return IsFiniteRect(left, top, right, bottom);

            case PathCommand path:
                return TryGetPathBounds(path, out left, out top, out right, out bottom);

            case PushClipCommand:
            case PushRoundedClipCommand:
            case PopClipCommand:
            default:
                left = top = right = bottom = 0;
                return false;
        }
    }

    private static bool TryGetPathBounds(
        PathCommand path, out float left, out float top, out float right, out float bottom)
    {
        left = top = right = bottom = 0;
        if (path.Figures is null || !float.IsFinite(path.StrokeWidth) || path.StrokeWidth < 0)
        {
            return false;
        }

        if (path.Figures.Count == 0)
        {
            return true;
        }

        bool hasPoints = false;
        float minX = 0, minY = 0, maxX = 0, maxY = 0;

        for (int f = 0; f < path.Figures.Count; f++)
        {
            PathFigure figure = path.Figures[f];
            if (!TryIncludePoint(figure.Start.X, figure.Start.Y, ref hasPoints, ref minX, ref minY, ref maxX, ref maxY))
            {
                return false;
            }

            float curX = figure.Start.X;
            float curY = figure.Start.Y;

            for (int s = 0; s < figure.Segments.Count; s++)
            {
                switch (figure.Segments[s])
                {
                    case LineToSegment line:
                        if (!TryIncludePoint(line.X, line.Y, ref hasPoints, ref minX, ref minY, ref maxX, ref maxY))
                        {
                            return false;
                        }

                        curX = line.X;
                        curY = line.Y;
                        break;

                    case QuadraticBezierToSegment quad:
                        if (!TryIncludePoint(quad.ControlX, quad.ControlY, ref hasPoints, ref minX, ref minY, ref maxX, ref maxY) ||
                            !TryIncludePoint(quad.EndX, quad.EndY, ref hasPoints, ref minX, ref minY, ref maxX, ref maxY))
                        {
                            return false;
                        }

                        curX = quad.EndX;
                        curY = quad.EndY;
                        break;

                    case CubicBezierToSegment cubic:
                        if (!TryIncludePoint(cubic.Control1X, cubic.Control1Y, ref hasPoints, ref minX, ref minY, ref maxX, ref maxY) ||
                            !TryIncludePoint(cubic.Control2X, cubic.Control2Y, ref hasPoints, ref minX, ref minY, ref maxX, ref maxY) ||
                            !TryIncludePoint(cubic.EndX, cubic.EndY, ref hasPoints, ref minX, ref minY, ref maxX, ref maxY))
                        {
                            return false;
                        }

                        curX = cubic.EndX;
                        curY = cubic.EndY;
                        break;

                    case ArcToSegment arc:
                        if (!float.IsFinite(arc.EndX) || !float.IsFinite(arc.EndY) ||
                            !float.IsFinite(arc.RadiusX) || !float.IsFinite(arc.RadiusY) ||
                            !float.IsFinite(arc.RotationDegrees) || arc.RadiusX < 0 || arc.RadiusY < 0)
                        {
                            return false;
                        }

                        // Conservative envelope covering rotated and large arcs between current point and endpoint.
                        float arcReach = MathF.Max(arc.RadiusX, arc.RadiusY) * (arc.IsLargeArc ? 2f : 1f);
                        float arcMinX = MathF.Min(curX, arc.EndX) - arcReach;
                        float arcMinY = MathF.Min(curY, arc.EndY) - arcReach;
                        float arcMaxX = MathF.Max(curX, arc.EndX) + arcReach;
                        float arcMaxY = MathF.Max(curY, arc.EndY) + arcReach;
                        if (!IsFiniteRect(arcMinX, arcMinY, arcMaxX, arcMaxY))
                        {
                            return false;
                        }

                        Union(ref hasPoints, ref minX, ref minY, ref maxX, ref maxY, arcMinX, arcMinY, arcMaxX, arcMaxY);
                        curX = arc.EndX;
                        curY = arc.EndY;
                        break;

                    default:
                        return false;
                }
            }
        }

        if (!hasPoints)
        {
            return true;
        }

        float margin = AntialiasMarginDips + (path.Stroke is not null ? path.StrokeWidth * 0.5f : 0f);
        left = minX - margin;
        top = minY - margin;
        right = maxX + margin;
        bottom = maxY + margin;
        return IsFiniteRect(left, top, right, bottom);
    }

    private static bool TryIncludePoint(
        float x, float y, ref bool hasPoints, ref float minX, ref float minY, ref float maxX, ref float maxY)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y))
        {
            return false;
        }

        Union(ref hasPoints, ref minX, ref minY, ref maxX, ref maxY, x, y, x, y);
        return true;
    }

    private static bool TryInflateRect(
        DrawRect bounds, float margin, out float left, out float top, out float right, out float bottom)
    {
        if (!float.IsFinite(bounds.X) || !float.IsFinite(bounds.Y) ||
            !float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height) ||
            bounds.Width < 0 || bounds.Height < 0 ||
            !float.IsFinite(bounds.Right) || !float.IsFinite(bounds.Bottom))
        {
            left = top = right = bottom = 0;
            return false;
        }

        if (bounds.Width == 0 || bounds.Height == 0)
        {
            left = top = right = bottom = 0;
            return true;
        }

        left = bounds.X - margin;
        top = bounds.Y - margin;
        right = bounds.Right + margin;
        bottom = bounds.Bottom + margin;
        return IsFiniteRect(left, top, right, bottom);
    }

    private static bool IsFiniteRect(float left, float top, float right, float bottom) =>
        float.IsFinite(left) && float.IsFinite(top) && float.IsFinite(right) && float.IsFinite(bottom);
}
