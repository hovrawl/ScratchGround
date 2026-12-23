using ScratchGround;

namespace Scratch.Library.Web;

/// <summary>The library on the page's canvas: the browser's counterpart of the Windows <c>LibraryWindow</c>. Every hook
/// goes straight to the shared <see cref="LibraryScene"/>.</summary>
internal sealed class LibraryCanvas : BrowserUiCanvas
{
    private readonly LibraryScene scene;

    internal LibraryCanvas(string canvasId)
        : base(new BrowserUiHostOptions(canvasId) { ClearColor = new DrawColor(0.055f, 0.070f, 0.105f) })
    {
        scene = new LibraryScene(new WebLibraryPlatform(Host), WebLibraryPlatform.LibraryFolder);
    }

    protected override void OnStarted() => scene.Started();

    protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout) => scene.Describe(ui);

    protected override void OnActivate(ArrangedElement element) => scene.Activate(element.Options.Interaction?.Action);

    protected override bool OnInput(UiInputEvent input) => scene.HandleInput(input);

    protected override bool IsTextEditorFocused() => scene.IsTextEditorFocused;

    protected override bool HasActiveAnimations() => scene.HasActiveAnimations();

    protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds) => scene.Advance(elapsedSeconds);

    protected override ElementFrame PresentFrame(ElementFrame arrangedFrame) => scene.PresentFrame(arrangedFrame);

    protected override void DisposeApplicationResources() => scene.Dispose();
}
