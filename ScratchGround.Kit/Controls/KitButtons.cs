namespace ScratchGround.Kit;

/// <summary>How a button looks, from the main action down to a quiet one.</summary>
public enum KitButtonKind
{
    /// <summary>A filled button with an edge, for most actions.</summary>
    Normal,

    /// <summary>The accent fill, for the main action of a screen or dialog.</summary>
    Accent,

    /// <summary>The danger fill, for an action that deletes or can't be undone.</summary>
    Danger,

    /// <summary>No fill or edge until it is hovered or pressed, for toolbars and window buttons.</summary>
    Quiet,
}

/// <summary>A button to describe with <see cref="KitButtons.Describe"/>: an icon, a label or both.</summary>
/// <param name="Action">The action it sends; also how <see cref="KitPointer"/> finds it.</param>
public sealed record KitButton(string Action)
{
    /// <summary>The label, or null for an icon-only square button. Leave it out when the row is narrow, and show
    /// the name some other way (a tooltip, the status bar).</summary>
    public string? Label { get; init; }

    /// <summary>What to call an icon-only button, for tests, assistants and later screen readers. Null for the label.</summary>
    public string? Name { get; init; }

    /// <summary>The icon before the label, or null for none.</summary>
    public KitIconShape? Icon { get; init; }

    /// <summary>How it looks.</summary>
    public KitButtonKind Kind { get; init; }

    /// <summary>False to draw it dimmed and send nothing.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>True to fill the row's width instead of fitting its content.</summary>
    public bool Grow { get; init; }

    /// <summary>Optional corner radius override (e.g., <c>height / 2</c> for a circular or pill button).</summary>
    public float? Radius { get; init; }
}

/// <summary>A choice to describe with <see cref="KitButtons.Segmented"/>.</summary>
/// <param name="Label">What it says.</param>
/// <param name="Action">The action it sends when picked.</param>
public readonly record struct KitSegment(string Label, string Action);

/// <summary>One selectable pill inside a wrapping <see cref="KitButtons.PillGroup"/>.</summary>
/// <param name="Label">The visible pill label.</param>
/// <param name="Action">The action sent when pressed.</param>
/// <param name="Selected">True when currently chosen.</param>
public readonly record struct KitPillItem(string Label, string Action, bool Selected = false);

/// <summary>
/// Buttons, pills and segmented choices in a <see cref="KitTheme"/>, with hover and press layers from a
/// <see cref="KitPointer"/>. Icons and layers need <see cref="KitAspectRenderer"/> on the host.
/// </summary>
public static class KitButtons
{
    /// <summary>A button: square when it has no label, as wide as its content otherwise.</summary>
    /// <param name="ui">The builder to describe into.</param>
    /// <param name="id">The element's id.</param>
    /// <param name="button">What the button shows and sends.</param>
    /// <param name="theme">The theme to draw it in.</param>
    /// <param name="pointer">The hover and press state; null for none.</param>
    public static void Describe(UiBuilder ui, string id, KitButton button, KitTheme theme, KitPointer? pointer = null)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(button);
        ArgumentNullException.ThrowIfNull(theme);
        float height = theme.ControlHeightFor(pointer?.IsTouch == true);
        float radius = button.Radius is { } r ? MathF.Min(r, height / 2f) : theme.ControlRadius;
        DrawColor quietEdge = theme.SubtleBorder.A > 0 ? theme.SubtleBorder : theme.ControlBorder;
        (DrawColor fill, DrawColor? edge, DrawColor ink) = button.Kind switch
        {
            KitButtonKind.Accent => (theme.Accent, (DrawColor?)theme.AccentBorder, theme.OnAccent),
            KitButtonKind.Danger => (theme.Danger, theme.DangerBorder, theme.OnDanger),
            KitButtonKind.Quiet => (new DrawColor(0, 0, 0, 0), null, theme.Foreground),
            _ => (theme.Button, quietEdge, theme.Foreground),
        };

