namespace ScratchGround.Kit;

/// <summary>One selectable option in a <see cref="KitSelect"/> dropdown or sheet.</summary>
/// <param name="Value">The stable value returned in <see cref="KitSelectChoice.Value"/> when chosen.</param>
/// <param name="Label">The visible label shown in the trigger and menu.</param>
public sealed record KitSelectOption(string Value, string Label)
{
    /// <summary>Optional secondary line shown when rendered in a bottom sheet.</summary>
    public string? Detail { get; init; }

    /// <summary>Optional leading icon.</summary>
    public KitIconShape? Icon { get; init; }

    /// <summary>False to show the option dimmed and non-selectable.</summary>
    public bool Enabled { get; init; } = true;
}

/// <summary>
/// A single-call selector control (dropdown menu on desktop, bottom sheet on compact touch viewports) managed by
/// <see cref="KitOverlays"/>. Use this instead of cycling buttons whenever choosing from 3+ options or named modes.
/// </summary>
public static class KitSelect
{
    internal const string TriggerPrefix = "kit-select:";
    internal const string SheetCloseAction = "kit-select-sheet:close";
    internal const string PopupPrefix = "select:";

    internal static string PickPrefix(string selectId) => "kit-select-pick:" + selectId + ":";

    internal static string PickAction(string selectId, int index) => PickPrefix(selectId) + index;

    /// <summary>Describes the selector trigger button and registers its options with <paramref name="overlays"/>.</summary>
    /// <param name="ui">The builder to describe into.</param>
    /// <param name="id">The element id and select identifier (unique in the scene).</param>
    /// <param name="selectedValue">The currently chosen <see cref="KitSelectOption.Value"/>, or null.</param>
    /// <param name="options">The available choices, in display order.</param>
    /// <param name="theme">The theme to draw it in.</param>
    /// <param name="overlays">The scene's <see cref="KitOverlays"/> coordinator.</param>
    /// <param name="pointer">Optional hover and press state.</param>
    /// <param name="name">Human-readable name for the sheet heading and semantics (defaults to <paramref name="id"/>).</param>
    /// <param name="placeholder">Text shown when <paramref name="selectedValue"/> matches no option.</param>
    /// <param name="menuWidth">Width of the desktop popup menu, in DIPs.</param>
    /// <param name="grow">True to expand to fill available row width.</param>
    /// <param name="compact">True for a compact pill-shaped trigger suited to toolbars.</param>
    public static void Describe(
        UiBuilder ui,
        string id,
        string? selectedValue,
        IReadOnlyList<KitSelectOption> options,
        KitTheme theme,
        KitOverlays overlays,
        KitPointer? pointer = null,
        string? name = null,
        string? placeholder = null,
        float menuWidth = 220,
        bool grow = false,
        bool compact = false)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(overlays);

        string title = string.IsNullOrWhiteSpace(name) ? id : name;
        overlays.RegisterSelect(id, title, selectedValue, options, menuWidth);

        string? chosenLabel = null;
        KitIconShape? chosenIcon = null;
        for (int i = 0; i < options.Count; i++)
        {
            if (string.Equals(options[i].Value, selectedValue, StringComparison.Ordinal))
            {
                chosenLabel = options[i].Label;
                chosenIcon = options[i].Icon;
                break;
            }
        }

        string display = chosenLabel ?? placeholder ?? title;
        bool open = overlays.IsSelectOpen(id);
        string triggerAction = TriggerPrefix + id;
        bool touch = pointer?.IsTouch == true;
        float baseHeight = theme.ControlHeightFor(touch);
        float height = compact ? MathF.Max(baseHeight - 2, 30) : baseHeight;
        float radius = compact ? height / 2f : theme.ControlRadius;
        DrawColor? layer = pointer?.LayerFor(triggerAction, theme);
        DrawColor ink = chosenLabel is null ? theme.Muted : theme.Foreground;
        DrawColor restEdge = theme.SubtleBorder.A > 0 ? theme.SubtleBorder : theme.ControlBorder;
        DrawColor borderColor = open ? theme.Focus : restEdge;
        DrawColor fill = open ? theme.CardSelected : theme.Button;
        bool crafted = theme.HighlightEdge.A > 0;

        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Gap: 6)
                   {
                       Width = grow ? ElementSize.Grow with { Shrink = true } : ElementSize.Fit with { Shrink = true },
                       Height = ElementSize.Fixed(height),
                       Sides = new ElementPadding(compact ? 12 : 11, 0, compact ? 10 : 9, 0),
                       AlignY = ElementAlign.Center,
                   },
                   Background = crafted && !open
                       ? new ElementBackground(fill, radius)
                       {
                           Brush = DrawBrush.Vertical(
                               theme.IsDark ? KitColors.Mix(fill, new DrawColor(1f, 1f, 1f), 0.04f) : fill,
                               KitColors.Mix(fill, theme.Panel, theme.IsDark ? 0.35f : 0.45f)),
                       }
                       : new ElementBackground(fill, radius),
                   Shadow = crafted && theme.Shadow.A > 0
                       ? new ElementShadow(0, 1, 3.5f, theme.Shadow with { A = theme.Shadow.A * 0.45f })
                       : null,
                   Border = crafted && !open
                       ? ElementBorder.FromBrush(DrawBrush.Vertical(theme.HighlightEdge, borderColor), 1, radius)
                       : new ElementBorder(borderColor, 1, radius),
                   Interaction = new ElementInteraction(triggerAction, radius),
                   Semantics = new ElementSemantics(
                       UiRole.Button,
                       $"{title}: {display}",
                       open ? UiStates.Expanded : UiStates.Collapsed,
                       display),
                   PaintAspects = layer is { } color ? [new KitLayerAspect(color)] : [],
                   Cursor = UiCursor.Pointer,
               }))
        {
            if (chosenIcon is { } icon)
            {
                KitText.Icon(ui, "icon", icon, ink, size: compact ? 14 : 16);
            }

            using (ui.OpenElement("label", new ElementOptions
                   {
                       Layout = new ElementLayout
                       {
                           Width = grow ? ElementSize.Grow with { Shrink = true } : ElementSize.Fit with { Shrink = true },
                       },
                       Text = new ElementText(display, compact ? theme.Type.Caption with { Weight = 600 } : theme.Type.Button, ink),
                   }))
            {
            }

            KitText.Icon(ui, "chevron", open ? KitIcons.ChevronUp : KitIcons.ChevronDown, theme.Muted, size: 12);
        }
    }
}
