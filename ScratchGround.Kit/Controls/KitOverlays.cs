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
    private readonly Dictionary<string, SelectSpec> selects = new(StringComparer.Ordinal);
    private string? activeSelectId;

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

    /// <summary>True when any managed overlay (tooltips or notices) needs animation frames.</summary>
    public bool NeedsFrames => (Tooltips?.IsWaiting == true) || (Notices?.NeedsFrames == true);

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
        bool closed = Popups.Close();
        if (activeSelectId is not null)
        {
            activeSelectId = null;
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

        if (input.Kind == UiInputKind.PointerDown && KitPointer.ActionAt(input) is { } action)
        {
            if (Notices is not null && Notices.TryHandle(action))
            {
                return true;
            }

            if (activeSelectId is { } openSelect &&
                TryParseSelectPick(action, openSelect, out int optionIndex))
            {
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
                    Popups.Open(KitSelect.PopupPrefix + selectId, input);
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

    /// <summary>Advances managed timers (tooltips and notices). Returns true when the scene should describe again.</summary>
    public bool Advance(double now)
    {
        bool changed = false;
        if (Tooltips is not null)
        {
            changed |= Tooltips.Advance(now);
        }

        if (Notices is not null)
        {
            changed |= Notices.Advance(now);
        }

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

        if (activeSelectId is { } selectId && selects.TryGetValue(selectId, out SelectSpec spec))
        {
            DescribeSelectOverlay(ui, selectId, spec, theme, pointer);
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

    private void DescribeSelectOverlay(UiBuilder ui, string selectId, SelectSpec spec, KitTheme theme, KitPointer? pointer)
    {
        bool useBottomSheet = ui.Viewport.IsKnown && ui.Viewport.Width < KitSheet.CompactThreshold && pointer?.IsTouch == true;
        if (useBottomSheet)
        {
            using (KitSheet.Open(ui, theme, spec.Title, KitSheetSide.Bottom, closeAction: KitSelect.SheetCloseAction,
                       pointer: pointer, id: "kit-select-sheet"))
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