        if (!button.Enabled)
        {
            fill = fill with { A = fill.A * 0.5f };
            edge = edge is { } line ? line with { A = 0.4f } : null;
            ink = theme.Muted with { A = 0.6f };
        }

        DrawColor? layer = button.Enabled ? pointer?.LayerFor(button.Action, theme) : null;
        bool labelled = button.Label is not null;
        bool crafted = button.Enabled && button.Kind != KitButtonKind.Quiet && theme.HighlightEdge.A > 0;
        ElementBackground background = crafted
            ? button.Kind switch
            {
                KitButtonKind.Accent => new ElementBackground(fill, radius)
                {
                    Brush = DrawBrush.Vertical(
                        KitColors.Mix(fill, new DrawColor(1f, 1f, 1f), 0.12f),
                        KitColors.Mix(fill, new DrawColor(0f, 0f, 0f), 0.08f)),
                },
                KitButtonKind.Normal => new ElementBackground(fill, radius)
                {
                    Brush = DrawBrush.Vertical(
                        theme.IsDark ? KitColors.Mix(fill, new DrawColor(1f, 1f, 1f), 0.04f) : fill,
                        KitColors.Mix(fill, theme.Panel, theme.IsDark ? 0.35f : 0.45f)),
                },
                _ => new ElementBackground(fill, radius),
            }
            : new ElementBackground(fill, radius);

        ElementBorder? borderOption = edge is { } border
            ? crafted
                ? ElementBorder.FromBrush(
                    CraftedBorderBrush(theme, border, isAccent: button.Kind == KitButtonKind.Accent),
                    1, radius)
                : new ElementBorder(border, 1, radius)
            : null;

