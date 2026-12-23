using ScratchGround;
using ScratchGround.Kit;

namespace ScratchGroundApp;

#if (useScene)
/// <summary>
/// The app as a borderless Windows window. The UI is <see cref="AppScene"/> in ScratchGroundApp.Core; this class
/// hands the window's hooks to it and moves, minimises and closes the window when it asks.
/// </summary>
public sealed class MainWindow : WindowsUiWindow, IAppHost
{
    private readonly KitWindowState state;
    private readonly AppScene scene;

    public MainWindow() : this(KitWindows.CenteredOnCursorMonitor(AppScene.StartSize.Width, AppScene.StartSize.Height))
    {
    }

    private MainWindow(KitPlacement placement)
        : base(new WindowsUiHostOptions("ScratchGroundApp", placement.Bounds, topmost: false)
        {
            AspectRenderer = AppScene.AspectRenderer,
        })
    {
        state = new KitWindowState(placement.Bounds, placement.Dpi);
        scene = new AppScene(this);
    }

    bool IAppHost.HasWindowControls => true;

    void IAppHost.Invalidate() => Host.Invalidate();

    void IAppHost.Close() => Host.Close();

    void IAppHost.Minimize() => Host.Minimize();

    bool IAppHost.MoveBy(float deltaX, float deltaY)
    {
        uint dpi = Host.Dpi;
        return state.MoveByPixels(ToPixels(deltaX, dpi), ToPixels(deltaY, dpi), Host.SetBounds);
    }

    protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout) => scene.Describe(ui);

    protected override void OnActivate(ArrangedElement element) => scene.Activate(element.Options.Interaction?.Action);

    protected override bool OnInput(WindowsUiInputEvent input) =>
        input.ToUiInputEvent() is { } converted && scene.HandleInput(converted);

    protected override bool HasActiveAnimations() => scene.HasActiveAnimations;

    protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds) => scene.Advance(elapsedSeconds);

    private static int ToPixels(float dips, uint dpi) => (int)MathF.Round(dpi == 0 ? dips : dips * dpi / 96f);
}
#else
/// <summary>
/// The app as a borderless Windows window, its UI described right here: <see cref="Describe"/> lays it out,
/// <see cref="OnActivate"/> runs what a press does, and <see cref="OnInput"/> feeds hover, tooltips and the window
/// drag. Create it with <c>--structure scene</c> to keep the UI in a class of its own instead.
/// </summary>
public sealed class MainWindow : WindowsUiWindow
{
    private const float StartWidth = 720;
    private const float StartHeight = 480;
    private const string DragAction = "drag-window";
    private readonly KitWindowState state;
    private readonly KitPointer pointer = new();
    private readonly KitTooltips tooltips = new();
    private KitTheme theme = KitThemes.Light;
    private int presses;
    private bool dragging;
    private float lastX;
    private float lastY;

    public MainWindow() : this(KitWindows.CenteredOnCursorMonitor(StartWidth, StartHeight))
    {
    }

    private MainWindow(KitPlacement placement)
        : base(new WindowsUiHostOptions("ScratchGroundApp", placement.Bounds, topmost: false)
        {
            AspectRenderer = new KitAspectRenderer(),
        })
    {
        state = new KitWindowState(placement.Bounds, placement.Dpi);
    }

    protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout)
    {
        // The theme follows the system's light or dark setting.
        theme = KitThemes.Resolve(KitThemePreference.System, ui.Appearance);
        using (ui.OpenElement("root", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column) { Width = ElementSize.Grow, Height = ElementSize.Grow },
                   Background = new ElementBackground(theme.Window),
               }))
        {
            DescribeTitleBar(ui);
            using (ui.OpenElement("body", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Column, Padding: 24, Gap: 12)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Grow,
                           AlignX = ElementAlign.Center,
                           AlignY = ElementAlign.Center,
                       },
                   }))
            {
                KitText.Label(ui, "heading", "ScratchGroundApp", theme.Type.Title, theme.Foreground);
                KitText.Label(ui, "count", presses == 1 ? "Pressed once." : $"Pressed {presses} times.",
                    theme.Type.Body, theme.Muted);
                KitButtons.Describe(ui, "press", new KitButton("press") { Label = "Press me", Kind = KitButtonKind.Accent },
                    theme, pointer);
            }
        }

        tooltips.Describe(ui, theme, action => action switch
        {
            "press" => "Adds one to the count",
            "minimize" => "Minimise",
            "close" => "Close",
            _ => null,
        });
    }

    protected override void OnActivate(ArrangedElement element)
    {
        switch (element.Options.Interaction?.Action)
        {
            case "press":
                presses++;
                break;
            case "minimize":
                Host.Minimize();
                break;
            case "close":
                Host.Close();
                break;
        }
    }

    protected override bool OnInput(WindowsUiInputEvent windowsInput)
    {
        if (windowsInput.ToUiInputEvent() is not { } input)
        {
            return false;
        }

        bool changed = pointer.Update(input);
        changed |= tooltips.Update(input);
        DragWindow(input);
        return changed;
    }

    protected override bool HasActiveAnimations() => pointer.IsFlashing || tooltips.IsWaiting;

    protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds)
    {
        pointer.Advance(elapsedSeconds);
        tooltips.Advance(elapsedSeconds);
    }

    private void DescribeTitleBar(UiBuilder ui)
    {
        using (ui.OpenElement("title-bar", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(40),
                       Sides = new ElementPadding(12, 0, 6, 0),
                       AlignY = ElementAlign.Center,
                   },
                   Background = new ElementBackground(theme.Chrome),
               }))
        {
            // The empty part of the bar moves the window.
            using (ui.OpenElement("drag-region", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Row)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Grow,
                           AlignY = ElementAlign.Center,
                       },
                       Interaction = new ElementInteraction(DragAction),
                   }))
            {
                KitText.Label(ui, "title", "ScratchGroundApp", theme.Type.Caption, theme.Muted);
            }

            KitButtons.Describe(ui, "minimize", new KitButton("minimize") { Icon = KitIcons.Minimize, Kind = KitButtonKind.Quiet },
                theme, pointer);
            KitButtons.Describe(ui, "close", new KitButton("close") { Icon = KitIcons.Close, Kind = KitButtonKind.Quiet },
                theme, pointer);
        }
    }

    private void DragWindow(UiInputEvent input)
    {
        switch (input.Kind)
        {
            case UiInputKind.PointerDown when input.Button == UiPointerButton.Primary &&
                                              KitPointer.ActionAt(input) == DragAction:
                dragging = true;
                (lastX, lastY) = (input.X, input.Y);
                break;
            case UiInputKind.PointerMoved when dragging:
                float deltaX = input.X - lastX;
                float deltaY = input.Y - lastY;
                uint dpi = Host.Dpi;
                if (state.MoveByPixels(ToPixels(deltaX, dpi), ToPixels(deltaY, dpi), Host.SetBounds))
                {
                    // The window moved under the pointer, so the pointer's position in it moved back as far.
                    (lastX, lastY) = (input.X - deltaX, input.Y - deltaY);
                }

                break;
            case UiInputKind.PointerUp or UiInputKind.PointerCaptureLost or UiInputKind.FocusLost:
                dragging = false;
                break;
        }
    }

    private static int ToPixels(float dips, uint dpi) => (int)MathF.Round(dpi == 0 ? dips : dips * dpi / 96f);
}
#endif
