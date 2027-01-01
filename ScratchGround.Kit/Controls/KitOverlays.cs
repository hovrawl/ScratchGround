namespace ScratchGround.Kit;

/// <summary>The choice made in a <see cref="KitSelect"/> during the last input event.</summary>
/// <param name="SelectId">The id passed to <see cref="KitSelect.Describe"/>.</param>
/// <param name="Value">The <see cref="KitSelectOption.Value"/> of the chosen option.</param>
public readonly record struct KitSelectChoice(string SelectId, string Value);

/// <summary>
/// Coordinates a scene's transient overlays in one place: <see cref="KitSelect"/> menus and bottom sheets,
/// <see cref="KitPopups"/>, <see cref="KitSheet"/> open state, optional <see cref="KitPalette"/>,
/// <see cref="KitTooltips"/> and <see cref="KitNotices"/>.
/// </summary>
/// <remarks>
/// Pass every input event to <see cref="Update"/> before the scene's own pointer/key handling (it returns true when an
/// overlay handled or closed on the event), check <see cref="SelectedChoice"/> for <see cref="KitSelect"/> picks, and
/// call <see cref="Describe"/> once near the end of your scene's <c>Describe</c>.
/// </remarks>
public sealed class KitOverlays
{
    private const string SelectSheetId = "kit-select-sheet";
    private const string SelectScrollId = "kit-select-scroll";
    private const float PickDragSlop = 10f;

    private readonly Dictionary<string, SelectSpec> selects = new(StringComparer.Ordinal);
    private readonly KitSheetState selectSheet = new();
    private ScrollArea selectSheetScroll = new(ElementAddress.Root(SelectSheetId).Child("sheet-card").Child(SelectScrollId));
    private ScrollArea selectPopupScroll = new(ElementAddress.Root(KitPopups.CardId).Child(SelectScrollId));
    private DrawRect? selectSheetScrollBounds;
    private string? activeSelectId;
    private string? closingSelectId;
    private bool activeSelectIsSheet;
    private bool animationsDriven;
    private string? pendingPickSelectId;
    private int pendingPickOptionIndex = -1;
    private float pendingPickStartX;
    private float pendingPickStartY;
    private bool pendingPickCancelled;

    /// <summary>The popup controller used by <see cref="KitSelect"/> on wider viewports and by app menus.</summary>
    public KitPopups Popups { get; } = new();

    /// <summary>Optional tooltip controller managed alongside the other overlays.</summary>
    public KitTooltips? Tooltips { get; init; }

    /// <summary>Optional command palette managed alongside the other overlays.</summary>
    public KitPalette? Palette { get; init; }

    /// <summary>Optional toast notice queue managed alongside the other overlays.</summary>
    public KitNotices? Notices { get; init; }

    /// <summary>The id of the currently open <see cref="KitSheet"/>, or null when none is open.</summary>
    public string? OpenSheetId { get; private set; }

    /// <summary>The <see cref="KitSelect"/> choice picked on the last <see cref="Update"/>, or null.</summary>
    public KitSelectChoice? SelectedChoice { get; private set; }

    /// <summary>True when any modal or popup overlay (palette, sheet, popup or select) is open.</summary>
    public bool HasActiveOverlay =>
        (Palette?.IsOpen == true) || OpenSheetId is not null || activeSelectId is not null || Popups.OpenId is not null;

    /// <summary>True when any managed overlay (tooltips, notices, select scroll fling, or animated select sheet) needs animation frames.</summary>
    public bool NeedsFrames
    {
        get
        {
            animationsDriven = true;
            return (Tooltips?.IsWaiting == true) ||
                   (Notices?.NeedsFrames == true) ||
                   selectSheet.IsAnimating ||
                   selectSheetScroll.IsFlinging ||
                   selectPopupScroll.IsFlinging;
        }
    }

