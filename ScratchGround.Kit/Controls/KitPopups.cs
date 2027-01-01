namespace ScratchGround.Kit;

/// <summary>One line of a <see cref="KitPopups.DescribeMenu"/> menu.</summary>
/// <param name="Label">What it says.</param>
/// <param name="Action">The action it sends.</param>
public sealed record KitMenuItem(string Label, string Action)
{
    /// <summary>An icon before the label, or null.</summary>
    public KitIconShape? Icon { get; init; }

    /// <summary>True to draw it in the danger colour, for an item that deletes.</summary>
    public bool Danger { get; init; }

    /// <summary>True to show a tick after it, for an item that is on.</summary>
    public bool Checked { get; init; }

    /// <summary>False to draw it dimmed and send nothing.</summary>
    public bool Enabled { get; init; } = true;
}

/// <summary>
/// One popup at a time, such as a menu or a small panel, attached to the control that opened it and closed by a press
/// outside it, Escape or the window losing focus: the Dock's rule, which the other apps' popups only partly had.
/// </summary>
/// <remarks>
/// <para>Open it with <see cref="Open(string, in UiInputEvent)"/> from the input that pressed the control, pass every input event to
/// <see cref="Update"/> first (it returns true when it closed the popup, and the event should go no further), and
/// describe it with <see cref="OpenCard"/> or <see cref="DescribeMenu"/> near the end of the scene.</para>
/// <para>A press on the control that opened the popup closes it too, so the same control toggles it.</para>
/// </remarks>
public sealed class KitPopups
{
    /// <summary>The id of the popup's card element.</summary>
    public const string CardId = "kit-popup";

    private const float Gap = 4;
    private DrawRect anchor;
    private string? anchorAction;

    /// <summary>The id of the open popup, or null.</summary>
    public string? OpenId { get; private set; }

    /// <summary>True while the popup with <paramref name="id"/> is open.</summary>
    public bool IsOpen(string id) => OpenId == id;

