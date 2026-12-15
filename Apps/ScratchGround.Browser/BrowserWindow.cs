using ScratchGround;

namespace ScratchGround.Browser;

internal sealed class BrowserWindow : WindowsUiWindow
{
    private readonly WindowState windowState;
    private readonly BrowserScene scene;

    internal BrowserWindow(BrowserLaunchOptions options)
        : this(CreateInitialConfiguration(options))
    {
    }

    private BrowserWindow(InitialConfiguration configuration)
        : base(configuration.HostOptions)
    {
        windowState = new WindowState(configuration.Bounds, configuration.Dpi);
        scene = new BrowserScene(
            configuration.LaunchOptions,
            clipboard: new WindowsTextClipboard(),
            moveWindowByPixels: MoveWindowByPixels,
            requestClose: Host.Close,
            requestInvalidate: Host.PostInvalidate,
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

    protected override bool OnInput(WindowsUiInputEvent input) => scene.HandleInput(input);

    protected override void AdvanceAnimations(double elapsedSeconds, double _) =>
        scene.AdvanceAnimations(elapsedSeconds);

    protected override ElementFrame PresentFrame(ElementFrame arrangedFrame) =>
        scene.PresentFrame(arrangedFrame);

    protected override void DisposeApplicationResources() => scene.Dispose();

    private bool MoveWindowByPixels(int deltaX, int deltaY)
    {
        if (windowState.IsMaximized)
        {
            return false;
        }

        return windowState.MoveByPixels(deltaX, deltaY, Host.SetBounds);
    }

    private void ToggleMaximize()
    {
        ScreenPixelRect bounds = windowState.CurrentBounds;
        WindowsMonitorInfo target = WindowsUiHost.MonitorAt(
            bounds.X + bounds.Width / 2,
            bounds.Y + bounds.Height / 2);
        windowState.ToggleMaximize(target, Host.SetBounds);
    }

    private static InitialConfiguration CreateInitialConfiguration(BrowserLaunchOptions options)
    {
        WindowsMonitorInfo monitor = WindowsUiHost.CursorMonitor;
        PixelSize initialSize = WindowsUiGeometry.ToPixels(
            options.WidthDips,
            options.HeightDips,
            monitor.Dpi);
        ScreenPixelRect initialBounds = WindowsUiGeometry.CenteredWithin(monitor.WorkArea, initialSize);
        string title = options.Mode == BrowserSessionMode.Minimal
            ? "Starling Minimal"
            : "Starling Browser";

        return new InitialConfiguration(
            options,
            new WindowsUiHostOptions(title, initialBounds, topmost: false, showInTaskbar: true),
            initialBounds,
            monitor.Dpi);
    }

    private readonly record struct InitialConfiguration(
        BrowserLaunchOptions LaunchOptions,
        WindowsUiHostOptions HostOptions,
        ScreenPixelRect Bounds,
        uint Dpi);
}
