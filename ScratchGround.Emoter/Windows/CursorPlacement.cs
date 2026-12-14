using System.Drawing;
using Windows.Win32;

namespace ScratchGround.Emoter.Windows;

internal static unsafe class CursorPlacement
{
    public static bool TryGetCursorPosition(out PixelPoint cursor)
    {
        Point point = default;
        if (PInvoke.GetCursorPos(&point))
        {
            cursor = new PixelPoint(point.X, point.Y);
            return true;
        }

        cursor = default;
        return false;
    }

    public static ScreenPixelRect AnchorNearCursor(
        PixelPoint cursor,
        ScreenPixelRect workArea,
        PixelSize popupSize,
        int offsetPixels = 12)
    {
        int width = Math.Max(1, popupSize.Width);
        int height = Math.Max(1, popupSize.Height);
        int offset = Math.Max(0, offsetPixels);

        int x = cursor.X + offset;
        if (x + width > workArea.Right)
        {
            x = cursor.X - offset - width;
        }

        int y = cursor.Y + offset;
        if (y + height > workArea.Bottom)
        {
            y = cursor.Y - offset - height;
        }

        int maxX = Math.Max(workArea.X, workArea.Right - width);
        int maxY = Math.Max(workArea.Y, workArea.Bottom - height);

        x = Math.Clamp(x, workArea.X, maxX);
        y = Math.Clamp(y, workArea.Y, maxY);

        return new ScreenPixelRect(x, y, width, height);
    }
}
