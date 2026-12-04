using ScratchGround;

namespace ScratchGround.Dock;

internal sealed class DockWindow : WindowsUiWindow
{
    private const float WindowWidth = 1120;
    private const float WindowHeight = 720;
    private readonly DockScene scene = new();
    private readonly DockVisibility visibility = new();

    internal DockWindow() : base(CreateHostOptions())
    {
    }

    protected override void OnStarted() =>
        Host.RegisterGlobalHotKey(new WindowsUiHotKey(WindowsUiKey.Space, control: true, alt: true));

    protected override IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout) =>
        scene.Describe((ITextEditorLayout)layout);

    protected override void OnActivate(ArrangedElement element)
    {
        string? action = element.Options.Interaction?.Action;
        if (action == "close")
        {
            Host.Close();
        }
        else
        {
            scene.Activate(action, scene.LastTimeSeconds);
        }
    }

    protected override bool IsTextEditorFocused() => scene.HasFocusedTextEditor;

    protected override bool HasActiveAnimations() => scene.HasActiveAnimations;

    protected override void AdvanceAnimations(double elapsedSeconds, double _) =>
        scene.AdvanceAnimations(elapsedSeconds);

    protected override ElementFrame PresentFrame(ElementFrame arrangedFrame) => scene.PresentFrame(arrangedFrame);

    protected override bool HasSurfacePresentation => true;

    protected override WindowsUiSurfacePresentation PresentSurface() => visibility.CurrentPresentation;

    protected override WindowsUiSurfaceAnimation? RequestSurfaceAnimation(double _) =>
        visibility.TakePendingAnimation();

    protected override void CompleteSurfaceAnimation(double nowSeconds) => visibility.CompleteAnimation(nowSeconds);

    protected override bool OnInput(WindowsUiInputEvent input)
    {
        bool changed = scene.HandleInput(input);
        if (scene.WantsClose)
        {
            Host.Close();
        }

        if (scene.WantsDismiss)
        {
            scene.ClearDismissRequest();
            visibility.Dismiss(input.TimeSeconds);
            changed = true;
        }

        return changed;
    }

    protected override bool OnGlobalHotKeyPressed(double nowSeconds)
    {
        visibility.Toggle(nowSeconds, () =>
        {
            (ScreenPixelRect newBounds, uint dpi) = CurrentCursorMonitorPlacement();
            Host.SetBounds(newBounds, dpi);
        });
        return true;
    }

    private static WindowsUiHostOptions CreateHostOptions()
    {
        (ScreenPixelRect bounds, _) = CurrentCursorMonitorPlacement();
        return new WindowsUiHostOptions(
            "ScratchGround Dock", bounds, presentationPaddingDips: 192, showInTaskbar: false);
    }

    private static (ScreenPixelRect Bounds, uint Dpi) CurrentCursorMonitorPlacement()
    {
        WindowsMonitorInfo monitor = WindowsUiHost.CursorMonitor;
        PixelSize pixels = WindowsUiGeometry.ToPixels(WindowWidth, WindowHeight, monitor.Dpi);
        return (WindowsUiGeometry.CenteredWithin(monitor.WorkArea, pixels), monitor.Dpi);
    }
}