using ScratchGround;
using ScratchGround.Visualiser.Graph;

namespace ScratchGround.Visualiser.Canvas;

internal sealed class CanvasCamera
{
    internal const double MinimumZoom = .12;
    internal const double MaximumZoom = 3;

    internal double OriginX { get; private set; }
    internal double OriginY { get; private set; }
    internal double Zoom { get; private set; } = 1;

    internal WorldPoint ViewToWorld(double xDips, double yDips, DrawRect viewport)
    {
        ValidatePointAndViewport(xDips, yDips, viewport);
        return new(OriginX + (xDips - viewport.X) / Zoom,
            OriginY + (yDips - viewport.Y) / Zoom);
    }

    internal WorldPoint WorldToView(WorldPoint point, DrawRect viewport)
    {
        ValidateViewport(viewport);
        return new(viewport.X + (point.X - OriginX) * Zoom,
            viewport.Y + (point.Y - OriginY) * Zoom);
    }

    internal bool PanBy(double deltaXDips, double deltaYDips)
    {
        if (!double.IsFinite(deltaXDips) || !double.IsFinite(deltaYDips))
        {
            throw new ArgumentOutOfRangeException(nameof(deltaXDips), "Pan deltas must be finite.");
        }

        double originX = OriginX - deltaXDips / Zoom;
        double originY = OriginY - deltaYDips / Zoom;
        EnsureFiniteOrigin(originX, originY);
        if (originX == OriginX && originY == OriginY)
        {
            return false;
        }

        OriginX = originX;
        OriginY = originY;
        return true;
    }

    internal bool ZoomAt(double factor, double xDips, double yDips, DrawRect viewport)
    {
        if (!double.IsFinite(factor) || factor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(factor), "Zoom factor must be finite and positive.");
        }

        ValidatePointAndViewport(xDips, yDips, viewport);
        WorldPoint anchoredWorld = ViewToWorld(xDips, yDips, viewport);
        double zoom = Math.Clamp(Zoom * factor, MinimumZoom, MaximumZoom);
        double localX = xDips - viewport.X;
        double localY = yDips - viewport.Y;
        double originX = anchoredWorld.X - localX / zoom;
        double originY = anchoredWorld.Y - localY / zoom;
        EnsureFiniteOrigin(originX, originY);
        if (zoom == Zoom && originX == OriginX && originY == OriginY)
        {
            return false;
        }

        Zoom = zoom;
        OriginX = originX;
        OriginY = originY;
        return true;
    }

    internal bool FitToBounds(WorldRect? bounds, DrawRect viewport, double paddingDips = 32)
    {
        if (!double.IsFinite(paddingDips) || paddingDips < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(paddingDips));
        }

        if (!IsValidViewport(viewport) || bounds is not { } graphBounds ||
            graphBounds.Width <= 0 || graphBounds.Height <= 0 ||
            !double.IsFinite(graphBounds.X) || !double.IsFinite(graphBounds.Y) ||
            !double.IsFinite(graphBounds.Width) || !double.IsFinite(graphBounds.Height) ||
            !double.IsFinite(graphBounds.Right) || !double.IsFinite(graphBounds.Bottom))
        {
            return false;
        }

        double availableWidth = viewport.Width - paddingDips * 2;
        double availableHeight = viewport.Height - paddingDips * 2;
        if (availableWidth <= 0 || availableHeight <= 0)
        {
            return false;
        }

        double zoom = Math.Clamp(Math.Min(availableWidth / graphBounds.Width,
            availableHeight / graphBounds.Height), MinimumZoom, MaximumZoom);
        double originX = graphBounds.X + graphBounds.Width / 2 - viewport.Width / (2 * zoom);
        double originY = graphBounds.Y + graphBounds.Height / 2 - viewport.Height / (2 * zoom);
        EnsureFiniteOrigin(originX, originY);
        OriginX = originX;
        OriginY = originY;
        Zoom = zoom;
        return true;
    }

    internal void Reset()
    {
        OriginX = 0;
        OriginY = 0;
        Zoom = 1;
    }

    private static void ValidatePointAndViewport(double x, double y, DrawRect viewport)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y))
        {
            throw new ArgumentOutOfRangeException(nameof(x), "Pointer coordinates must be finite.");
        }

        ValidateViewport(viewport);
    }

    private static void ValidateViewport(DrawRect viewport)
    {
        if (!IsValidViewport(viewport))
        {
            throw new ArgumentOutOfRangeException(nameof(viewport), "Viewport bounds must be finite and non-empty.");
        }
    }

    private static bool IsValidViewport(DrawRect viewport) =>
        float.IsFinite(viewport.X) && float.IsFinite(viewport.Y) &&
        float.IsFinite(viewport.Width) && float.IsFinite(viewport.Height) &&
        viewport.Width > 0 && viewport.Height > 0 &&
        float.IsFinite(viewport.Right) && float.IsFinite(viewport.Bottom);

    private static void EnsureFiniteOrigin(double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y))
        {
            throw new InvalidOperationException("Camera movement produced a non-finite world origin.");
        }
    }
}
