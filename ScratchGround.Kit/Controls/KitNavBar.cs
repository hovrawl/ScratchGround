namespace ScratchGround.Kit;

/// <summary>One destination in a <see cref="KitNavBar"/> bottom bar or side rail.</summary>
/// <param name="Id">The element id of the tab item.</param>
/// <param name="Label">The visible label (and semantic name).</param>
/// <param name="Action">The action sent when selected.</param>
/// <param name="Icon">Optional icon shown above or beside the label.</param>
public readonly record struct KitNavItem(string Id, string Label, string Action, KitIconShape? Icon = null);

/// <summary>
/// Interactive animation and drag state for a <see cref="KitNavBar.BottomBar"/>.
/// Smoothly glides the active selection pill on tap, and lets users drag the pill horizontally across
/// items to scrub and drop onto a destination on release.
/// </summary>
public sealed class KitNavBarState
{
    private const float DragThreshold = 6f;
    private const float BarPadding = 4f;

    private bool initialized;
    private int currentIndex;
    private float currentX;
    private float currentWidth;
    private float targetX;
    private float targetWidth;
    private float thumbHeight;
    private bool hasGeometry;
    private DrawRect barBounds;
    private readonly List<(string Action, DrawRect LocalRect)> slots = [];

    private bool pointerDown;
    private float dragStartX;
    private float dragGrabOffsetX;
    private double lastAdvanceTime = double.NaN;
    private string? lastSelectedAction;

    /// <summary>True while the user is actively dragging the selection pill along the bar.</summary>
    public bool IsDragging { get; private set; }

    /// <summary>True while the selection pill is smoothly animating toward its target item.</summary>
    public bool IsAnimating =>
        !IsDragging &&
        hasGeometry &&
        (MathF.Abs(currentX - targetX) > 0.35f || MathF.Abs(currentWidth - targetWidth) > 0.35f);

    /// <summary>The action of the item currently highlighted under the dragged pill, or null when not dragging.</summary>
    public string? HoveredAction { get; private set; }

    /// <summary>The action selected when a drag was released on the last <see cref="Update"/>, or null.</summary>
    public string? ActivatedAction { get; private set; }

    /// <summary>
    /// Processes pointer input for the bottom navigation bar. Returns true when a drag or drop was handled
    /// (check <see cref="ActivatedAction"/> on release to switch to the dropped destination).
    /// </summary>
    public bool Update(in UiInputEvent input, string navBarId, IReadOnlyList<KitNavItem> items)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(navBarId);
        ArgumentNullException.ThrowIfNull(items);

        ActivatedAction = null;
        if (items.Count == 0)
        {
            return false;
        }

