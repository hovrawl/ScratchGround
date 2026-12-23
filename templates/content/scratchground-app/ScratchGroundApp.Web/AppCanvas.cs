using ScratchGround;
using ScratchGround.Kit;

namespace ScratchGroundApp;

#if (useScene)
/// <summary>The app on the page's canvas: every hook goes straight to the shared <see cref="AppScene"/>. A page has no
/// window to move or close, so the scene draws no title bar here.</summary>
internal sealed class AppCanvas : BrowserUiCanvas, IAppHost
{
    private readonly AppScene scene;

    internal AppCanvas(string canvasId)
        : base(new BrowserUiHostOptions(canvasId) { AspectRenderer = AppScene.AspectRenderer })
    {
        scene = new AppScene(this);
    }

    bool IAppHost.HasWindowControls => false;

    void IAppHost.Invalidate() => Host.Invalidate();

    void IAppHost.Close()
    {
    }

    void IAppHost.Minimize()
    {
    }

    bool IAppHost.MoveBy(float deltaX, float deltaY) => false;

    protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout) => scene.Describe(ui);

    protected override void OnActivate(ArrangedElement element) => scene.Activate(element.Options.Interaction?.Action);

    protected override bool OnInput(UiInputEvent input) => scene.HandleInput(input);

    protected override bool HasActiveAnimations() => scene.HasActiveAnimations;

    protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds) => scene.Advance(elapsedSeconds);
}
#else
/// <summary>
/// The app on the page's canvas, its UI described right here: <see cref="Describe"/> lays it out,
/// <see cref="OnActivate"/> runs what a press does, and <see cref="OnInput"/> feeds hover and tooltips. Create it with
/// <c>--structure scene</c> to keep the UI in a class of its own instead.
/// </summary>
internal sealed class AppCanvas : BrowserUiCanvas
{
    private readonly KitPointer pointer = new();
    private readonly KitTooltips tooltips = new();
    private KitTheme theme = KitThemes.Light;
    private int presses;

    internal AppCanvas(string canvasId)
        : base(new BrowserUiHostOptions(canvasId) { AspectRenderer = new KitAspectRenderer() })
    {
    }

    protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout)
    {
        // The theme follows the system's light or dark setting, as the page's own colours do (app.css).
        theme = KitThemes.Resolve(KitThemePreference.System, ui.Appearance);
        using (ui.OpenElement("root", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column, Padding: 24, Gap: 12)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow,
                       AlignX = ElementAlign.Center,
                       AlignY = ElementAlign.Center,
                   },
                   Background = new ElementBackground(theme.Window),
               }))
        {
            KitText.Label(ui, "heading", "ScratchGroundApp", theme.Type.Title, theme.Foreground);
            KitText.Label(ui, "count", presses == 1 ? "Pressed once." : $"Pressed {presses} times.",
                theme.Type.Body, theme.Muted);
            KitButtons.Describe(ui, "press", new KitButton("press") { Label = "Press me", Kind = KitButtonKind.Accent },
                theme, pointer);
        }

        tooltips.Describe(ui, theme, action => action == "press" ? "Adds one to the count" : null);
    }

    protected override void OnActivate(ArrangedElement element)
    {
        if (element.Options.Interaction?.Action == "press")
        {
            presses++;
        }
    }

    protected override bool OnInput(UiInputEvent input) => pointer.Update(input) | tooltips.Update(input);

    protected override bool HasActiveAnimations() => pointer.IsFlashing || tooltips.IsWaiting;

    protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds)
    {
        pointer.Advance(elapsedSeconds);
        tooltips.Advance(elapsedSeconds);
    }
}
#endif
