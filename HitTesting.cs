namespace ScratchGround;

/// <summary>A hit-testable area. <see cref="Id"/> is chosen by the caller; bounds are in client pixels.</summary>
public readonly record struct HitTarget(int Id, PixelRect Bounds);

/// <summary>
/// Pure hit-testing geometry. Contains no native calls so it can be tested without a desktop.
/// Targets are plain rectangles for now; rounded corners and presentation transforms are not
/// accounted for.
/// </summary>
public static class HitTesting
{
    /// <summary>Left and top edges are inside the rectangle, right and bottom edges are not.</summary>
    public static bool Contains(PixelRect rect, int x, int y)
    {
        return x >= rect.X && x < rect.Right && y >= rect.Y && y < rect.Bottom;
    }

    /// <summary>Returns the id of the first target containing the point, or null if none does.</summary>
    /// <param name="targetsTopToBottom">Targets ordered from the topmost to the bottommost.</param>
    public static int? Test(IReadOnlyList<HitTarget> targetsTopToBottom, int x, int y)
    {
        foreach (HitTarget target in targetsTopToBottom)
        {
            if (Contains(target.Bounds, x, y))
            {
                return target.Id;
            }
        }

        return null;
    }

    /// <summary>The rectangle scaled about its own center, rounded to whole pixels.</summary>
    public static PixelRect ScaledAboutCenter(PixelRect rect, float scaleX, float scaleY)
    {
        double width = rect.Width * (double)scaleX;
        double height = rect.Height * (double)scaleY;
        double centerX = rect.X + rect.Width / 2.0;
        double centerY = rect.Y + rect.Height / 2.0;

        return new PixelRect(
            (int)Math.Round(centerX - width / 2, MidpointRounding.AwayFromZero),
            (int)Math.Round(centerY - height / 2, MidpointRounding.AwayFromZero),
            (int)Math.Round(width, MidpointRounding.AwayFromZero),
            (int)Math.Round(height, MidpointRounding.AwayFromZero));
    }
}
