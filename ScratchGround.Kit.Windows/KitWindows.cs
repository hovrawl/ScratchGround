namespace ScratchGround.Kit;

/// <summary>A window's bounds in screen pixels and the DPI of the monitor they are on.</summary>
/// <param name="Bounds">The bounds in screen pixels.</param>
/// <param name="Dpi">The monitor's DPI.</param>
public readonly record struct KitPlacement(ScreenPixelRect Bounds, uint Dpi);

/// <summary>Placement and chrome helpers for the small windows apps open over the desktop.</summary>
public static class KitWindows
{
    /// <summary>A window of a size in DIPs, centred in the work area of the monitor under the cursor.</summary>
    public static KitPlacement CenteredOnCursorMonitor(float widthDips, float heightDips) =>
        CenteredOn(WindowsUiHost.CursorMonitor, widthDips, heightDips);

    /// <summary>A window of a size in DIPs, centred in a monitor's work area.</summary>
    public static KitPlacement CenteredOn(WindowsMonitorInfo monitor, float widthDips, float heightDips)
    {
        PixelSize size = WindowsUiGeometry.ToPixels(widthDips, heightDips, monitor.Dpi);
        return new KitPlacement(WindowsUiGeometry.CenteredWithin(monitor.WorkArea, size), monitor.Dpi);
    }

    /// <summary>The host's floating card chrome (shadow and border) to match a theme: the light card for a light
    /// theme, the dark one for a dark theme.</summary>
    /// <param name="theme">The theme the window draws in.</param>
    /// <param name="cornerRadiusDips">The window's corner radius; 12 by default.</param>
    public static WindowsUiWindowChrome CardChrome(KitTheme theme, float cornerRadiusDips = 12)
    {
        ArgumentNullException.ThrowIfNull(theme);
        return theme.IsDark
            ? WindowsUiWindowChrome.FloatingCardDark(cornerRadiusDips)
            : WindowsUiWindowChrome.FloatingCardLight(cornerRadiusDips);
    }
}
