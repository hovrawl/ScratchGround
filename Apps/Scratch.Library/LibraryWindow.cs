using ScratchGround;

namespace Scratch.Library;

/// <summary>
/// The library as a borderless Windows window. The app itself (layout, books, work) is the shared
/// <see cref="LibraryScene"/> in Scratch.Library.Core, which the browser app runs too; this class hands the window's
/// hooks to it and supplies the Windows side through <see cref="WindowsLibraryPlatform"/>.
/// </summary>
public sealed class LibraryWindow : WindowsUiWindow
{
    private const float WindowWidth = 1120;
    private const float WindowHeight = 720;
    private readonly LibraryScene scene;

    public LibraryWindow() : base(CreateHostOptions())
    {
        (ScreenPixelRect bounds, uint dpi) = CurrentCursorMonitorPlacement();
        scene = new LibraryScene(new WindowsLibraryPlatform(this, new WindowState(bounds, dpi)));
    }

    internal new WindowsUiHost Host => base.Host;

    private static WindowsUiHostOptions CreateHostOptions()
    {
        (ScreenPixelRect bounds, _) = CurrentCursorMonitorPlacement();
        var hotKey = new WindowsUiHotKey(WindowsUiKey.Space, control: true, alt: true);
        return new WindowsUiHostOptions("Scratch Library", bounds, hotKey: hotKey);
    }

    private static (ScreenPixelRect Bounds, uint Dpi) CurrentCursorMonitorPlacement()
    {
        WindowsMonitorInfo monitor = WindowsUiHost.CursorMonitor;
        PixelSize pixels = WindowsUiGeometry.ToPixels(WindowWidth, WindowHeight, monitor.Dpi);
        return (WindowsUiGeometry.CenteredWithin(monitor.WorkArea, pixels), monitor.Dpi);
    }

    protected override void OnStarted() => scene.Started();

    protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout) => scene.Describe(ui);

    protected override void OnActivate(ArrangedElement element) => scene.Activate(element.Options.Interaction?.Action);

    protected override bool OnInput(WindowsUiInputEvent input) =>
        LibraryInput.FromWindows(input) is { } converted && scene.HandleInput(converted);

    protected override bool IsTextEditorFocused() => scene.IsTextEditorFocused;

    protected override bool HasActiveAnimations() => scene.HasActiveAnimations();

    protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds) => scene.Advance(elapsedSeconds);

    protected override ElementFrame PresentFrame(ElementFrame arrangedFrame) => scene.PresentFrame(arrangedFrame);

    protected override void DisposeApplicationResources() => scene.Dispose();
}
