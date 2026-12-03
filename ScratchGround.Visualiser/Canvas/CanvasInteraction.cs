namespace ScratchGround.Visualiser.Canvas;

internal sealed class CanvasInteraction
{
    private double lastX;
    private double lastY;

    internal bool IsPanning { get; private set; }

    internal void BeginPan(double x, double y)
    {
        ValidatePoint(x, y);
        lastX = x;
        lastY = y;
        IsPanning = true;
    }

    internal bool UpdatePan(double x, double y, CanvasCamera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        if (!IsPanning)
        {
            return false;
        }

        ValidatePoint(x, y);
        double deltaX = x - lastX;
        double deltaY = y - lastY;
        lastX = x;
        lastY = y;
        return camera.PanBy(deltaX, deltaY);
    }

    internal bool EndPan()
    {
        if (!IsPanning)
        {
            return false;
        }

        IsPanning = false;
        return true;
    }

    internal bool Cancel()
    {
        if (!IsPanning)
        {
            return false;
        }

        IsPanning = false;
        return true;
    }

    private static void ValidatePoint(double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y))
        {
            throw new ArgumentOutOfRangeException(nameof(x), "Pointer coordinates must be finite.");
        }
    }
}
