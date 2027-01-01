namespace ScratchGround.Kit;

/// <summary>How a <see cref="KitNavBar.BottomBar"/> reveals a tab's <see cref="KitNavItem.SubItems"/>.</summary>
public enum KitNavSubMenuMode
{
    /// <summary>
    /// Press-to-open floating overlay above the bar (never pushes layout content). Shows an up/down chevron
    /// affordance on the bar; tapping the chevron or active tab toggles the floating sub-menu.
    /// </summary>
    Popover,

    /// <summary>
    /// Drag-up bottom drawer: shows a grab bar pill on top of the capsule; dragging upward (or tapping the
    /// handle / active tab) lifts the primary tabs and reveals the second sub-row beneath them inside the capsule.
    /// </summary>
    Drawer,
}

/// <summary>One destination in a <see cref="KitNavBar"/> bottom bar, top bar, or side rail.</summary>
/// <param name="Id">The element id of the tab item.</param>
/// <param name="Label">The visible label (and semantic name).</param>
/// <param name="Action">The action sent when selected.</param>
/// <param name="Icon">Optional icon shown above or beside the label.</param>
public readonly record struct KitNavItem(string Id, string Label, string Action, KitIconShape? Icon = null)
{
    /// <summary>Optional second-level destinations shown in an expandable sub-row above the bottom bar.</summary>
    public IReadOnlyList<KitNavItem>? SubItems { get; init; }
}

/// <summary>
/// Interactive animation and drag state for a <see cref="KitNavBar.BottomBar"/>.
/// Smoothly glides the active selection pill on tap, supports horizontal dragging across items to scrub and
/// drop onto a destination on release, and supports dragging vertically up/down (or tapping the active tab /
/// grab handle) to expand or collapse a tab's <see cref="KitNavItem.SubItems"/> row.
/// </summary>
public sealed class KitNavBarState
{
    private const float DragThreshold = 6f;
    private const float BarPadding = 4f;
    private const float SubRowSpan = 42f;

    private enum DragMode { None, Horizontal, Vertical }

    private bool initialized;
    private int currentIndex;
    private float currentX;
    private float currentWidth;
    private float targetX;
    private float targetWidth;
    private float thumbHeight;
    private bool hasGeometry;
    private DrawRect barBounds;
    private readonly List<(string Action, DrawRect LocalRect, bool HasSubItems)> slots = [];

    private bool pointerDown;
    private DragMode dragMode;
    private float dragStartX;
    private float dragStartY;
    private float dragGrabOffsetX;
    private float subDragStartProgress;
    private float subRowProgress = 1f;
    private bool subRowOpen = true;
    private KitNavSubMenuMode activeMode = KitNavSubMenuMode.Popover;
    private bool pendingPopoverDismiss;
    private double lastAdvanceTime = double.NaN;
    private string? lastSelectedAction;

    /// <summary>Creates a navigation bar animation state with the sub-row initially open.</summary>
    public KitNavBarState()
    {
    }

    /// <summary>Creates a navigation bar animation state with the specified initial sub-row visibility.</summary>
    public KitNavBarState(bool subRowOpen)
    {
        this.subRowOpen = subRowOpen;
        subRowProgress = subRowOpen ? 1f : 0f;
    }

    /// <summary>True while the user is actively dragging the selection pill horizontally along the bar.</summary>
    public bool IsDragging => dragMode == DragMode.Horizontal;

    /// <summary>True while the user is actively dragging the bar vertically to reveal or tuck its sub-row.</summary>
    public bool IsDraggingSubRow => dragMode == DragMode.Vertical;

    /// <summary>True when the second-level sub-row tray is expanded.</summary>
    public bool IsSubRowOpen => subRowOpen;

    /// <summary>Normalized sub-row visibility progress from 0 (tucked) to 1 (expanded).</summary>
    public float SubRowProgress => subRowProgress;

    /// <summary>True while the selection pill or sub-row tray is animating.</summary>
    public bool IsAnimating =>
        (dragMode != DragMode.Horizontal && hasGeometry &&
            (MathF.Abs(currentX - targetX) > 0.35f || MathF.Abs(currentWidth - targetWidth) > 0.35f)) ||
        (dragMode != DragMode.Vertical && MathF.Abs(subRowProgress - (subRowOpen ? 1f : 0f)) > 0.005f);

