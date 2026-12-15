using ScratchGround;
using ScratchGround.Browser.Ladybird.Native;

namespace ScratchGround.Browser.Ladybird;

internal sealed class LadybirdBrowserWindow : WindowsUiWindow
{
    private readonly WindowState windowState;
    private readonly LadybirdBrowserScene scene;

    internal LadybirdBrowserWindow(LaunchOptions options, LadybirdRuntimeConfig runtimeConfig)
        : this(CreateInitialConfiguration(options, runtimeConfig))
    {
    }

    private LadybirdBrowserWindow(InitialConfiguration configuration)
        : base(configuration.HostOptions)
    {
        windowState = new WindowState(configuration.Bounds, configuration.Dpi);
        scene = new LadybirdBrowserScene(
            configuration.LaunchOptions,
            configuration.RuntimeConfig,
            clipboard: new WindowsTextClipboard(),
            getWindowBounds: () => windowState.CurrentBounds,
            isWindowMaximized: () => windowState.IsMaximized,
            setWindowBounds: SetWindowBounds,
            toggleMaximize: ToggleMaximize,
            capturePointer: Host.CapturePointer,
            releasePointerCapture: Host.ReleasePointerCapture,
            requestInvalidate: Host.PostInvalidate,
            setCursorOverride: Host.SetCursorOverride,
            initialDpi: configuration.Dpi);
    }

    protected override IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout) =>
        scene.Describe(windowState.IsMaximized, layout);

    protected override void OnActivate(ArrangedElement element)
    {
        string? action = element.Options.Interaction?.Action;
        switch (action)
        {
            case "close":
                Host.Close();
                break;

            case "minimize":
                Host.Minimize();
                break;

            case "maximize":
                ToggleMaximize();
                break;

            default:
                scene.Activate(action);
                break;
        }
    }

    protected override bool IsTextEditorFocused() => scene.HasFocusedTextEditor;

    protected override bool HasActiveAnimations() => scene.HasActiveAnimations;

    protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds) =>
        scene.AdvanceAnimations(elapsedSeconds);

    protected override bool OnInput(WindowsUiInputEvent input) => scene.HandleInput(input);

    protected override ElementFrame PresentFrame(ElementFrame arrangedFrame) =>
        scene.PresentFrame(arrangedFrame);

    protected override void DisposeApplicationResources() => scene.Dispose();

    private bool SetWindowBounds(ScreenPixelRect newBounds)
    {
        if (windowState.IsMaximized)
        {
            return false;
        }

        WindowsMonitorInfo target = WindowsUiHost.MonitorAt(
            newBounds.X + newBounds.Width / 2,
            newBounds.Y + newBounds.Height / 2);
        return windowState.SetRestoredBounds(newBounds, target.Dpi, Host.SetBounds);
    }

    private void ToggleMaximize()
    {
        ScreenPixelRect bounds = windowState.CurrentBounds;
        WindowsMonitorInfo target = WindowsUiHost.MonitorAt(
            bounds.X + bounds.Width / 2,
            bounds.Y + bounds.Height / 2);
        windowState.ToggleMaximize(target, Host.SetBounds);
    }

    private static InitialConfiguration CreateInitialConfiguration(
        LaunchOptions options,
        LadybirdRuntimeConfig runtimeConfig)
    {
        WindowsMonitorInfo monitor = WindowsUiHost.CursorMonitor;
        PixelSize initialSize = WindowsUiGeometry.ToPixels(
            options.WidthDips,
            options.HeightDips,
            monitor.Dpi);
        ScreenPixelRect initialBounds = WindowsUiGeometry.CenteredWithin(monitor.WorkArea, initialSize);

        return new InitialConfiguration(
            options,
            runtimeConfig,
            new WindowsUiHostOptions("ScratchGround Ladybird", initialBounds, topmost: false, showInTaskbar: true),
            initialBounds,
            monitor.Dpi);
    }

    private readonly record struct InitialConfiguration(
        LaunchOptions LaunchOptions,
        LadybirdRuntimeConfig RuntimeConfig,
        WindowsUiHostOptions HostOptions,
        ScreenPixelRect Bounds,
        uint Dpi);
}