        ElementShadow? shadow = crafted && theme.Shadow.A > 0
            ? new ElementShadow(
                0,
                button.Kind == KitButtonKind.Accent ? 2f : 1f,
                button.Kind == KitButtonKind.Accent ? 7f : 3.5f,
                theme.Shadow with { A = theme.Shadow.A * (button.Kind == KitButtonKind.Accent ? 0.85f : 0.50f) })
            : null;

        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Gap: 7)
                   {
                       Width = button.Grow ? ElementSize.Grow : labelled ? ElementSize.Fit : ElementSize.Fixed(height),
                       Height = ElementSize.Fixed(height),
                       Sides = labelled ? new ElementPadding(button.Icon is null ? 13 : 11, 0, 13, 0) : null,
                       AlignX = ElementAlign.Center,
                       AlignY = ElementAlign.Center,
                   },
                   Background = background,
                   Shadow = shadow,
                   Border = borderOption,
                   Interaction = button.Enabled ? new ElementInteraction(button.Action, radius) : null,
                   Semantics = new ElementSemantics(UiRole.Button, button.Name, button.Enabled ? UiStates.None : UiStates.Disabled),
                   PaintAspects = layer is { } color ? [new KitLayerAspect(color)] : [],
               }))
        {
            if (button.Icon is { } icon)
            {
                KitText.Icon(ui, "icon", icon, ink);
            }

            if (button.Label is { } label)
            {
                KitText.Label(ui, "label", label, theme.Type.Button, ink);
            }
        }
    }

    /// <summary>A rounded pill: a choice that is on or off, such as a filter or one of a segmented set.</summary>
    /// <param name="ui">The builder to describe into.</param>
    /// <param name="id">The element's id.</param>
    /// <param name="label">What it says.</param>
    /// <param name="action">The action it sends.</param>
    /// <param name="selected">True to draw it chosen, in the accent.</param>
    /// <param name="theme">The theme to draw it in.</param>
    /// <param name="pointer">The hover and press state; null for none.</param>
    public static void Pill(UiBuilder ui, string id, string label, string action, bool selected, KitTheme theme,
        KitPointer? pointer = null)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(theme);
        float height = MathF.Max(theme.ControlHeightFor(pointer?.IsTouch == true) - 4, 28);
        float radius = height / 2;
        DrawColor? layer = pointer?.LayerFor(action, theme);
        DrawColor restEdge = theme.SubtleBorder.A > 0 ? theme.SubtleBorder : theme.ControlBorder;
        DrawColor pillFill = selected ? theme.Accent : theme.Button;
        DrawColor pillEdge = selected ? theme.AccentBorder : restEdge;
        bool crafted = theme.HighlightEdge.A > 0;
        ElementBackground pillBg = crafted
            ? selected
                ? new ElementBackground(pillFill, radius)
                {
                    Brush = DrawBrush.Vertical(
                        KitColors.Mix(pillFill, new DrawColor(1f, 1f, 1f), 0.10f),
                        KitColors.Mix(pillFill, new DrawColor(0f, 0f, 0f), 0.08f)),
                }
                : new ElementBackground(pillFill, radius)
                {
                    Brush = DrawBrush.Vertical(pillFill, KitColors.Mix(pillFill, theme.Panel, 0.35f)),
                }
            : new ElementBackground(pillFill, radius);
        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row)
                   {
                       Width = ElementSize.Fit with { Shrink = true },
                       Height = ElementSize.Fixed(height),
                       Sides = new ElementPadding(12, 0, 12, 0),
                       AlignX = ElementAlign.Center,
                       AlignY = ElementAlign.Center,
                   },
                   Background = pillBg,
                   Shadow = crafted && theme.Shadow.A > 0
                       ? new ElementShadow(0, 1, 3.5f, theme.Shadow with { A = theme.Shadow.A * 0.45f })
                       : null,
                   Border = crafted
                       ? ElementBorder.FromBrush(
                           CraftedBorderBrush(theme, pillEdge, isAccent: selected),
                           1, radius)
                       : new ElementBorder(pillEdge, 1, radius),
                   Interaction = new ElementInteraction(action, radius),
                   Semantics = new ElementSemantics(UiRole.Button, States: selected ? UiStates.Selected : UiStates.None),
                   PaintAspects = layer is { } color ? [new KitLayerAspect(color)] : [],
               }))
        {
            KitText.Label(ui, "label", label, theme.Type.Caption with { Weight = 600 }, selected ? theme.OnAccent : theme.Foreground);
        }
    }

    /// <summary>A unified pill track of mutually exclusive choices where one thumb is lifted, such as Light, Dark and System.</summary>
    /// <param name="ui">The builder to describe into.</param>
    /// <param name="id">The row's id; each option is <c>option-</c> and its index.</param>
    /// <param name="segments">The choices, in order.</param>
    /// <param name="selectedAction">The action of the chosen one, or null for none.</param>
    /// <param name="theme">The theme to draw it in.</param>
    /// <param name="pointer">The hover and press state; null for none.</param>
    public static void Segmented(UiBuilder ui, string id, IReadOnlyList<KitSegment> segments, string? selectedAction,
        KitTheme theme, KitPointer? pointer = null)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentNullException.ThrowIfNull(theme);
        float height = MathF.Max(theme.ControlHeightFor(pointer?.IsTouch == true) - 4, 28);
        float thumbRadius = height / 2f;
        float trackRadius = (height + 6) / 2f;
        DrawColor edge = theme.SubtleBorder.A > 0 ? theme.SubtleBorder : theme.PanelBorder;
        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Padding: 3, Gap: 2) { AlignY = ElementAlign.Center },
                   Background = new ElementBackground(theme.Panel, trackRadius),
                   Border = new ElementBorder(edge, 1, trackRadius),
               }))
        {
            for (int index = 0; index < segments.Count; index++)
            {
                KitSegment segment = segments[index];
                bool selected = segment.Action == selectedAction;
                DrawColor? layer = pointer?.LayerFor(segment.Action, theme);
                using (ui.OpenElement("option-" + index, new ElementOptions
                       {
                           Layout = new ElementLayout(ElementDirection.Row)
                           {
                               Width = ElementSize.Fit with { Shrink = true },
                               Height = ElementSize.Fixed(height),
                               Sides = new ElementPadding(12, 0, 12, 0),
                               AlignX = ElementAlign.Center,
                               AlignY = ElementAlign.Center,
                           },
                           Background = selected ? new ElementBackground(theme.Card, thumbRadius) : null,
                           Shadow = selected && theme.Shadow.A > 0
                               ? new ElementShadow(0, 1, 3.5f, theme.Shadow with { A = theme.Shadow.A * 0.6f })
                               : null,
                           Border = selected
                               ? theme.HighlightEdge.A > 0
                                   ? ElementBorder.FromBrush(CraftedBorderBrush(theme, edge), 1, thumbRadius)
                                   : new ElementBorder(edge, 1, thumbRadius)
                               : null,
                           Interaction = new ElementInteraction(segment.Action, thumbRadius),
                           Semantics = new ElementSemantics(UiRole.RadioButton, segment.Label,
                               selected ? UiStates.Selected | UiStates.Checked : UiStates.None),
                           PaintAspects = layer is { } color ? [new KitLayerAspect(color)] : [],
                           Cursor = UiCursor.Pointer,
                       }))
                {
                    KitText.Label(ui, "label", segment.Label,
                        theme.Type.Caption with { Weight = selected ? 650 : 500 },
                        selected ? theme.Foreground : theme.Muted);
                }
            }
        }
    }

    /// <summary>
    /// Describes a collection of pills that automatically wrap onto multiple rows within
    /// <paramref name="availableWidth"/> DIPs so tags and multi-select chips never clip horizontally on narrow screens.
    /// </summary>
    public static void PillGroup(
        UiBuilder ui,
        string id,
        IReadOnlyList<KitPillItem> items,
        float availableWidth,
        KitTheme theme,
        KitPointer? pointer = null,
        float gap = 6)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(theme);
        if (items.Count == 0)
        {
            return;
        }

        float maxRowWidth = MathF.Max(140f, availableWidth);
        float charWidth = theme.Type.Caption.Size * 0.64f;
        var rows = new List<List<(int Index, KitPillItem Item)>>();
        var currentRow = new List<(int Index, KitPillItem Item)>();
        float usedWidth = 0f;

        for (int i = 0; i < items.Count; i++)
        {
            KitPillItem item = items[i];
            float estWidth = MathF.Max(48f, item.Label.Length * charWidth + 28f);
            float needed = currentRow.Count == 0 ? estWidth : gap + estWidth;
            if (currentRow.Count > 0 && usedWidth + needed > maxRowWidth)
            {
                rows.Add(currentRow);
                currentRow = [];
                usedWidth = 0f;
                needed = estWidth;
            }

            currentRow.Add((i, item));
            usedWidth += needed;
        }

        if (currentRow.Count > 0)
        {
            rows.Add(currentRow);
        }

        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column, Gap: gap)
                   {
                       Width = ElementSize.Grow with { Shrink = true },
                   },
               }))
        {
            for (int r = 0; r < rows.Count; r++)
            {
                using (ui.OpenElement("row-" + r, new ElementOptions
                       {
                           Layout = new ElementLayout(ElementDirection.Row, Gap: gap)
                           {
                               Width = ElementSize.Grow with { Shrink = true },
                               AlignY = ElementAlign.Center,
                           },
                       }))
                {
                    foreach ((int idx, KitPillItem item) in rows[r])
                    {
                        Pill(ui, "pill-" + idx, item.Label, item.Action, item.Selected, theme, pointer);
                    }
                }
            }
        }
    }

    internal static DrawBrush CraftedBorderBrush(KitTheme theme, DrawColor edge, bool isAccent = false)
    {
        if (isAccent)
        {
            return DrawBrush.Vertical(new DrawColor(1f, 1f, 1f, 0.24f), edge);
        }

        if (theme.IsDark)
        {
            return DrawBrush.Vertical(theme.HighlightEdge, edge);
        }

        DrawColor topEdge = edge with { A = MathF.Max(edge.A, 0.11f) };
        DrawColor bottomEdge = edge with { A = MathF.Min(1f, MathF.Max(edge.A * 1.45f, 0.16f)) };
        return DrawBrush.Vertical(topEdge, bottomEdge);
    }
}
