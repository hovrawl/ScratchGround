namespace ScratchGround.Kit;

/// <summary>
/// A clean interactive list row with an optional tinted leading icon badge, primary title, muted secondary detail,
/// and trailing checkmark or chevron.
/// </summary>
public static class KitListRow
{
    /// <summary>Describes one interactive list row.</summary>
    /// <param name="ui">The builder to describe into.</param>
    /// <param name="id">The element id.</param>
    /// <param name="title">The primary label.</param>
    /// <param name="detail">Optional secondary description shown under <paramref name="title"/>.</param>
    /// <param name="action">The interaction action sent when pressed.</param>
    /// <param name="theme">The theme to draw it in.</param>
    /// <param name="pointer">Optional pointer state for hover/press feedback and touch sizing.</param>
    /// <param name="icon">Optional leading icon.</param>
    /// <param name="badgeColor">Optional tint colour for a rounded icon badge behind <paramref name="icon"/>.</param>
    /// <param name="trailingText">Optional muted status/count label on the right.</param>
    /// <param name="selected">True to highlight the row with <see cref="KitTheme.CardSelected"/>.</param>
    /// <param name="enabled">False to dim the row and disable interaction.</param>
    /// <param name="showChevron">True to draw a trailing right chevron.</param>
    /// <param name="showCheck">True to draw a trailing checkmark.</param>
    public static void Describe(
        UiBuilder ui,
        string id,
        string title,
        string? detail,
        string action,
        KitTheme theme,
        KitPointer? pointer = null,
        KitIconShape? icon = null,
        DrawColor? badgeColor = null,
        string? trailingText = null,
        bool selected = false,
        bool enabled = true,
        bool showChevron = false,
        bool showCheck = false)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentNullException.ThrowIfNull(theme);

        bool touch = pointer?.IsTouch == true;
        float minHeight = detail is not null
            ? MathF.Max(theme.ControlHeightFor(touch) + 12, 48)
            : MathF.Max(theme.ControlHeightFor(touch), 36);
        DrawColor ink = enabled ? theme.Foreground : theme.Muted with { A = 0.6f };
        DrawColor subInk = enabled ? theme.Muted : theme.Muted with { A = 0.45f };
        DrawColor? layer = enabled ? pointer?.LayerFor(action, theme) : null;
        UiStates states = (selected ? UiStates.Selected : UiStates.None) |
                          (enabled ? UiStates.None : UiStates.Disabled);

        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Gap: 10)
                   {
                       Width = ElementSize.Grow with { Shrink = true },
                       Height = ElementSize.Fit with { Min = minHeight },
                       Sides = new ElementPadding(10, 6, 10, 6),
                       AlignY = ElementAlign.Center,
                   },
                   Background = selected ? new ElementBackground(theme.CardSelected, theme.Radius) : null,
                   Interaction = enabled ? new ElementInteraction(action, theme.Radius) : null,
                   Semantics = new ElementSemantics(UiRole.ListItem, title, states),
                   PaintAspects = layer is { } color ? [new KitLayerAspect(color)] : [],
                   Cursor = enabled ? UiCursor.Pointer : null,
               }))
        {
            if (icon is { } glyph)
            {
                if (badgeColor is { } tint)
                {
                    using (ui.OpenElement("badge", new ElementOptions
                           {
                               Layout = new ElementLayout(ElementDirection.Row)
                               {
                                   Width = ElementSize.Fixed(30),
                                   Height = ElementSize.Fixed(30),
                                   AlignX = ElementAlign.Center,
                                   AlignY = ElementAlign.Center,
                               },
                               Background = new ElementBackground(tint with { A = theme.IsDark ? 0.18f : 0.14f }, theme.ControlRadius + 2),
                           }))
                    {
                        KitText.Icon(ui, "icon", glyph, enabled ? tint : subInk, size: 16);
                    }
                }
                else
                {
                    KitText.Icon(ui, "icon", glyph, selected ? theme.Accent : subInk, size: 16);
                }
            }

            using (ui.OpenElement("text", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Column, Gap: 2)
                       {
                           Width = ElementSize.Grow with { Shrink = true },
                       },
                   }))
            {
                KitText.Label(ui, "title", title, selected ? theme.Type.BodyStrong : theme.Type.Body, ink);
                if (!string.IsNullOrEmpty(detail))
                {
                    KitText.Label(ui, "detail", detail, theme.Type.Caption, subInk);
                }
            }

            if (!string.IsNullOrEmpty(trailingText))
            {
                KitText.Label(ui, "trailing", trailingText, theme.Type.Caption, subInk);
            }

            if (showCheck)
            {
                KitText.Icon(ui, "check", KitIcons.Check, theme.AccentBorder, size: 14);
            }
            else if (showChevron)
            {
                KitText.Icon(ui, "chevron", KitIcons.ChevronRight, subInk, size: 14);
            }
        }
    }
}