    /// <summary>True while the sheet with <paramref name="id"/> is open.</summary>
    public bool IsSheetOpen(string id) => string.Equals(OpenSheetId, id, StringComparison.Ordinal);

    /// <summary>True while the <see cref="KitSelect"/> with <paramref name="id"/> is open.</summary>
    public bool IsSelectOpen(string id) => string.Equals(activeSelectId, id, StringComparison.Ordinal);

    /// <summary>Opens the sheet with <paramref name="id"/>, closing any open popup or select.</summary>
    public void OpenSheet(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ClosePopups();
        OpenSheetId = id;
    }

    /// <summary>Opens the sheet with <paramref name="id"/>, or closes it if already open.</summary>
    public void ToggleSheet(string id)
    {
        if (IsSheetOpen(id))
        {
            CloseSheet();
        }
        else
        {
            OpenSheet(id);
        }
    }

    /// <summary>Closes the open sheet; returns true when one was open.</summary>
    public bool CloseSheet()
    {
        if (OpenSheetId is null)
        {
            return false;
        }

        OpenSheetId = null;
        return true;
    }

    /// <summary>Closes any open popup or select menu; returns true when one was open.</summary>
    public bool ClosePopups()
    {
        ClearPendingPick();
        bool closed = Popups.Close();
        if (activeSelectId is not null)
        {
            if (activeSelectIsSheet && animationsDriven)
            {
                closingSelectId = activeSelectId;
                selectSheet.Close();
            }
            else
            {
                selectSheet.Reset();
                closingSelectId = null;
            }

            activeSelectId = null;
            activeSelectIsSheet = false;
            selectSheetScrollBounds = null;
            closed = true;
        }

        return closed;
    }

    /// <summary>Closes every open overlay (popups, select, sheet and palette).</summary>
    public bool CloseAll()
    {
        bool closed = ClosePopups() | CloseSheet();
        if (Palette is { IsOpen: true })
        {
            Palette.Close();
            closed = true;
        }

        return closed;
    }