        switch (input.Kind)
        {
            case UiInputKind.PointerDown:
            {
                if (input.PresentedFrame is not { } frame)
                {
                    return false;
                }

                ArrangedElement? bar = FindBar(frame, navBarId);
                if (bar is null || !Contains(bar.Bounds, input.X, input.Y))
                {
                    return false;
                }

                CaptureGeometry(frame, bar, items);
                pointerDown = true;
                IsDragging = false;
                HoveredAction = null;
                dragStartX = input.X;
                float localX = input.X - bar.Bounds.X;
                if (localX >= currentX && localX <= currentX + currentWidth)
                {
                    dragGrabOffsetX = localX - (currentX + currentWidth * 0.5f);
                }
                else
                {
                    dragGrabOffsetX = 0f;
                }

                return false;
            }

            case UiInputKind.PointerMoved when pointerDown:
            {
                if (!IsDragging && MathF.Abs(input.X - dragStartX) >= DragThreshold)
                {
                    IsDragging = true;
                }

                if (!IsDragging || !hasGeometry || slots.Count == 0)
                {
                    return false;
                }

                float localCenter = (input.X - barBounds.X) - dragGrabOffsetX;
                float minCenter = slots[0].LocalRect.X + slots[0].LocalRect.Width * 0.5f;
                float maxCenter = slots[^1].LocalRect.X + slots[^1].LocalRect.Width * 0.5f;
                float clampedCenter = RubberClamp(localCenter, minCenter, maxCenter, limit: 16f);

                int nearest = NearestSlotIndex(clampedCenter);
                float slotWidth = slots[nearest].LocalRect.Width;
                currentWidth += (slotWidth - currentWidth) * 0.35f;
                currentX = clampedCenter - currentWidth * 0.5f;
                targetX = slots[nearest].LocalRect.X;
                targetWidth = slotWidth;
                currentIndex = nearest;
                HoveredAction = slots[nearest].Action;
                return true;
            }

            case UiInputKind.PointerUp or UiInputKind.PointerCaptureLost when pointerDown:
            {
                bool wasDragging = IsDragging;
                pointerDown = false;
                IsDragging = false;
                if (!wasDragging)
                {
                    HoveredAction = null;
                    return false;
                }

                if (hasGeometry && slots.Count > 0)
                {
                    float center = currentX + currentWidth * 0.5f;
                    int dropIndex = NearestSlotIndex(center);
                    currentIndex = dropIndex;
                    targetX = slots[dropIndex].LocalRect.X;
                    targetWidth = slots[dropIndex].LocalRect.Width;
                    ActivatedAction = slots[dropIndex].Action;
                    lastSelectedAction = ActivatedAction;
                }

                HoveredAction = null;
                return true;
            }

            default:
                return false;
        }
    }

    /// <summary>Advances the pill's spring animation. Returns true when the scene should redraw.</summary>
    public bool Advance(double nowSeconds)
    {
        if (double.IsNaN(lastAdvanceTime) || nowSeconds < lastAdvanceTime)
        {
            lastAdvanceTime = nowSeconds;
            return IsAnimating;
        }

        float dt = Math.Clamp((float)(nowSeconds - lastAdvanceTime), 0.001f, 0.05f);
        lastAdvanceTime = nowSeconds;

        if (!IsAnimating)
        {
            if (!IsDragging && hasGeometry)
            {
                currentX = targetX;
                currentWidth = targetWidth;
            }

            return false;
        }

        float t = 1f - MathF.Exp(-dt * 18f);
        currentX += (targetX - currentX) * t;
        currentWidth += (targetWidth - currentWidth) * t;

        if (MathF.Abs(currentX - targetX) <= 0.35f && MathF.Abs(currentWidth - targetWidth) <= 0.35f)
        {
            currentX = targetX;
            currentWidth = targetWidth;
        }

        return true;
    }

    internal void SyncSelection(IReadOnlyList<KitNavItem> items, string? selectedAction)
    {
        int selectedIndex = -1;
        for (int i = 0; i < items.Count; i++)
        {
            if (string.Equals(items[i].Action, selectedAction, StringComparison.Ordinal))
            {
                selectedIndex = i;
                break;
            }
        }

        if (selectedIndex < 0)
        {
            selectedIndex = 0;
        }

        if (!IsDragging && !string.Equals(lastSelectedAction, selectedAction, StringComparison.Ordinal))
        {
            lastSelectedAction = selectedAction;
            currentIndex = selectedIndex;
            if (hasGeometry && selectedIndex < slots.Count)
            {
                targetX = slots[selectedIndex].LocalRect.X;
                targetWidth = slots[selectedIndex].LocalRect.Width;
                if (!initialized)
                {
                    currentX = targetX;
                    currentWidth = targetWidth;
                    initialized = true;
                }
            }
        }
        else if (!initialized)
        {
            currentIndex = selectedIndex;
            lastSelectedAction = selectedAction;
        }
    }

    internal KitNavBarThumbAspect? CreateThumbAspect(IReadOnlyList<KitNavItem> items, float itemRadius, KitTheme theme)
    {
        if (items.Count == 0)
        {
            return null;
        }

        DrawColor edge = theme.SubtleBorder.A > 0 ? theme.SubtleBorder : theme.PanelBorder;
        DrawColor shadow = theme.Shadow with { A = theme.Shadow.A * (IsDragging ? 0.70f : 0.38f) };
        float blur = IsDragging ? 10f : 4f;
        float offsetY = IsDragging ? 3f : 1f;

        if (hasGeometry && currentWidth > 1f && thumbHeight > 1f)
        {
            return new KitNavBarThumbAspect(
                X: currentX,
                Y: BarPadding,
                Width: currentWidth,
                Height: thumbHeight,
                Radius: itemRadius,
                Fill: theme.CardSelected,
                TopEdge: theme.HighlightEdge,
                BottomEdge: edge,
                ShadowColor: shadow,
                ShadowBlur: blur,
                ShadowOffsetY: offsetY,
                Normalized: false);
        }

        float normW = 1f / items.Count;
        float normX = Math.Clamp(currentIndex, 0, items.Count - 1) * normW;
        return new KitNavBarThumbAspect(
            X: normX,
            Y: 0,
            Width: normW,
            Height: 1,
            Radius: itemRadius,
            Fill: theme.CardSelected,
            TopEdge: theme.HighlightEdge,
            BottomEdge: edge,
            ShadowColor: shadow,
            ShadowBlur: blur,
            ShadowOffsetY: offsetY,
            Normalized: true);
    }

    private void CaptureGeometry(ElementFrame frame, ArrangedElement bar, IReadOnlyList<KitNavItem> items)
    {
        barBounds = bar.Bounds;
        slots.Clear();
        float measuredHeight = MathF.Max(0, bar.Bounds.Height - BarPadding * 2f);

        for (int i = 0; i < items.Count; i++)
        {
            string itemId = items[i].Id;
            ArrangedElement? el = null;
            for (int e = 0; e < frame.Elements.Count; e++)
            {
                ArrangedElement candidate = frame.Elements[e];
                if (string.Equals(candidate.Id, itemId, StringComparison.Ordinal) &&
                    candidate.Path.Length > bar.Path.Length &&
                    candidate.Path.StartsWith(bar.Path, StringComparison.Ordinal))
                {
                    el = candidate;
                    break;
                }
            }

            if (el is not null)
            {
                var local = new DrawRect(
                    el.Bounds.X - bar.Bounds.X,
                    el.Bounds.Y - bar.Bounds.Y,
                    el.Bounds.Width,
                    el.Bounds.Height);
                slots.Add((items[i].Action, local));
                measuredHeight = el.Bounds.Height;
            }
        }

        if (slots.Count == items.Count)
        {
            thumbHeight = measuredHeight;
            int idx = Math.Clamp(currentIndex, 0, slots.Count - 1);
            targetX = slots[idx].LocalRect.X;
            targetWidth = slots[idx].LocalRect.Width;
            if (!hasGeometry || !initialized)
            {
                currentX = targetX;
                currentWidth = targetWidth;
                initialized = true;
            }

            hasGeometry = true;
        }
    }

    private int NearestSlotIndex(float localCenterX)
    {
        int best = 0;
        float bestDist = float.PositiveInfinity;
        for (int i = 0; i < slots.Count; i++)
        {
            float c = slots[i].LocalRect.X + slots[i].LocalRect.Width * 0.5f;
            float d = MathF.Abs(localCenterX - c);
            if (d < bestDist)
            {
                bestDist = d;
                best = i;
            }
        }

        return best;
    }

    private static float RubberClamp(float value, float min, float max, float limit)
    {
        if (value < min)
        {
            float over = min - value;
            return min - (over * limit) / (over + limit);
        }

        if (value > max)
        {
            float over = value - max;
            return max + (over * limit) / (over + limit);
        }

        return value;
    }

    private static ArrangedElement? FindBar(ElementFrame frame, string navBarId)
    {
        for (int i = frame.Elements.Count - 1; i >= 0; i--)
        {
            if (string.Equals(frame.Elements[i].Id, navBarId, StringComparison.Ordinal))
            {
                return frame.Elements[i];
            }
        }

        return null;
    }

    private static bool Contains(DrawRect r, float x, float y) =>
        x >= r.X && x <= r.Right && y >= r.Y && y <= r.Bottom;
}

