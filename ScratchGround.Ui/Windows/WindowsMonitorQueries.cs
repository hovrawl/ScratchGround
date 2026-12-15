using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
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
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
        }

        return AtPoint(cursor.X, cursor.Y);
    }

    public static IReadOnlyList<WindowsMonitorDescriptor> AllMonitors()
    {
        List<WindowsMonitorDescriptor> monitors = [];
        GCHandle listHandle = GCHandle.Alloc(monitors);
        try
        {
            PInvoke.EnumDisplayMonitors(
                default,
                (RECT*)null,
                &EnumMonitorCallback,
                new LPARAM(GCHandle.ToIntPtr(listHandle)));
        }
        finally
        {
            listHandle.Free();
        }

        if (monitors.Count == 0)
        {
            WindowsMonitorInfo primary = Primary();
            monitors.Add(new WindowsMonitorDescriptor("DISPLAY1", true, primary.Bounds, primary.WorkArea, primary.Dpi));
        }

        monitors.Sort(static (a, b) =>
        {
            int primaryCompare = b.IsPrimary.CompareTo(a.IsPrimary);
            if (primaryCompare != 0)
            {
                return primaryCompare;
            }

            int xCompare = a.Bounds.X.CompareTo(b.Bounds.X);
            return xCompare != 0 ? xCompare : a.Bounds.Y.CompareTo(b.Bounds.Y);
        });

        return monitors;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static BOOL EnumMonitorCallback(HMONITOR monitor, HDC hdc, RECT* rect, LPARAM data)
    {
        if (data.Value == 0)
        {
            return true;
        }

        if (GCHandle.FromIntPtr(data.Value).Target is List<WindowsMonitorDescriptor> monitors &&
            TryDescribeDescriptor(monitor, out WindowsMonitorDescriptor? descriptor) &&
            descriptor is not null)
        {
            monitors.Add(descriptor);
        }

        return true;
    }

    private static bool TryDescribeDescriptor(HMONITOR monitor, out WindowsMonitorDescriptor? descriptor)
    {
        descriptor = null;
        if (monitor.IsNull)
        {
            return false;
        }

        MONITORINFOEXW info = default;
        info.monitorInfo.cbSize = (uint)sizeof(MONITORINFOEXW);
        if (!PInvoke.GetMonitorInfo(monitor, (MONITORINFO*)&info))
        {
            return false;
        }

        HRESULT result = PInvoke.GetDpiForMonitor(
            monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpiX, out _);
        uint dpi = result.Succeeded && dpiX != 0 ? dpiX : 96;
        string deviceName = info.szDevice.ToString().TrimEnd('\0');
        if (string.IsNullOrWhiteSpace(deviceName))
        {
            deviceName = $"MONITOR-{(nint)monitor.Value}";
        }

        bool isPrimary = (info.monitorInfo.dwFlags & PInvoke.MONITORINFOF_PRIMARY) != 0;
        descriptor = new WindowsMonitorDescriptor(
            deviceName,
            isPrimary,
            ToRect(info.monitorInfo.rcMonitor),
            ToRect(info.monitorInfo.rcWork),
            dpi);
        return true;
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
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
        }

        HRESULT result = PInvoke.GetDpiForMonitor(
            monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpiX, out _);
        uint dpi = result.Succeeded && dpiX != 0 ? dpiX : 96;
        return new WindowsMonitorInfo(ToRect(info.rcMonitor), ToRect(info.rcWork), dpi);
    }

    private static ScreenPixelRect ToRect(RECT rect) =>
        new(rect.left, rect.top, checked(rect.right - rect.left), checked(rect.bottom - rect.top));
}