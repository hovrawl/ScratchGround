namespace ScratchGround.Kit;

/// <summary>One destination in a <see cref="KitNavBar"/> bottom bar or side rail.</summary>
/// <param name="Id">The element id of the tab item.</param>
/// <param name="Label">The visible label (and semantic name).</param>
/// <param name="Action">The action sent when selected.</param>
/// <param name="Icon">Optional icon shown above or beside the label.</param>
public readonly record struct KitNavItem(string Id, string Label, string Action, KitIconShape? Icon = null);

/// <summary>
/// Navigation bars for compact bottom tabs (capsule-styled) and medium/desktop side rails, with automatic
/// <see cref="UiRole.TabList"/> and <see cref="UiRole.Tab"/> semantics.
/// </summary>
public static class KitNavBar
{
    /// <summary>Describes a horizontal capsule-style bottom tab bar.</summary>
    public static void BottomBar(
        UiBuilder ui,
        string id,
        IReadOnlyList<KitNavItem> items,
        string? selectedAction,
        KitTheme theme,
        KitPointer? pointer = null)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(theme);

        float barRadius = theme.Radius + 10;
        float itemRadius = theme.Radius + 6;
        bool touch = pointer?.IsTouch == true;
        float itemHeight = MathF.Max(theme.ControlHeightFor(touch), 46);

        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Padding: 4, Gap: 4)
                   {
                       Width = ElementSize.Grow with { Shrink = true },
                   },
                   Background = new ElementBackground(theme.Chrome, barRadius),
                   Shadow = new ElementShadow(0, 6, 18, theme.Shadow),
                   Border = theme.HighlightEdge.A > 0
                       ? ElementBorder.FromBrush(DrawBrush.Vertical(theme.HighlightEdge, theme.SubtleBorder.A > 0 ? theme.SubtleBorder : theme.PanelBorder), 1, barRadius)
                       : new ElementBorder(theme.PanelBorder, 1, barRadius),
                   Semantics = new ElementSemantics(UiRole.TabList, "Navigation"),
               }))
        {
            for (int i = 0; i < items.Count; i++)
            {
                KitNavItem item = items[i];
                bool active = string.Equals(item.Action, selectedAction, StringComparison.Ordinal);
                DrawColor? layer = pointer?.LayerFor(item.Action, theme);
                DrawColor ink = active ? theme.Foreground : theme.Muted;

                using (ui.OpenElement(item.Id, new ElementOptions
                       {
                           Layout = new ElementLayout(ElementDirection.Column, Gap: 2)
                           {
                               Width = ElementSize.Grow with { Shrink = true },
                               Height = ElementSize.Fit with { Min = itemHeight },
                               Sides = new ElementPadding(4, 4, 4, 4),
                               AlignX = ElementAlign.Center,
                               AlignY = ElementAlign.Center,
                           },
                           Background = active ? new ElementBackground(theme.CardSelected, itemRadius) : null,
                           Interaction = new ElementInteraction(item.Action, itemRadius),
                           Semantics = new ElementSemantics(UiRole.Tab, item.Label, active ? UiStates.Selected : UiStates.None),
                           PaintAspects = layer is { } color ? [new KitLayerAspect(color)] : [],
                           Cursor = UiCursor.Pointer,
                       }))
                {
                    if (item.Icon is { } icon)
                    {
                        KitText.Icon(ui, "icon", icon, active ? theme.Accent : theme.Muted, size: 16);
                    }

                    KitText.Label(ui, "label", item.Label,
                        theme.Type.Caption with { Weight = active ? 650 : 500 }, ink);
                }
            }
        }
    }

    /// <summary>Describes a vertical navigation rail for tablet and desktop shells.</summary>
    public static void Rail(
        UiBuilder ui,
        string id,
        IReadOnlyList<KitNavItem> items,
        string? selectedAction,
        KitTheme theme,
        KitPointer? pointer = null,
        float width = 60)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(theme);

        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column, Padding: 6, Gap: 6)
                   {
                       Width = ElementSize.Fixed(width),
                       Height = ElementSize.Grow with { Shrink = true },
                   },
                   Background = new ElementBackground(theme.Panel, theme.Radius),
                   Border = new ElementBorder(theme.PanelBorder, 1, theme.Radius),
                   Semantics = new ElementSemantics(UiRole.TabList, "Navigation"),
               }))
        {
            for (int i = 0; i < items.Count; i++)
            {
                KitNavItem item = items[i];
                bool active = string.Equals(item.Action, selectedAction, StringComparison.Ordinal);
                DrawColor? layer = pointer?.LayerFor(item.Action, theme);
                DrawColor ink = active ? theme.Foreground : theme.Muted;

                using (ui.OpenElement(item.Id, new ElementOptions
                       {
                           Layout = new ElementLayout(ElementDirection.Column, Padding: 4, Gap: 3)
                           {
                               Width = ElementSize.Grow with { Shrink = true },
                               Height = ElementSize.Fit with { Min = 46 },
                               AlignX = ElementAlign.Center,
                               AlignY = ElementAlign.Center,
                           },
                           Background = active ? new ElementBackground(theme.CardSelected, theme.ControlRadius) : null,
                           Interaction = new ElementInteraction(item.Action, theme.ControlRadius),
                           Semantics = new ElementSemantics(UiRole.Tab, item.Label, active ? UiStates.Selected : UiStates.None),
                           PaintAspects = layer is { } color ? [new KitLayerAspect(color)] : [],
                           Cursor = UiCursor.Pointer,
                       }))
                {
                    if (item.Icon is { } icon)
                    {
                        KitText.Icon(ui, "icon", icon, active ? theme.Accent : theme.Muted, size: 16);
                    }

                    KitText.Label(ui, "label", item.Label,
                        theme.Type.Caption with { Weight = active ? 650 : 500 }, ink);
                }
            }
        }
    }
}