    /// <summary>The action of the item currently highlighted under the dragged pill, or null when not dragging.</summary>
    public string? HoveredAction { get; private set; }

    /// <summary>The action selected when a drag was released on the last <see cref="Update"/>, or null.</summary>
    public string? ActivatedAction { get; private set; }

    /// <summary>Opens the sub-row tray with a smooth slide-up animation.</summary>
    public void OpenSubRow() => subRowOpen = true;

    /// <summary>Tucks the sub-row tray away with a smooth slide-down animation.</summary>
    public void CloseSubRow() => subRowOpen = false;

    /// <summary>Toggles the sub-row tray open or closed.</summary>
    public void ToggleSubRow() => subRowOpen = !subRowOpen;

    /// <summary>
    /// Processes pointer input for the bottom navigation bar: horizontal drag scrubs &amp; drops onto a tab,
    /// vertical drag up/down reveals or tucks the sub-row tray, and tapping the grab handle or active tab
    /// toggles the sub-row. Returns true when a gesture or drop was handled.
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

                ArrangedElement? bar = FindElementById(frame, navBarId);
                ArrangedElement? popover = activeMode == KitNavSubMenuMode.Popover
                    ? FindElementById(frame, navBarId + "-sub-wrap")
                    : null;

                if (popover is not null && subRowOpen && Contains(popover.Bounds, input.X, input.Y))
                {
                    pendingPopoverDismiss = true;
                    return false;
                }

                if (bar is null || !Contains(bar.Bounds, input.X, input.Y))
                {
                    if (activeMode == KitNavSubMenuMode.Popover && subRowOpen)
                    {
                        subRowOpen = false;
                        return true;
                    }

                    return false;
                }

                CaptureGeometry(frame, bar, items);

                if (KitPointer.ActionAt(input) == navBarId + ":sub-toggle")
                {
                    ToggleSubRow();
                    return true;
                }

                // In Drawer mode, tapping a sub-item below the primary tabs should pass straight through to Activate.
                if (activeMode == KitNavSubMenuMode.Drawer &&
                    FindElementById(frame, navBarId + "-sub-wrap") is { } drawerSub &&
                    Contains(drawerSub.Bounds, input.X, input.Y))
                {
                    return false;
                }

                pointerDown = true;
                dragMode = DragMode.None;
                HoveredAction = null;
                dragStartX = input.X;
                dragStartY = input.Y;
                subDragStartProgress = subRowProgress;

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
                float dx = input.X - dragStartX;
                float dy = input.Y - dragStartY;
                if (dragMode == DragMode.None)
                {
                    if (MathF.Abs(dx) >= DragThreshold && MathF.Abs(dx) >= MathF.Abs(dy))
                    {
                        dragMode = DragMode.Horizontal;
                    }
                    else if (MathF.Abs(dy) >= DragThreshold && MathF.Abs(dy) > MathF.Abs(dx) && ActiveHasSubItems())
                    {
                        dragMode = DragMode.Vertical;
                    }
                    else
                    {
                        return false;
                    }
                }

                if (dragMode == DragMode.Horizontal)
                {
                    if (!hasGeometry || slots.Count == 0)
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

                if (dragMode == DragMode.Vertical)
                {
                    // Dragging upward (negative dy) reveals the sub-row; dragging downward tucks it away.
                    float deltaProgress = -dy / SubRowSpan;
                    subRowProgress = Math.Clamp(subDragStartProgress + deltaProgress, 0f, 1f);
                    return true;
                }

                return false;
            }

            case UiInputKind.PointerUp or UiInputKind.PointerCaptureLost when pendingPopoverDismiss:
            {
                pendingPopoverDismiss = false;
                subRowOpen = false;
                return false;
            }