    /// <summary>
    /// Routes an input event through active overlays: palette, active <see cref="KitSelect"/>, open
    /// <see cref="KitSheet"/>, <see cref="Popups"/>, <see cref="Notices"/> and <see cref="Tooltips"/>.
    /// Returns true when an overlay consumed the event.
    /// </summary>
    public bool Update(in UiInputEvent input)
    {
        SelectedChoice = null;

        if (Palette is { IsOpen: true } && Palette.Update(input))
        {
            return true;
        }

        if (Tooltips is not null)
        {
            Tooltips.Update(input);
        }

        // Route sheet and scroll drag gestures first when a select bottom sheet is visible.
        if (activeSelectIsSheet)
        {
            if (input.PresentedFrame is { } sheetFrame)
            {
                MeasureSelectScroll(sheetFrame, isSheet: true);
            }

            bool touchInScrollableList =
                selectSheetScroll.CanScroll &&
                selectSheetScrollBounds is { } sb &&
                input.X >= sb.X && input.X <= sb.Right &&
                input.Y >= sb.Y && input.Y <= sb.Bottom;

            // When the touch is inside a scrollable list (or an active list scroll is in progress),
            // let the ScrollArea handle touch drag/fling first so dragging scrolls options instead of
            // dragging the sheet or selecting the touched row.
            if (selectSheetScroll.IsDragging || (touchInScrollableList && !selectSheet.IsDragging))
            {
                if (selectSheetScroll.HandleTouch(input) || selectSheetScroll.Wheel(input))
                {
                    ClearPendingPick();
                    return true;
                }
            }
            else
            {
                if (selectSheet.Update(input, SelectSheetId))
                {
                    ClearPendingPick();
                    if (selectSheet.Dismissed && activeSelectId is not null)
                    {
                        closingSelectId = activeSelectId;
                        activeSelectId = null;
                        activeSelectIsSheet = false;
                        selectSheetScrollBounds = null;
                        Popups.Close();
                    }

                    return true;
                }

                if (selectSheetScroll.HandleTouch(input) || selectSheetScroll.Wheel(input))
                {
                    ClearPendingPick();
                    return true;
                }
            }
        }
        else if (activeSelectId is not null)
        {
            if (input.PresentedFrame is { } popupFrame)
            {
                MeasureSelectScroll(popupFrame, isSheet: false);
            }

            if (selectPopupScroll.Wheel(input) || selectPopupScroll.HandleTouch(input))
            {
                ClearPendingPick();
                return true;
            }
        }

        // Track touch drag slop on a pending option tap so dragging on sheet contents never selects on release.
        if (pendingPickSelectId is not null)
        {
            if (input.Kind == UiInputKind.PointerMoved)
            {
                if (MathF.Abs(input.X - pendingPickStartX) >= PickDragSlop ||
                    MathF.Abs(input.Y - pendingPickStartY) >= PickDragSlop)
                {
                    pendingPickCancelled = true;
                }

                return true;
            }

            if (input.Kind == UiInputKind.PointerUp)
            {
                string pickId = pendingPickSelectId;
                int pickIndex = pendingPickOptionIndex;
                bool withinSlop = !pendingPickCancelled &&
                                  MathF.Abs(input.X - pendingPickStartX) < PickDragSlop &&
                                  MathF.Abs(input.Y - pendingPickStartY) < PickDragSlop;
                ClearPendingPick();

                if (withinSlop &&
                    string.Equals(pickId, activeSelectId, StringComparison.Ordinal) &&
                    selects.TryGetValue(pickId, out SelectSpec pendingSpec) &&
                    pickIndex >= 0 && pickIndex < pendingSpec.Options.Count &&
                    pendingSpec.Options[pickIndex].Enabled)
                {
                    SelectedChoice = new KitSelectChoice(pickId, pendingSpec.Options[pickIndex].Value);
                    ClosePopups();
                }

                return true;
            }

            if (input.Kind == UiInputKind.PointerCaptureLost)
            {
                ClearPendingPick();
                return true;
            }
        }

        if (input.Kind == UiInputKind.PointerDown && KitPointer.ActionAt(input) is { } action)
        {
            if (Notices is not null && Notices.TryHandle(action))
            {
                return true;
            }

            if (activeSelectId is { } openSelect &&
                TryParseSelectPick(action, openSelect, out int optionIndex))
            {
                if (input.PointerKind == UiPointerKind.Touch)
                {
                    // Defer touch selection to PointerUp so touching an option row to drag-scroll never
                    // immediately selects and closes the sheet on the initial contact point.
                    pendingPickSelectId = openSelect;
                    pendingPickOptionIndex = optionIndex;
                    pendingPickStartX = input.X;
                    pendingPickStartY = input.Y;
                    pendingPickCancelled = false;
                    return true;
                }

                if (selects.TryGetValue(openSelect, out SelectSpec spec) &&
                    optionIndex >= 0 && optionIndex < spec.Options.Count &&
                    spec.Options[optionIndex].Enabled)
                {
                    SelectedChoice = new KitSelectChoice(openSelect, spec.Options[optionIndex].Value);
                }

                ClosePopups();
                return true;
            }

            if (action == KitSelect.SheetCloseAction && activeSelectId is not null)
            {
                ClosePopups();
                return true;
            }

            // Tapping inside the sheet's own body or handle should never close it or pass through.
            if (activeSelectIsSheet &&
                (action == SelectSheetId + ":body" || action == SelectSheetId + ":handle"))
            {
                return true;
            }

            if (action.StartsWith(KitSelect.TriggerPrefix, StringComparison.Ordinal))
            {
                string selectId = action[KitSelect.TriggerPrefix.Length..];
                if (string.Equals(activeSelectId, selectId, StringComparison.Ordinal))
                {
                    ClosePopups();
                }
                else
                {
                    activeSelectId = selectId;
                    closingSelectId = null;
                    selectSheetScroll.Model.ScrollTo(0);
                    selectPopupScroll.Model.ScrollTo(0);
                    bool isTouchSheet = input.PointerKind == UiPointerKind.Touch &&
                                        input.PresentedFrame is { } frame &&
                                        frame.Viewport.Width < KitSheet.CompactThreshold;
                    activeSelectIsSheet = isTouchSheet;
                    if (isTouchSheet)
                    {
                        Popups.Close();
                        if (animationsDriven)
                        {
                            selectSheet.Open(allowExpand: true);
                        }
                        else
                        {
                            selectSheet.OpenImmediate(allowExpand: true);
                        }
                    }
                    else
                    {
                        selectSheet.Reset();
                        Popups.Open(KitSelect.PopupPrefix + selectId, input);
                    }
                }

                return true;
            }

            if (OpenSheetId is not null && action == KitSheet.DefaultCloseAction)
            {
                CloseSheet();
                return true;
            }
        }

        if (activeSelectId is not null)
        {
            if (input.Kind == UiInputKind.KeyDown && input.Key == UiKey.Escape)
            {
                ClosePopups();
                return true;
            }

            if (activeSelectIsSheet)
            {
                // Keep taps inside the bottom sheet from falling through to the underlying scene or
                // being misclassified as outside-popup clicks by KitPopups.
                return input.Kind is UiInputKind.PointerDown or UiInputKind.PointerUp;
            }

            if (Popups.Update(input))
            {
                activeSelectId = null;
                return true;
            }
        }
        else if (Popups.Update(input))
        {
            return true;
        }

        if (OpenSheetId is not null &&
            ((input.Kind == UiInputKind.KeyDown && input.Key == UiKey.Escape) || input.Kind == UiInputKind.FocusLost))
        {
            CloseSheet();
            return true;
        }

        return false;
    }

