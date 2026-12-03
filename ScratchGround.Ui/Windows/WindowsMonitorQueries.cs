using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;

namespace ScratchGround;

internal static unsafe class WindowsMonitorQueries
{
    public static WindowsMonitorInfo Primary()
    {
        HMONITOR monitor = PInvoke.MonitorFromPoint(default(Point), MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY);
        return Describe(monitor);
    }

    public static WindowsMonitorInfo AtPoint(int x, int y)
    {
        HMONITOR monitor = PInvoke.MonitorFromPoint(new Point(x, y), MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        return Describe(monitor);
    }

    public static WindowsMonitorInfo AtCursor()
    {
        Point cursor;
        if (!PInvoke.GetCursorPos(&cursor))
        {
            throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal
                .GetLastPInvokeError());
        }

        return AtPoint(cursor.X, cursor.Y);
    }

    private static WindowsMonitorInfo Describe(HMONITOR monitor)
    {
        if (monitor.IsNull)
        {
            throw new InvalidOperationException("Windows could not identify a monitor for the requested point.");
        }

        MONITORINFO info = new() { cbSize = (uint)sizeof(MONITORINFO) };
        if (!PInvoke.GetMonitorInfo(monitor, &info))
        {
            throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal
                .GetLastPInvokeError());
        }

        HRESULT result = PInvoke.GetDpiForMonitor(
            monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpiX, out _);
        uint dpi = result.Succeeded && dpiX != 0 ? dpiX : 96;
        return new WindowsMonitorInfo(ToRect(info.rcMonitor), ToRect(info.rcWork), dpi);
    }

    private static ScreenPixelRect ToRect(RECT rect) =>
        new(rect.left, rect.top, checked(rect.right - rect.left), checked(rect.bottom - rect.top));
}