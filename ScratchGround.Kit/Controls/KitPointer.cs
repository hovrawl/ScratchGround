namespace ScratchGround.Kit;

/// <summary>
/// Which control the pointer is over and which one is pressed, by action, so a scene can draw hover and press
/// feedback without keeping its own fields for them.
/// </summary>
/// <remarks>
/// <para>
/// Pass every input event to <see cref="Update"/> and describe again when it returns true. The Kit's controls read it
/// to add a hover or press layer. Controls are matched by their <see cref="ElementInteraction.Action"/>, so a control
/// keeps its feedback when the layout moves it.
/// </para>
/// <para>
/// A finger shows no hover. A tap keeps the press layer for <see cref="FlashSeconds"/> after the finger lifts, so it
/// can be seen; call <see cref="Advance"/> from the scene's animation hook to end it.
/// </para>
/// </remarks>
public sealed class KitPointer
{
    /// <summary>How long a tap's press layer stays after the finger lifts, in seconds.</summary>
    public const double FlashSeconds = 0.18;

    private double flashUntil = double.NegativeInfinity;

    /// <summary>Creates the state with no hover or press.</summary>
    /// <param name="touchFirst">True when the device is used with a finger first (the browser host's
    /// <c>isTouchFirst</c>), so controls start at the touch height before any input arrives.</param>
    public KitPointer(bool touchFirst = false)
    {
        LastPointerKind = touchFirst ? UiPointerKind.Touch : UiPointerKind.Mouse;
    }

    /// <summary>The action of the control under a mouse or pen, or null.</summary>
    public string? HoveredAction { get; private set; }

    /// <summary>The action of the control being pressed, or the one just tapped while its flash lasts; null for
    /// none.</summary>
    public string? PressedAction { get; private set; }

    /// <summary>The kind of pointer that last pressed or moved.</summary>
    public UiPointerKind LastPointerKind { get; private set; }

    /// <summary>True when the last pointer was a finger, for touch-sized controls.</summary>
    public bool IsTouch => LastPointerKind == UiPointerKind.Touch;

    /// <summary>True while a tap's press layer is showing after the finger lifted.</summary>
    public bool IsFlashing => PressedAction is not null && !double.IsNegativeInfinity(flashUntil);

    /// <summary>The action of the interactive element under an input's position, or null.</summary>
    public static string? ActionAt(in UiInputEvent input) =>
        input.ElementPath is { } path ? input.PresentedFrame?.FindElement(path)?.Options.Interaction?.Action : null;

    /// <summary>Follows a pointer event; returns true when the hover or press changed and the scene should describe
    /// again. Other kinds of event change nothing.</summary>
    public bool Update(in UiInputEvent input)
    {
        string? hovered = HoveredAction, pressed = PressedAction;
        UiPointerKind kind = LastPointerKind;
        switch (input.Kind)
        {
            case UiInputKind.PointerMoved:
                LastPointerKind = input.PointerKind;
                HoveredAction = input.PointerKind == UiPointerKind.Touch ? null : ActionAt(input);
                break;
            case UiInputKind.PointerDown when input.Button == UiPointerButton.Primary:
                LastPointerKind = input.PointerKind;
                PressedAction = ActionAt(input);
                flashUntil = double.NegativeInfinity;
                break;
            case UiInputKind.PointerUp when input.Button == UiPointerButton.Primary:
                LastPointerKind = input.PointerKind;
                if (input.PointerKind == UiPointerKind.Touch && PressedAction is not null)
                {
                    flashUntil = input.TimeSeconds + FlashSeconds;
                    HoveredAction = null;
                }
                else
                {
                    PressedAction = null;
                    HoveredAction = ActionAt(input);
                }

                break;
            case UiInputKind.FocusLost:
                HoveredAction = null;
                PressedAction = null;
                flashUntil = double.NegativeInfinity;
                break;
            case UiInputKind.PointerLeft:
            case UiInputKind.PointerCaptureLost:
                HoveredAction = null;
                if (!IsFlashing)
                {
                    PressedAction = null;
                }

                break;
            default:
                return false;
        }

        return hovered != HoveredAction || pressed != PressedAction || kind != LastPointerKind;
    }

    /// <summary>Ends a tap's flash once its time is up; returns true when that changed what shows.</summary>
    /// <param name="now">Seconds on the host's clock, as in <see cref="UiInputEvent.TimeSeconds"/>.</param>
    public bool Advance(double now)
    {
        if (!IsFlashing || now < flashUntil)
        {
            return false;
        }

        PressedAction = null;
        flashUntil = double.NegativeInfinity;
        return true;
    }

    /// <summary>Forgets the hover and press, for when a dialog or loader opens over the controls.</summary>
    public void Clear()
    {
        HoveredAction = null;
        PressedAction = null;
        flashUntil = double.NegativeInfinity;
    }

    /// <summary>The layer to draw over the control with <paramref name="action"/>: the theme's press layer while it
    /// is pressed, its hover layer while a mouse is over it, or null.</summary>
    public DrawColor? LayerFor(string action, KitTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        if (action == PressedAction)
        {
            return theme.Press;
        }

        return action == HoveredAction && PressedAction is null ? theme.Hover : null;
    }
}