    /// <summary>Opens a popup by the control an input pressed, closing any other.</summary>
    /// <param name="id">The popup's id, which the app checks with <see cref="IsOpen"/>.</param>
    /// <param name="input">The press on the control, for its bounds and action.</param>
    public void Open(string id, in UiInputEvent input)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArrangedElement? element = input.ElementPath is { } path ? input.PresentedFrame?.FindElement(path) : null;
        Open(id, element?.Bounds ?? new DrawRect(input.X, input.Y, 0, 0), element?.Options.Interaction?.Action);
    }

    /// <summary>Opens a popup by a box in window DIPs, closing any other.</summary>
    /// <param name="id">The popup's id.</param>
    /// <param name="anchorBounds">The control the popup belongs to.</param>
    /// <param name="anchorAction">The control's action, so a second press on it closes the popup; null for none.</param>
    public void Open(string id, DrawRect anchorBounds, string? anchorAction = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        OpenId = id;
        anchor = anchorBounds;
        this.anchorAction = anchorAction;
    }

    /// <summary>Opens the popup, or closes it when it is open already, as a menu button does.</summary>
    public void Toggle(string id, in UiInputEvent input)
    {
        if (IsOpen(id))
        {
            Close();
        }
        else
        {
            Open(id, input);
        }
    }

    /// <summary>Closes the popup; returns true when one was open.</summary>
    public bool Close()
    {
        bool was = OpenId is not null;
        OpenId = null;
        anchorAction = null;
        return was;
    }

    /// <summary>Closes the popup on a press outside it (including on the control that opened it), Escape or focus
    /// loss. Returns true when it closed the popup, so the event should go no further.</summary>
    public bool Update(in UiInputEvent input)
    {
        if (OpenId is null)
        {
            return false;
        }

        switch (input.Kind)
        {
            case UiInputKind.PointerDown:
                return !IsInside(input) && Close();
            case UiInputKind.KeyDown when input.Key == UiKey.Escape:
            case UiInputKind.FocusLost:
                return Close();
            default:
                return false;
        }
    }

    /// <summary>Opens the popup's card under its control (above it when there is more room there), kept inside the
    /// window; describe the content inside the returned scope.</summary>
    /// <param name="ui">The builder to describe into, near the end of the scene.</param>
    /// <param name="theme">The theme to draw it in.</param>
    /// <param name="width">The card's width in DIPs.</param>
    public UiBuilder.ElementScope OpenCard(UiBuilder ui, KitTheme theme, float width)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(theme);
        UiViewport view = ui.Viewport;
        float viewWidth = view.IsKnown ? view.Width : float.PositiveInfinity;
        float viewHeight = view.IsKnown ? view.Height : float.PositiveInfinity;
        bool above = anchor.Y > viewHeight - (anchor.Y + anchor.Height);
        bool alignRight = anchor.X + width > viewWidth - 8 && anchor.X + anchor.Width - width >= 8;
        ElementAnchor point = (above, alignRight) switch
        {
            (true, true) => ElementAnchor.RightBottom,
            (true, false) => ElementAnchor.LeftBottom,
            (false, true) => ElementAnchor.RightTop,
            _ => ElementAnchor.LeftTop,
        };
        float x = alignRight ? anchor.X + anchor.Width : MathF.Max(8, anchor.X);
        float y = above ? anchor.Y - Gap : anchor.Y + anchor.Height + Gap;
        return ui.OpenElement(CardId, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column, Padding: 4, Gap: 2)
            {
                Width = ElementSize.Fixed(MathF.Min(width, viewWidth - 16)),
            },
            Background = new ElementBackground(theme.Card, theme.Radius),
            Shadow = new ElementShadow(0, 8, 22, theme.Shadow),
            Border = theme.HighlightEdge.A > 0
                ? ElementBorder.FromBrush(DrawBrush.Vertical(theme.HighlightEdge, theme.SubtleBorder.A > 0 ? theme.SubtleBorder : theme.ControlBorder), 1, theme.Radius)
                : new ElementBorder(theme.SubtleBorder.A > 0 ? theme.SubtleBorder : theme.ControlBorder, 1, theme.Radius),
            // An interaction of its own, so a press on the card's padding counts as inside it.
            Interaction = new ElementInteraction(CardId, theme.Radius),
            Semantics = new ElementSemantics(UiRole.Group),
            Floating = new ElementFloating(FloatingAttach.Root, point, ElementAnchor.LeftTop, x, y, ZIndex: 110),
        });
    }

    /// <summary>Describes the open popup as a menu of items.</summary>
    /// <param name="ui">The builder to describe into.</param>
    /// <param name="theme">The theme to draw it in.</param>
    /// <param name="items">The menu's items, in order.</param>
    /// <param name="pointer">The hover and press state; null for none.</param>
    /// <param name="width">The menu's width in DIPs.</param>
    public void DescribeMenu(UiBuilder ui, KitTheme theme, IReadOnlyList<KitMenuItem> items, KitPointer? pointer = null,
        float width = 220)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (OpenId is null)
        {
            return;
        }

        float height = theme.ControlHeightFor(pointer?.IsTouch == true);
        using (OpenCard(ui, theme, width))
        {
            for (int index = 0; index < items.Count; index++)
            {
                KitMenuItem item = items[index];
                DrawColor ink = !item.Enabled ? theme.Muted with { A = 0.6f } : item.Danger ? theme.DangerBorder : theme.Foreground;
                DrawColor? layer = item.Enabled ? pointer?.LayerFor(item.Action, theme) : null;
                using (ui.OpenElement("item-" + index, new ElementOptions
                       {
                           Layout = new ElementLayout(ElementDirection.Row, Gap: 8)
                           {
                               Width = ElementSize.Grow,
                               Height = ElementSize.Fixed(height),
                               Sides = new ElementPadding(8, 0, 8, 0),
                               AlignY = ElementAlign.Center,
                           },
                           Interaction = item.Enabled ? new ElementInteraction(item.Action, theme.ControlRadius) : null,
                           Semantics = new ElementSemantics(UiRole.MenuItem, item.Label,
                               (item.Enabled ? UiStates.None : UiStates.Disabled) | (item.Checked ? UiStates.Checked : UiStates.None)),
                           PaintAspects = layer is { } color ? [new KitLayerAspect(color)] : [],
                       }))
                {
                    if (item.Icon is { } icon)
                    {
                        KitText.Icon(ui, "icon", icon, ink);
                    }

                    using (ui.OpenElement("label", new ElementOptions
                           {
                               Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true } },
                               Text = new ElementText(item.Label, theme.Type.Body, ink),
                           }))
                    {
                    }

                    if (item.Checked)
                    {
                        KitText.Icon(ui, "check", KitIcons.Check, theme.AccentBorder);
                    }
                }
            }
        }
    }

    private bool IsInside(in UiInputEvent input)
    {
        if (input.ElementPath is not { } path || input.PresentedFrame is not { } frame)
        {
            return false;
        }

        if (frame.FindElement(path)?.Options.Interaction?.Action is { } action && action == anchorAction)
        {
            return false;
        }

        foreach (ArrangedElement element in frame.Elements)
        {
            if (element.Id == CardId)
            {
                return path == element.Path || path.StartsWith(element.Path + "/", StringComparison.Ordinal);
            }
        }

        return false;
    }
}
