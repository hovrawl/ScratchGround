using ScratchGround;

namespace ScratchGround.Visualiser;

internal static class Program
{
    private const float InitialWindowWidthDips = 1120;
    private const float InitialWindowHeightDips = 720;

    [STAThread]
    private static int Main()
    {
        WindowsMonitorInfo monitor = WindowsUiHost.CursorMonitor;
        PixelSize initialSize = WindowsUiGeometry.ToPixels(
            InitialWindowWidthDips, InitialWindowHeightDips, monitor.Dpi);
        ScreenPixelRect initialBounds = WindowsUiGeometry.CenteredWithin(monitor.WorkArea, initialSize);
        var windowState = new WindowState(initialBounds, monitor.Dpi);
        var scene = new VisualiserScene();
        using var uiHost = new WindowsUiHost(new WindowsUiHostOptions(
            "ScratchGround Visualiser", initialBounds, topmost: false, showInTaskbar: true));
        var callbacks = new WindowsUiHostCallbacks
        {
            Input = scene.HandleInput,
            HasActiveAnimations = () => scene.HasActiveAnimations,
            AdvanceAnimations = scene.AdvanceAnimations,
            PresentFrame = scene.PresentFrame
        };

        return uiHost.Run(_ => scene.Describe(windowState.IsMaximized), element =>
        {
            string? action = element.Options.Interaction?.Action;
            switch (action)
            {
                case "close":
                    uiHost.Close();
                    break;

                case "minimize":
                    uiHost.Minimize();
                    break;

                case "maximize":
                    ScreenPixelRect bounds = windowState.CurrentBounds;
                    WindowsMonitorInfo target = WindowsUiHost.MonitorAt(
                        bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
                    windowState.ToggleMaximize(target, uiHost.SetBounds);
                    break;

                default:
                    scene.Activate(action);
                    break;
            }
        }, callbacks);
    }
}
