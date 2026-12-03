using ScratchGround;

namespace ScratchGround.Dock;

internal static class Program
{
    private const float WindowWidth = 1120;
    private const float WindowHeight = 620;

    [STAThread]
    private static int Main()
    {
        WindowsMonitorInfo monitor = WindowsUiHost.CursorMonitor;
        PixelSize pixels = WindowsUiGeometry.ToPixels(WindowWidth, WindowHeight, monitor.Dpi);
        ScreenPixelRect bounds = WindowsUiGeometry.CenteredWithin(monitor.WorkArea, pixels);
        var scene = new DockScene();
        using var uiHost = new WindowsUiHost(new WindowsUiHostOptions("ScratchGround Dock", bounds));
        var callbacks = new WindowsUiHostCallbacks
        {
            Input = input =>
            {
                bool changed = scene.HandleInput(input);
                if (scene.WantsClose)
                {
                    uiHost.Close();
                }

                return changed;
            },
            HasActiveAnimations = () => scene.HasActiveAnimations,
            AdvanceAnimations = scene.AdvanceAnimations,
            PresentFrame = scene.PresentFrame
        };
        return uiHost.Run(_ => scene.Describe(), element =>
        {
            string? action = element.Options.Interaction?.Action;
            if (action == "close")
            {
                uiHost.Close();
            }
            else
            {
                scene.Activate(action, scene.LastTimeSeconds);
            }
        }, callbacks);
    }
}