    /// <summary>Advances managed timers and sheet animations. Returns true when the scene should describe again.</summary>
    public bool Advance(double now)
    {
        animationsDriven = true;
        bool changed = false;
        if (Tooltips is not null)
        {
            changed |= Tooltips.Advance(now);
        }

        if (Notices is not null)
        {
            changed |= Notices.Advance(now);
        }

        if (selectSheet.IsVisible || selectSheet.IsAnimating)
        {
            changed |= selectSheet.Advance(now);
            if (!selectSheet.IsVisible)
            {
                closingSelectId = null;
            }
        }

        changed |= selectSheetScroll.Advance(now);
        changed |= selectPopupScroll.Advance(now);

        return changed;
    }

    /// <summary>Describes active overlays (open <see cref="KitSelect"/> popup/sheet, palette, tooltips and notices).</summary>
    /// <param name="ui">The builder to describe into, near the end of the scene.</param>
    /// <param name="theme">The active theme.</param>
    /// <param name="pointer">Optional pointer state for hover/press layers and touch sizing.</param>
    /// <param name="tooltipFor">Optional tooltip resolver when <see cref="Tooltips"/> is configured.</param>
    /// <param name="noticeInset">Vertical inset for notices, in DIPs.</param>
    public void Describe(
        UiBuilder ui,
        KitTheme theme,
        KitPointer? pointer = null,
        Func<string, string?>? tooltipFor = null,
        float noticeInset = 12)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(theme);

        string? shownSelectId = activeSelectId ?? (selectSheet.IsVisible ? closingSelectId : null);
        if (shownSelectId is not null && selects.TryGetValue(shownSelectId, out SelectSpec spec))
        {
            DescribeSelectOverlay(ui, shownSelectId, spec, theme, pointer, isClosing: activeSelectId is null);
        }

        Palette?.Describe(ui, theme, pointer);

        if (Tooltips is not null && tooltipFor is not null)
        {
            Tooltips.Describe(ui, theme, tooltipFor);
        }

