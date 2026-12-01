using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;

namespace ScratchGround;

/// <summary>A monitor's geometry in virtual-desktop physical pixels, and its effective DPI.</summary>
internal readonly record struct MonitorInfo(PixelRect Bounds, PixelRect WorkArea, uint Dpi);

internal static unsafe class Monitors
{
    /// <summary>Finds the monitor containing the cursor, or the nearest one.</summary>
    public static MonitorInfo FromCursor()
    {
        if (!PInvoke.GetCursorPos(out Point cursor))
        {
            throw Native.LastError("Getting the cursor position failed.");
        }

        HMONITOR monitor = PInvoke.MonitorFromPoint(
            cursor,
            MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);

        return Describe(monitor);
    }

    /// <summary>All attached monitors, in the order Windows enumerates them.</summary>
    public static IReadOnlyList<MonitorInfo> All()
    {
        var monitors = new List<MonitorInfo>();

        // The callback runs synchronously inside EnumDisplayMonitors, so it needs no further rooting.
        MONITORENUMPROC callback = (HMONITOR monitor, HDC _, RECT* _, LPARAM _) =>
        {
            monitors.Add(Describe(monitor));
            return true;
        };

        if (!PInvoke.EnumDisplayMonitors(default, (RECT?)null, callback, default))
        {
            throw Native.LastError("Enumerating the monitors failed.");
        }

        return monitors;
    }

    private static MonitorInfo Describe(HMONITOR monitor)
    {
        MONITORINFO info = new() { cbSize = (uint)sizeof(MONITORINFO) };

        if (!PInvoke.GetMonitorInfo(monitor, &info))
        {
            throw Native.LastError("Getting the monitor info failed.");
        }

        var result = PInvoke.GetDpiForMonitor(
            monitor,
            MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI,
            out uint dpiX,
            out _);

        // Fall back to 96 DPI if the query fails rather than refusing to place the window.
        uint dpi = result.Succeeded && dpiX != 0 ? dpiX : Placement.BaseDpi;

        return new MonitorInfo(ToRect(info.rcMonitor), ToRect(info.rcWork), dpi);
    }

    private static PixelRect ToRect(RECT rect)
    {
        return new PixelRect(rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top);
    }
}