/// <summary>
/// Navigation bars for compact bottom tabs (capsule-styled) and medium/desktop side rails, with automatic
/// <see cref="UiRole.TabList"/> and <see cref="UiRole.Tab"/> semantics.
/// </summary>
public static class KitNavBar
{
    /// <summary>Describes a horizontal capsule-style bottom tab bar with optional animated/draggable pill state.</summary>
    public static void BottomBar(
        UiBuilder ui,
        string id,
        IReadOnlyList<KitNavItem> items,
        string? selectedAction,
        KitTheme theme,
        KitPointer? pointer = null,
        KitNavBarState? state = null)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(theme);

        float barRadius = theme.Radius + 10;
        float itemRadius = theme.Radius + 6;
        bool touch = pointer?.IsTouch == true;
        float itemHeight = MathF.Max(theme.ControlHeightFor(touch), 46);

        state?.SyncSelection(items, selectedAction);
        KitNavBarThumbAspect? thumbAspect = state?.CreateThumbAspect(items, itemRadius, theme);
        string? highlightedAction = state?.IsDragging == true ? state.HoveredAction : selectedAction;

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
                   PaintAspects = thumbAspect is not null ? [thumbAspect] : [],
                   Semantics = new ElementSemantics(UiRole.TabList, "Navigation"),
               }))
        {
            for (int i = 0; i < items.Count; i++)
            {
                KitNavItem item = items[i];
                bool active = string.Equals(item.Action, highlightedAction, StringComparison.Ordinal);
                DrawColor? layer = state?.IsDragging == true ? null : pointer?.LayerFor(item.Action, theme);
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
                           Background = thumbAspect is null && active ? new ElementBackground(theme.CardSelected, itemRadius) : null,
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