        if (Notices is not null)
        {
            float width = ui.Viewport.IsKnown ? ui.Viewport.Width : 1024;
            Notices.Describe(ui, theme, width, inset: noticeInset);
        }
    }

    internal void RegisterSelect(
        string selectId,
        string title,
        string? selectedValue,
        IReadOnlyList<KitSelectOption> options,
        float width)
    {
        selects[selectId] = new SelectSpec(title, selectedValue, options, width);
    }

    /// <summary>Updates internal scroll bounds for open <see cref="KitSelect"/> lists from the arranged frame.</summary>
    public void Measure(ElementFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (activeSelectIsSheet)
        {
            MeasureSelectScroll(frame, isSheet: true);
        }
        else if (activeSelectId is not null)
        {
            MeasureSelectScroll(frame, isSheet: false);
        }
    }

    private void ClearPendingPick()
    {
        pendingPickSelectId = null;
        pendingPickOptionIndex = -1;
        pendingPickCancelled = false;
    }

    private void MeasureSelectScroll(ElementFrame frame, bool isSheet)
    {
        string containerId = isSheet ? SelectSheetId : KitPopups.CardId;
        ArrangedElement? scrollEl = null;
        for (int i = frame.Elements.Count - 1; i >= 0; i--)
        {
            ArrangedElement candidate = frame.Elements[i];
            if (string.Equals(candidate.Id, SelectScrollId, StringComparison.Ordinal) &&
                candidate.Path.Contains(containerId, StringComparison.Ordinal))
            {
                scrollEl = candidate;
                break;
            }
        }

        if (isSheet)
        {
            selectSheetScrollBounds = scrollEl?.Bounds;
        }

        if (scrollEl is null)
        {
            return;
        }

        ScrollArea area = isSheet ? selectSheetScroll : selectPopupScroll;
        ElementAddress resolved = ElementAddressFromPath(scrollEl.Path);
        if (!area.Viewport.Equals(resolved))
        {
            float savedOffset = area.Offset;
            area = new ScrollArea(resolved);
            area.Model.ScrollTo(savedOffset);
            if (isSheet)
            {
                selectSheetScroll = area;
            }
            else
            {
                selectPopupScroll = area;
            }
        }

        area.Measure(frame);
    }

    private static ElementAddress ElementAddressFromPath(string path)
    {
        string[] parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        ElementAddress? address = null;
        for (int i = 0; i < parts.Length; i++)
        {
            string segment = parts[i];
            int colon = segment.IndexOf(':');
            string id = colon >= 0 ? segment[(colon + 1)..] : segment;
            address = address is null ? ElementAddress.Root(id) : address.Child(id);
        }

        return address ?? ElementAddress.Root(SelectScrollId);
    }

    private void DescribeSelectOverlay(UiBuilder ui, string selectId, SelectSpec spec, KitTheme theme, KitPointer? pointer, bool isClosing)
    {
        bool useBottomSheet = isClosing || activeSelectIsSheet ||
            (ui.Viewport.IsKnown && ui.Viewport.Width < KitSheet.CompactThreshold && pointer?.IsTouch == true);
        float viewHeight = ui.Viewport.IsKnown ? ui.Viewport.Height : 800f;

        if (useBottomSheet)
        {
            if (!isClosing)
            {
                activeSelectIsSheet = true;
                if (!selectSheet.IsOpen)
                {
                    if (animationsDriven)
                    {
                        selectSheet.Open(allowExpand: true);
                    }
                    else
                    {
                        selectSheet.OpenImmediate(allowExpand: true);
                    }
                }
            }

            float rowHeight = theme.ControlHeightFor(pointer?.IsTouch == true) + 12f;
            float estimatedTotal = spec.Options.Count * (rowHeight + 4f);
            float baseMaxHeight = MathF.Max(220f, viewHeight * 0.48f);
            float expandedMaxHeight = MathF.Max(baseMaxHeight, viewHeight * 0.76f);
            float maxListHeight = baseMaxHeight + (expandedMaxHeight - baseMaxHeight) * selectSheet.ExpandProgress;
            bool scrollable = estimatedTotal > maxListHeight;

            using (KitSheet.Open(ui, theme, spec.Title, KitSheetSide.Bottom, closeAction: KitSelect.SheetCloseAction,
                       pointer: pointer, id: SelectSheetId, state: selectSheet))
            {
                if (scrollable)
                {
                    using (ui.OpenElement(SelectScrollId, new ElementOptions
                           {
                               Layout = new ElementLayout(ElementDirection.Column, Gap: 4)
                               {
                                   Width = ElementSize.Grow,
                                   Height = ElementSize.Fixed(MathF.Floor(maxListHeight)),
                               },
                               Clip = selectSheetScroll.Clip(horizontal: false),
                           }))
                    {
                        DescribeSelectSheetRows(ui, selectId, spec, theme, pointer);
                    }
                }
                else
                {
                    DescribeSelectSheetRows(ui, selectId, spec, theme, pointer);
                }
            }

            return;
        }

        float itemHeight = theme.ControlHeightFor(pointer?.IsTouch == true);
        float popupTotal = spec.Options.Count * (itemHeight + 2f) + 8f;
        float maxPopupHeight = MathF.Min(360f, MathF.Max(180f, viewHeight * 0.55f));
        if (popupTotal > maxPopupHeight)
        {
            using (Popups.OpenCard(ui, theme, spec.Width))
            using (ui.OpenElement(SelectScrollId, new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Column, Gap: 2)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Fixed(MathF.Floor(maxPopupHeight)),
                       },
                       Clip = selectPopupScroll.Clip(horizontal: false),
                   }))
            {
                for (int i = 0; i < spec.Options.Count; i++)
                {
                    KitSelectOption option = spec.Options[i];
                    bool selected = string.Equals(option.Value, spec.SelectedValue, StringComparison.Ordinal);
                    string pickAction = KitSelect.PickAction(selectId, i);
                    KitListRow.Describe(ui, "opt-" + i, option.Label, null, pickAction, theme, pointer,
                        icon: option.Icon, selected: selected, enabled: option.Enabled, showCheck: selected);
                }
            }

            return;
        }

        var items = new KitMenuItem[spec.Options.Count];
        for (int i = 0; i < spec.Options.Count; i++)
        {
            KitSelectOption option = spec.Options[i];
            items[i] = new KitMenuItem(option.Label, KitSelect.PickAction(selectId, i))
            {
                Icon = option.Icon,
                Checked = string.Equals(option.Value, spec.SelectedValue, StringComparison.Ordinal),
                Enabled = option.Enabled,
            };
        }

        Popups.DescribeMenu(ui, theme, items, pointer, spec.Width);
    }

    private static void DescribeSelectSheetRows(UiBuilder ui, string selectId, SelectSpec spec, KitTheme theme, KitPointer? pointer)
    {
        for (int i = 0; i < spec.Options.Count; i++)
        {
            KitSelectOption option = spec.Options[i];
            bool selected = string.Equals(option.Value, spec.SelectedValue, StringComparison.Ordinal);
            string pickAction = KitSelect.PickAction(selectId, i);
            KitListRow.Describe(ui, "opt-" + i, option.Label, option.Detail, pickAction, theme, pointer,
                icon: option.Icon, selected: selected, enabled: option.Enabled, showCheck: selected);
        }
    }

    private static bool TryParseSelectPick(string action, string selectId, out int index)
    {
        string prefix = KitSelect.PickPrefix(selectId);
        if (action.StartsWith(prefix, StringComparison.Ordinal) &&
            int.TryParse(action.AsSpan(prefix.Length), out index))
        {
            return true;
        }

        index = -1;
        return false;
    }

    private readonly record struct SelectSpec(
        string Title,
        string? SelectedValue,
        IReadOnlyList<KitSelectOption> Options,
        float Width);
}
