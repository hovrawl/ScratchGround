using IpadCompile;
using Sample;
using ScratchGround;
using ScratchGround.Kit;

await new SampleCanvas().MountAsync();

internal sealed class SampleCanvas() : BrowserUiCanvas(new BrowserUiHostOptions("app") { AspectRenderer = new KitAspectRenderer() })
{
    private readonly PreviewApp app = new SampleApp();

    protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout) => app.Describe(ui, layout);
    protected override void OnActivate(ArrangedElement element) => app.OnActivate(element);
    protected override bool OnInput(UiInputEvent input) => app.OnInput(input);
    protected override void OnStarted() => Console.WriteLine("Sample.Web drew its first frame");
}