            case UiInputKind.PointerUp or UiInputKind.PointerCaptureLost when pointerDown:
            {
                DragMode finishedMode = dragMode;
                pointerDown = false;
                dragMode = DragMode.None;

                if (finishedMode == DragMode.Horizontal)
                {
                    if (hasGeometry && slots.Count > 0)
                    {
                        float center = currentX + currentWidth * 0.5f;
                        int dropIndex = NearestSlotIndex(center);
                        currentIndex = dropIndex;
                        targetX = slots[dropIndex].LocalRect.X;
                        targetWidth = slots[dropIndex].LocalRect.Width;
                        ActivatedAction = slots[dropIndex].Action;
                        lastSelectedAction = ActivatedAction;
                        if (slots[dropIndex].HasSubItems)
                        {
                            subRowOpen = true;
                        }
                    }

                    HoveredAction = null;
                    return true;
                }

                if (finishedMode == DragMode.Vertical)
                {
                    subRowOpen = subRowProgress >= 0.45f;
                    return true;
                }

                // Normal tap on the already-active tab toggles its sub-row for tap-friendly ergonomics.
                if (hasGeometry && slots.Count > 0 && ActiveHasSubItems())
                {
                    float localX = input.X - barBounds.X;
                    int tappedIndex = NearestSlotIndex(localX);
                    if (tappedIndex == currentIndex &&
                        string.Equals(slots[tappedIndex].Action, lastSelectedAction, StringComparison.Ordinal))
                    {
                        ToggleSubRow();
                        return true;
                    }
                }

                HoveredAction = null;
                return false;
            }

