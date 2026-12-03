using ScratchGround;

namespace ScratchGround.Dock;

internal static class Program
{
    private const float WindowWidth = 1120;
    private const float WindowHeight = 720;

    [STAThread]
    private static int Main()
    {
        (ScreenPixelRect bounds, _) = CurrentCursorMonitorPlacement();
        var scene = new DockScene();
        var visibility = new DockVisibility();
        var hotKey = new WindowsUiHotKey(WindowsUiKey.Space, control: true, alt: true);
        using var uiHost = new WindowsUiHost(new WindowsUiHostOptions(
            "ScratchGround Dock", bounds, hotKey: hotKey, presentationPaddingDips: 192, showInTaskbar: false));
        var callbacks = new WindowsUiHostCallbacks
        {
            HasFocusedTextEditor = () => scene.HasFocusedTextEditor,
            Input = input =>
            {
                bool changed = scene.HandleInput(input);
                if (scene.WantsClose)
                {
                    uiHost.Close();
                }

                if (scene.WantsDismiss)
                {
                    scene.ClearDismissRequest();
                    visibility.Dismiss(input.TimeSeconds);
                    changed = true;
                }

                return changed;
            },
            HasActiveAnimations = () => scene.HasActiveAnimations,
            AdvanceAnimations = nowSeconds => { scene.AdvanceAnimations(nowSeconds); },
            PresentFrame = scene.PresentFrame,
            PresentSurface = () => visibility.CurrentPresentation,
            SurfaceAnimationRequested = _ => visibility.TakePendingAnimation(),
            SurfaceAnimationCompleted = visibility.CompleteAnimation,
            GlobalHotKeyPressed = nowSeconds =>
            {
                visibility.Toggle(nowSeconds, () =>
                {
                    (ScreenPixelRect newBounds, uint dpi) = CurrentCursorMonitorPlacement();
                    uiHost.SetBounds(newBounds, dpi);
                });
                return true;
            }
        };
        return uiHost.Run(layout => scene.Describe((ITextEditorLayout)layout), element =>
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

    private static (ScreenPixelRect Bounds, uint Dpi) CurrentCursorMonitorPlacement()
    {
        WindowsMonitorInfo monitor = WindowsUiHost.CursorMonitor;
        PixelSize pixels = WindowsUiGeometry.ToPixels(WindowWidth, WindowHeight, monitor.Dpi);
        return (WindowsUiGeometry.CenteredWithin(monitor.WorkArea, pixels), monitor.Dpi);
    }
}