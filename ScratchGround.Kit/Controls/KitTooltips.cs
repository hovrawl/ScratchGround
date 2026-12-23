namespace ScratchGround.Kit;

/// <summary>
/// Tooltips for controls a mouse rests on: after <see cref="DelaySeconds"/>, a small card under the control (above it
/// near the bottom of the window), kept inside the window. Touch shows none.
/// </summary>
/// <remarks>
/// <para>Pass every input event to <see cref="Update"/>, call <see cref="Advance"/> from the animation hook (keep
/// frames coming while <see cref="IsWaiting"/>), and describe it last with the text for the hovered action. Controls
/// are found by their interaction's action, as <see cref="KitPointer"/> does.</para>
/// <para>The Bar, the Dock (twice), the Emoter and Passenger Scratch each kept this same state.</para>
/// </remarks>
public sealed class KitTooltips
{
    /// <summary>How long the pointer rests on a control before its tooltip shows, in seconds.</summary>
    public const double DelaySeconds = 0.4;

    private const float Gap = 6;
    private const float Margin = 8;
    private const float MaxWidth = 280;

    private string? action;
    private DrawRect anchor;
    private double since;

    /// <summary>The action of the control whose tooltip shows now, or null.</summary>
    public string? VisibleAction { get; private set; }

    /// <summary>True while the pointer rests on a control and its tooltip hasn't shown yet.</summary>
    public bool IsWaiting => action is not null && VisibleAction is null;

    /// <summary>Follows the pointer; returns true when a tooltip went away, so the scene should describe again.</summary>
    public bool Update(in UiInputEvent input)
    {
        switch (input.Kind)
        {
            case UiInputKind.PointerMoved when input.PointerKind != UiPointerKind.Touch:
                string? over = KitPointer.ActionAt(input);
                if (over == action)
                {
                    return false;
                }

                bool hid = VisibleAction is not null;
                action = over;
                VisibleAction = null;
                since = input.TimeSeconds;
                if (over is not null && input.ElementPath is { } path && input.PresentedFrame?.FindElement(path) is { } element)
                {
                    anchor = element.Bounds;
                }

                return hid;
            case UiInputKind.PointerMoved:
            case UiInputKind.PointerDown:
            case UiInputKind.PointerLeft:
            case UiInputKind.PointerCaptureLost:
            case UiInputKind.PointerWheel:
            case UiInputKind.KeyDown:
            case UiInputKind.FocusLost:
                return Hide();
            default:
                return false;
        }
    }

    /// <summary>Shows the tooltip once the pointer has rested long enough; returns true when it appeared.</summary>
    /// <param name="now">Seconds on the host's clock.</param>
    public bool Advance(double now)
    {
        if (action is null || VisibleAction is not null || now - since < DelaySeconds - 1e-9)
        {
            return false;
        }

        VisibleAction = action;
        return true;
    }

    /// <summary>Hides any tooltip until the pointer moves onto a control again; returns true when one was
    /// showing.</summary>
    public bool Hide()
    {
        bool hid = VisibleAction is not null;
        action = null;
        VisibleAction = null;
        return hid;
    }

    /// <summary>Describes the tooltip floating by its control, or nothing when none shows or
    /// <paramref name="textFor"/> has no text for it.</summary>
    /// <param name="ui">The builder to describe into, last in the scene.</param>
    /// <param name="theme">The theme to draw it in.</param>
    /// <param name="textFor">The tooltip's text for an action, or null for none.</param>
    public void Describe(UiBuilder ui, KitTheme theme, Func<string, string?> textFor)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(textFor);
        if (VisibleAction is not { } shown || textFor(shown) is not { Length: > 0 } text)
        {
            return;
        }

        UiViewport view = ui.Viewport;
        float width = view.IsKnown ? view.Width : float.PositiveInfinity;
        float height = view.IsKnown ? view.Height : float.PositiveInfinity;
        // Above the control when it sits in the lower part of the window; under it otherwise.
        bool above = anchor.Y + anchor.Height > height * 0.75f;
        float centre = anchor.X + anchor.Width / 2;
        ElementAnchor point;
        float x;
        if (centre - MaxWidth / 2 < Margin)
        {
            point = above ? ElementAnchor.LeftBottom : ElementAnchor.LeftTop;
            x = MathF.Max(Margin, anchor.X);
        }
        else if (centre + MaxWidth / 2 > width - Margin)
        {
            point = above ? ElementAnchor.RightBottom : ElementAnchor.RightTop;
            x = MathF.Min(width - Margin, anchor.X + anchor.Width);
        }
        else
        {
            point = above ? ElementAnchor.CenterBottom : ElementAnchor.CenterTop;
            x = centre;
        }

        float y = above ? anchor.Y - Gap : anchor.Y + anchor.Height + Gap;
        using (ui.OpenElement("kit-tooltip", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row)
                   {
                       Width = ElementSize.Fit with { Max = MaxWidth },
                       Sides = new ElementPadding(8, 5, 8, 5),
                   },
                   Background = new ElementBackground(theme.Card, theme.ControlRadius),
                   Border = new ElementBorder(theme.ControlBorder, 1, theme.ControlRadius),
                   Floating = new ElementFloating(FloatingAttach.Root, point, ElementAnchor.LeftTop, x, y, ZIndex: 120,
                       CapturesPointer: false),
               }))
        {
            KitText.Paragraph(ui, "text", text, theme.Type.Caption, theme.Foreground);
        }
    }
}