            default:
                return false;
        }
    }

    /// <summary>Advances pill glide and sub-row tray animations. Returns true when the scene should redraw.</summary>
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
            if (dragMode != DragMode.Horizontal && hasGeometry)
            {
                currentX = targetX;
                currentWidth = targetWidth;
            }

            if (dragMode != DragMode.Vertical)
            {
                subRowProgress = subRowOpen ? 1f : 0f;
            }

            return false;
        }

        if (dragMode != DragMode.Horizontal && hasGeometry)
        {
            float t = 1f - MathF.Exp(-dt * 18f);
            currentX += (targetX - currentX) * t;
            currentWidth += (targetWidth - currentWidth) * t;
            if (MathF.Abs(currentX - targetX) <= 0.35f && MathF.Abs(currentWidth - targetWidth) <= 0.35f)
            {
                currentX = targetX;
                currentWidth = targetWidth;
            }
        }

        if (dragMode != DragMode.Vertical)
        {
            float targetSub = subRowOpen ? 1f : 0f;
            float tSub = 1f - MathF.Exp(-dt * 16f);
            subRowProgress += (targetSub - subRowProgress) * tSub;
            if (MathF.Abs(subRowProgress - targetSub) <= 0.005f)
            {
                subRowProgress = targetSub;
            }
        }

        return true;
    }

    internal void SyncSelection(IReadOnlyList<KitNavItem> items, string? selectedAction, KitNavSubMenuMode mode)
    {
        activeMode = mode;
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

        bool groupChanged = lastSelectedAction is not null &&
                            !string.Equals(lastSelectedAction, selectedAction, StringComparison.Ordinal);

        if (dragMode != DragMode.Horizontal && !string.Equals(lastSelectedAction, selectedAction, StringComparison.Ordinal))
        {
            lastSelectedAction = selectedAction;
            currentIndex = selectedIndex;
            if (groupChanged && items[selectedIndex].SubItems is { Count: > 0 })
            {
                subRowOpen = true;
            }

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
        DrawColor topEdge = theme.IsDark ? theme.HighlightEdge : edge with { A = MathF.Max(edge.A, 0.11f) };
        DrawColor bottomEdge = theme.IsDark ? edge : edge with { A = MathF.Min(1f, MathF.Max(edge.A * 1.45f, 0.16f)) };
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
                TopEdge: topEdge,
                BottomEdge: bottomEdge,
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
            TopEdge: topEdge,
            BottomEdge: bottomEdge,
            ShadowColor: shadow,
            ShadowBlur: blur,
            ShadowOffsetY: offsetY,
            Normalized: true);
    }

    private bool ActiveHasSubItems() =>
        hasGeometry && currentIndex >= 0 && currentIndex < slots.Count && slots[currentIndex].HasSubItems;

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
                slots.Add((items[i].Action, local, items[i].SubItems is { Count: > 0 }));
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

    private static ArrangedElement? FindElementById(ElementFrame frame, string id)
    {
        for (int i = frame.Elements.Count - 1; i >= 0; i--)
        {
            if (string.Equals(frame.Elements[i].Id, id, StringComparison.Ordinal))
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
/// Navigation bars for compact bottom tabs (capsule-styled, with optional animated/draggable pill and expandable
/// second-level sub-row) and medium/desktop side rails, with automatic <see cref="UiRole.TabList"/> and
/// <see cref="UiRole.Tab"/> semantics.
/// </summary>
public static class KitNavBar
{
    /// <summary>
    /// Describes a horizontal capsule-style bottom tab bar with optional animated/draggable pill and two-tier sub-menu.
    /// Wraps the Popover (press-to-open floating overlay above) and Drawer (drag-up bar revealing a second row beneath)
    /// sub-menu widgets via <paramref name="subMenuMode"/>.
    /// </summary>
    public static void BottomBar(
        UiBuilder ui,
        string id,
        IReadOnlyList<KitNavItem> items,
        string? selectedAction,
        KitTheme theme,
        KitPointer? pointer = null,
        KitNavBarState? state = null,
        string? selectedSubAction = null,
        KitNavSubMenuMode subMenuMode = KitNavSubMenuMode.Popover)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(theme);

        state?.SyncSelection(items, selectedAction, subMenuMode);
        string? highlightedAction = state?.IsDragging == true ? state.HoveredAction : selectedAction;
        IReadOnlyList<KitNavItem>? activeSubItems = FindSubItems(items, highlightedAction);

        if (activeSubItems is not { Count: > 0 })
        {
            DescribeCapsuleFrame(ui, id, items, highlightedAction, theme, pointer, state,
                headerMode: null,
                popoverSubItems: null,
                drawerSubItems: null,
                selectedSubAction: null,
                subProgress: 0f);
            return;
        }

        float subProgress = state is not null ? state.SubRowProgress : 1f;
        if (subMenuMode == KitNavSubMenuMode.Drawer)
        {
            DrawerBottomBar(ui, id, items, highlightedAction, activeSubItems, selectedSubAction, subProgress, theme, pointer, state);
        }
        else
        {
            PopoverBottomBar(ui, id, items, highlightedAction, activeSubItems, selectedSubAction, subProgress, theme, pointer, state);
        }
    }

    /// <summary>
    /// Describes a horizontal two-tier navigation bar for wide/landscape screens: primary group segments followed by
    /// a right-pointing chevron and the active group's <see cref="KitNavItem.SubItems"/> inline to the right
    /// (or stacked cleanly below when <paramref name="inlineSubMenu"/> is false).
    /// </summary>
    public static void TopBar(
        UiBuilder ui,
        string id,
        IReadOnlyList<KitNavItem> items,
        string? selectedAction,
        KitTheme theme,
        KitPointer? pointer = null,
        string? selectedSubAction = null,
        bool inlineSubMenu = true)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(theme);

        var primary = new KitSegment[items.Count];
        for (int i = 0; i < items.Count; i++)
        {
            primary[i] = new KitSegment(items[i].Label, items[i].Action);
        }

        IReadOnlyList<KitNavItem>? activeSubItems = FindSubItems(items, selectedAction);
        if (activeSubItems is not { Count: > 0 })
        {
            KitButtons.Segmented(ui, id + "-groups", primary, selectedAction, theme, pointer);
            return;
        }

        var subSegments = new KitSegment[activeSubItems.Count];
        for (int i = 0; i < activeSubItems.Count; i++)
        {
            subSegments[i] = new KitSegment(activeSubItems[i].Label, activeSubItems[i].Action);
        }

        if (inlineSubMenu)
        {
            using (ui.OpenElement(id, new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Row, Gap: 8)
                       {
                           Width = ElementSize.Fit,
                           AlignY = ElementAlign.Center,
                       },
                   }))
            {
                KitButtons.Segmented(ui, id + "-groups", primary, selectedAction, theme, pointer);
                KitText.Icon(ui, id + "-chevron", KitIcons.ChevronRight, theme.Muted, size: 14);
                KitButtons.Segmented(ui, id + "-sub", subSegments, selectedSubAction, theme, pointer);
            }

            return;
        }

        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column, Gap: 6)
                   {
                       Width = ElementSize.Fit,
                   },
               }))
        {
            KitButtons.Segmented(ui, id + "-groups", primary, selectedAction, theme, pointer);
            KitButtons.Segmented(ui, id + "-sub", subSegments, selectedSubAction, theme, pointer);
        }
    }

    private static IReadOnlyList<KitNavItem>? FindSubItems(IReadOnlyList<KitNavItem> items, string? action)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (string.Equals(items[i].Action, action, StringComparison.Ordinal))
            {
                return items[i].SubItems;
            }
        }

        return null;
    }

    private static void PopoverBottomBar(
        UiBuilder ui,
        string id,
        IReadOnlyList<KitNavItem> items,
        string? highlightedAction,
        IReadOnlyList<KitNavItem> activeSubItems,
        string? selectedSubAction,
        float subProgress,
        KitTheme theme,
        KitPointer? pointer,
        KitNavBarState? state)
    {
        DescribeCapsuleFrame(
            ui,
            id,
            items,
            highlightedAction,
            theme,
            pointer,
            state,
            headerMode: KitNavSubMenuMode.Popover,
            popoverSubItems: activeSubItems,
            drawerSubItems: null,
            selectedSubAction: selectedSubAction,
            subProgress: subProgress);
    }

    private static void DrawerBottomBar(
        UiBuilder ui,
        string id,
        IReadOnlyList<KitNavItem> items,
        string? highlightedAction,
        IReadOnlyList<KitNavItem> activeSubItems,
        string? selectedSubAction,
        float subProgress,
        KitTheme theme,
        KitPointer? pointer,
        KitNavBarState? state)
    {
        DescribeCapsuleFrame(
            ui,
            id,
            items,
            highlightedAction,
            theme,
            pointer,
            state,
            headerMode: KitNavSubMenuMode.Drawer,
            popoverSubItems: null,
            drawerSubItems: activeSubItems,
            selectedSubAction: selectedSubAction,
            subProgress: subProgress);
    }

    private static void DescribeCapsuleFrame(
        UiBuilder ui,
        string id,
        IReadOnlyList<KitNavItem> items,
        string? highlightedAction,
        KitTheme theme,
        KitPointer? pointer,
        KitNavBarState? state,
        KitNavSubMenuMode? headerMode,
        IReadOnlyList<KitNavItem>? popoverSubItems,
        IReadOnlyList<KitNavItem>? drawerSubItems,
        string? selectedSubAction,
        float subProgress)
    {
        float barRadius = theme.Radius + 10;
        float itemRadius = theme.Radius + 6;
        bool touch = pointer?.IsTouch == true;
        float itemHeight = MathF.Max(theme.ControlHeightFor(touch), 46);
        KitNavBarThumbAspect? thumbAspect = state?.CreateThumbAspect(items, itemRadius, theme);
        DrawColor edge = theme.SubtleBorder.A > 0 ? theme.SubtleBorder : theme.PanelBorder;

        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column, Gap: 0)
                   {
                       Width = ElementSize.Grow with { Shrink = true },
                   },
                   Background = new ElementBackground(theme.Chrome, barRadius),
                   Shadow = new ElementShadow(0, 6, 18, theme.Shadow),
                   Border = theme.HighlightEdge.A > 0
                       ? ElementBorder.FromBrush(KitButtons.CraftedBorderBrush(theme, edge), 1, barRadius)
                       : new ElementBorder(edge, 1, barRadius),
                   Semantics = new ElementSemantics(UiRole.TabList, "Navigation"),
               }))
        {
            if (popoverSubItems is { Count: > 0 } && subProgress > 0.04f)
            {
                var segments = BuildSubSegments(popoverSubItems);
                float segTrackRadius = (MathF.Max(theme.ControlHeightFor(touch) - 4, 28) + 6f) / 2f;
                float slideY = (1f - subProgress) * 14f;
                using (ui.OpenElement(id + "-sub-wrap", new ElementOptions
                       {
                           Layout = new ElementLayout(ElementDirection.Row)
                           {
                               Width = ElementSize.Fit,
                               AlignX = ElementAlign.Center,
                           },
                           Background = new ElementBackground(theme.Panel, segTrackRadius),
                           Floating = new ElementFloating(
                               FloatingAttach.Parent,
                               ElementAnchor.CenterBottom,
                               ElementAnchor.CenterTop,
                               OffsetX: 0f,
                               OffsetY: -8f + slideY,
                               ZIndex: 40),
                           Shadow = theme.Shadow.A > 0
                               ? new ElementShadow(0, 6, 18, theme.Shadow with { A = theme.Shadow.A * 0.65f * subProgress })
                               : null,
                       }))
                {
                    KitButtons.Segmented(ui, id + "-sub", segments, selectedSubAction, theme, pointer);
                }
            }

            if (headerMode == KitNavSubMenuMode.Popover)
            {
                bool open = state?.IsSubRowOpen ?? true;
                using (ui.OpenElement(id + "-handle-row", new ElementOptions
                       {
                           Layout = new ElementLayout(ElementDirection.Row)
                           {
                               Width = ElementSize.Grow,
                               Sides = new ElementPadding(0, 3, 0, 0),
                               AlignX = ElementAlign.Center,
                               AlignY = ElementAlign.Center,
                           },
                           Interaction = new ElementInteraction(id + ":sub-toggle"),
                           Semantics = new ElementSemantics(UiRole.Button, open ? "Hide sub-pages" : "Show sub-pages"),
                           Cursor = UiCursor.Pointer,
                       }))
                {
                    KitText.Icon(
                        ui,
                        "chevron",
                        open ? KitIcons.ChevronDown : KitIcons.ChevronUp,
                        open ? theme.Accent : theme.Muted,
                        size: 13);
                }
            }
            else if (headerMode == KitNavSubMenuMode.Drawer)
            {
                using (ui.OpenElement(id + "-handle-row", new ElementOptions
                       {
                           Layout = new ElementLayout(ElementDirection.Row)
                           {
                               Width = ElementSize.Grow,
                               Sides = new ElementPadding(0, 5, 0, 1),
                               AlignX = ElementAlign.Center,
                               AlignY = ElementAlign.Center,
                           },
                           Interaction = new ElementInteraction(id + ":sub-toggle"),
                           Semantics = new ElementSemantics(UiRole.Button,
                               state?.IsSubRowOpen == false ? "Show sub-pages" : "Hide sub-pages"),
                           Cursor = UiCursor.Pointer,
                       }))
                using (ui.OpenElement("handle", new ElementOptions
                       {
                           Layout = new ElementLayout { Width = ElementSize.Fixed(30), Height = ElementSize.Fixed(3.5f) },
                           Background = new ElementBackground(theme.Muted with { A = state?.IsDraggingSubRow == true ? 0.65f : 0.34f }, 1.75f),
                       }))
                {
                }
            }

            using (ui.OpenElement(id + "-items", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Row, Padding: 4, Gap: 4)
                       {
                           Width = ElementSize.Grow with { Shrink = true },
                       },
                       PaintAspects = thumbAspect is not null ? [thumbAspect] : [],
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

            if (drawerSubItems is { Count: > 0 } && subProgress > 0.04f)
            {
                var segments = BuildSubSegments(drawerSubItems);
                float segHeight = MathF.Max(theme.ControlHeightFor(touch) - 4, 28) + 6f;
                float fullDrawerHeight = segHeight + 16f;
                float currentHeight = MathF.Max(1f, MathF.Floor(fullDrawerHeight * subProgress));

                using (ui.OpenElement(id + "-sub-wrap", new ElementOptions
                       {
                           Layout = new ElementLayout(ElementDirection.Column, Gap: 6)
                           {
                               Width = ElementSize.Grow with { Shrink = true },
                               Height = ElementSize.Fixed(currentHeight),
                               Sides = new ElementPadding(8, 0, 8, 8),
                               AlignX = ElementAlign.Center,
                           },
                           Clip = new ElementClip(Horizontal: false, Vertical: true),
                       }))
                {
                    using (ui.OpenElement("divider", new ElementOptions
                           {
                               Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fixed(1) },
                               Background = new ElementBackground(edge with { A = edge.A * 0.65f }),
                           }))
                    {
                    }

                    KitButtons.Segmented(ui, id + "-sub", segments, selectedSubAction, theme, pointer);
                }
            }
        }
    }

    private static KitSegment[] BuildSubSegments(IReadOnlyList<KitNavItem> subItems)
    {
        var segments = new KitSegment[subItems.Count];
        for (int i = 0; i < subItems.Count; i++)
        {
            segments[i] = new KitSegment(subItems[i].Label, subItems[i].Action);
        }

        return segments;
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
