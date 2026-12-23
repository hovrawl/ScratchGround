using ScratchGround;
using ScratchGround.Kit;

namespace ScratchGroundApp;

/// <summary>
/// The app's UI: what it describes, what its actions do and how it reacts to input. The Windows window and the
/// browser page each forward their hooks here, so the app is written once.
/// </summary>
public sealed class AppScene
{
    private const string DragAction = "drag-window";
    private readonly IAppHost host;
    private readonly KitPointer pointer = new();
    private readonly KitTooltips tooltips = new();
    private KitTheme theme = KitThemes.Light;
    private int presses;
    private bool dragging;
    private float lastX;
    private float lastY;

    /// <summary>Creates the scene for a host.</summary>
    public AppScene(IAppHost host) => this.host = host ?? throw new ArgumentNullException(nameof(host));

    /// <summary>Draws the Kit's icons, hover layers and spinners; the host passes it in its options.</summary>
    public static KitAspectRenderer AspectRenderer { get; } = new();

    /// <summary>The window's starting size in DIPs.</summary>
    public static (float Width, float Height) StartSize => (720, 480);

    /// <summary>True while something animates, so the host keeps drawing frames.</summary>
    public bool HasActiveAnimations => pointer.IsFlashing || tooltips.IsWaiting;

    /// <summary>Describes the whole UI. The theme follows the system's light or dark setting.</summary>
    public void Describe(UiBuilder ui)
    {
        theme = KitThemes.Resolve(KitThemePreference.System, ui.Appearance);
        using (ui.OpenElement("root", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column) { Width = ElementSize.Grow, Height = ElementSize.Grow },
                   Background = new ElementBackground(theme.Window),
               }))
        {
            if (host.HasWindowControls)
            {
                DescribeTitleBar(ui);
            }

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

    /// <summary>Runs the action of an element the user pressed.</summary>
    public void Activate(string? action)
    {
        switch (action)
        {
            case "press":
                presses++;
                break;
            case "minimize":
                host.Minimize();
                break;
            case "close":
                host.Close();
                break;
        }
    }

    /// <summary>Takes the host's input; returns true when the UI should be described again.</summary>
    public bool HandleInput(UiInputEvent input)
    {
        bool changed = pointer.Update(input);
        changed |= tooltips.Update(input);
        DragWindow(input);
        return changed;
    }

    /// <summary>Moves animations on to a time on the host's clock.</summary>
    public bool Advance(double now) => pointer.Advance(now) | tooltips.Advance(now);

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
            case UiInputKind.PointerDown when host.HasWindowControls && input.Button == UiPointerButton.Primary &&
                                              KitPointer.ActionAt(input) == DragAction:
                dragging = true;
                (lastX, lastY) = (input.X, input.Y);
                break;
            case UiInputKind.PointerMoved when dragging:
                float deltaX = input.X - lastX;
                float deltaY = input.Y - lastY;
                if (host.MoveBy(deltaX, deltaY))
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
}
