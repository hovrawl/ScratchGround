using ScratchGround.Emoter.Data;
using ScratchGround.Emoter.Search;
using ScratchGround.Emoter.Storage;
using ScratchGround.Emoter.Windows;

namespace ScratchGround.Emoter.Ui;

internal enum EmoterViewMode
{
    Picker,
    Settings
}

internal enum EmoterSettingId
{
    KeepOpen,
    Theme,
    OpenOnStartup,
    Keybind
}

internal readonly record struct EmoterSettingDescriptor(
    EmoterSettingId Id,
    string Title,
    string Subtitle,
    bool IsImplemented);

internal enum EmoterCommandKind
{
    None,
    Insert,
    Copy,
    Dismiss
}

internal readonly record struct EmoterCommand(EmoterCommandKind Kind, string? Glyph = null)
{
    public static EmoterCommand None => default;
    public static EmoterCommand Dismiss => new(EmoterCommandKind.Dismiss);
    public static EmoterCommand Insert(string glyph) => new(EmoterCommandKind.Insert, glyph);
    public static EmoterCommand Copy(string glyph) => new(EmoterCommandKind.Copy, glyph);
}

internal sealed class EmoterScene
{
    public const float CardWidth = 360;
    public const float CardHeight = 344;
    public const float ShadowMargin = 32;
    public const float WindowWidth = CardWidth + ShadowMargin * 2;
    public const float WindowHeight = CardHeight + ShadowMargin * 2;
    public const int GridColumns = 8;
    public const int VisibleGridRows = 6;
    public const int VisibleSettingsRows = 3;

    private const float CardCornerRadius = 12;
    private const float RootPadding = 12;
    private const float RootGap = 8;
    private const float SearchHeight = 34;
    private const float SectionHeaderHeight = 16;
    private const float CellWidth = 39;
    private const float CellHeight = 36;
    private const float CellGap = 2;
    private const float CellPitchX = CellWidth + CellGap;
    private const float RowPitch = CellHeight + CellGap;
    private const float GridHeight = VisibleGridRows * CellHeight + (VisibleGridRows - 1) * CellGap;
    private const float SettingRowHeight = 70;
    private const float SettingRowGap = 8;
    private const float SettingRowPitch = SettingRowHeight + SettingRowGap;
    private const float ScrollbarWidth = 6;
    private const float ScrollbarHitMargin = 4;
    private const float ScrollbarDragThreshold = 2;
    private const float FooterHeight = 20;
    public const double TooltipDelaySeconds = 0.40;
    private const float TooltipHeight = 24;
    private const float TooltipPaddingX = 8;
    private const float TooltipCornerRadius = 6;
    private const float TooltipGap = 6;

    private const string CardElementId = "emoter-card";
    private const string GridRowsElementId = "grid-rows";
    private const string SettingsListElementId = "settings-list";
    private const string ScrollbarTrackElementId = "scrollbar-track";
    private const string ScrollbarThumbElementId = "scrollbar-thumb";
    private const string SearchElementId = "search-input";
    private const string EmojiActionPrefix = "emoji:";
    public const string ToggleSettingsAction = "toggle-settings";
    public const string KeepOpenSettingAction = "setting:keep-open";
    public const string ThemeSystemAction = "setting:theme:system";
    public const string ThemeLightAction = "setting:theme:light";
    public const string ThemeDarkAction = "setting:theme:dark";

    private static readonly EmoterSettingDescriptor[] SettingDescriptors =
    [
        new(EmoterSettingId.KeepOpen, "Keep open", "Stay open after inserting an emoji", IsImplemented: true),
        new(EmoterSettingId.Theme, "Theme", "System follows Windows light or dark mode", IsImplemented: true),
        new(EmoterSettingId.OpenOnStartup, "Open on startup", "Launch in the system tray at sign-in", IsImplemented: false),
        new(EmoterSettingId.Keybind, "Keybind", "Global summon shortcut (Win+. / Win+;)", IsImplemented: false)
    ];

    private static readonly (float Spread, float OffsetY, float Alpha)[] ShadowLayers = CreateShadowLayers();

    private static readonly TextStyle SearchStyle = new("Segoe UI", 14);
    private static readonly TextStyle SectionStyle = new("Segoe UI", 11, 600);
    private static readonly TextStyle EmojiStyle = new("Segoe UI Emoji", 20);
    private static readonly TextStyle FooterNameStyle = new("Segoe UI", 12, 600);
    private static readonly TextStyle FooterHintStyle = new("Segoe UI", 11);
    private static readonly TextStyle TooltipStyle = new("Segoe UI", 11, 600);
    private static readonly TextStyle EmptyStateStyle = new("Segoe UI", 13);
    private static readonly TextStyle SettingsHeaderStyle = new("Segoe UI", 16, 600);
    private static readonly TextStyle SettingTitleStyle = new("Segoe UI", 13, 600);
    private static readonly TextStyle SettingSubtitleStyle = new("Segoe UI", 11);
    private static readonly TextStyle ControlLabelStyle = new("Segoe UI", 11, 600);

    private readonly EmojiCatalog catalog;
    private readonly RecentEmojiStore recents;
    private readonly EmoterSettingsStore settings;
    private readonly Func<bool> isSystemLightTheme;
    private readonly ITextClipboard clipboard;
    private readonly EmojiGridViewport viewport = new(GridColumns, VisibleGridRows);
    private readonly EmojiGridViewport settingsViewport = new(1, VisibleSettingsRows);
    private readonly SelectionHighlightSpring highlightSpring = new();
    private EmoterTheme theme;
    private EmoterViewMode viewMode = EmoterViewMode.Picker;
    private TextEditor searchEditor;
    private ITextEditorLayout? editorLayout;
    private List<EmojiMatch> matches = [];
    private int selectedIndex;
    private int hoveredIndex = -1;
    private int lastPointerClientX = int.MinValue;
    private int lastPointerClientY = int.MinValue;
    private string? hoveredAction;
    private double hoverElapsedSeconds;
    private bool tooltipVisible;
    private bool scrollbarHovered;
    private bool isDraggingScrollbar;
    private bool scrollbarDragDirect;
    private float scrollbarDragStartY;
    private float scrollbarDragGrabOffset;
    private DrawRect scrollbarTrackBounds;
    private bool caretVisible = true;
    private string? statusNotice;
    private EmoterCommand pendingCommand;
    private GridWindow lastWindow;
    private GridWindow lastSettingsWindow;

    private bool HasPendingTooltipDelay =>
        viewMode == EmoterViewMode.Picker &&
        hoveredIndex >= 0 && hoveredIndex < matches.Count && !tooltipVisible && !isDraggingScrollbar;

    public bool HasActiveAnimations =>
        viewMode == EmoterViewMode.Settings
            ? settingsViewport.IsAnimating
            : viewport.IsAnimating || highlightSpring.IsAnimating || HasPendingTooltipDelay;

    public bool IsDraggingScrollbar => isDraggingScrollbar;

    public bool IsTooltipVisible => tooltipVisible;

    public string? TooltipText =>
        viewMode == EmoterViewMode.Picker && tooltipVisible && hoveredIndex >= 0 && hoveredIndex < matches.Count
            ? matches[hoveredIndex].Entry.Name
            : null;

    public SelectionHighlightSpring HighlightSpring => highlightSpring;

    public EmoterViewMode ViewMode => viewMode;

    public EmoterTheme ActiveTheme => theme;

    public EmoterSettingsStore Settings => settings;

    public EmojiGridViewport SettingsViewport => settingsViewport;

    public int SettingsItemCount => SettingDescriptors.Length;

    public bool AdvanceAnimations(double deltaSeconds)
    {
        if (viewMode == EmoterViewMode.Settings)
        {
            return settingsViewport.Advance(deltaSeconds, SettingDescriptors.Length);
        }

        bool changed = viewport.Advance(deltaSeconds, matches.Count);
        if (highlightSpring.Advance(deltaSeconds))
        {
            changed = true;
        }

        if (HasPendingTooltipDelay)
        {
            hoverElapsedSeconds += Math.Clamp(deltaSeconds, 0.0, 0.05);
            if (hoverElapsedSeconds >= TooltipDelaySeconds)
            {
                tooltipVisible = true;
                changed = true;
            }
        }

        return changed;
    }

    public EmoterScene(
        EmojiCatalog? catalog = null,
        RecentEmojiStore? recents = null,
        ITextClipboard? clipboard = null,
        EmoterSettingsStore? settings = null,
        Func<bool>? isSystemLightTheme = null)
    {
        this.catalog = catalog ?? EmojiCatalog.Default;
        this.recents = recents ?? new RecentEmojiStore();
        this.clipboard = clipboard ?? new WindowsTextClipboard();
        this.settings = settings ?? new EmoterSettingsStore();
        this.isSystemLightTheme = isSystemLightTheme ?? WindowsThemeDetector.IsSystemLightTheme;
        theme = ResolveTheme();
        searchEditor = CreateSearchEditor();
        RefreshMatches();
    }

    public bool HasFocusedTextEditor => viewMode == EmoterViewMode.Picker && searchEditor.Focused;

    public string Query => searchEditor.Text;

    public IReadOnlyList<EmojiMatch> Matches => matches;

    public int SelectedIndex => selectedIndex;

    public EmojiEntry? SelectedEntry =>
        selectedIndex >= 0 && selectedIndex < matches.Count ? matches[selectedIndex].Entry : null;

    public EmojiGridViewport Viewport => viewport;

    public string? StatusNotice => statusNotice;

    public EmoterCommand TakePendingCommand()
    {
        EmoterCommand command = pendingCommand;
        pendingCommand = EmoterCommand.None;
        return command;
    }

    public void ResetForSummon(EmoterViewMode initialView = EmoterViewMode.Picker)
    {
        RefreshTheme();
        viewMode = initialView;
        searchEditor = CreateSearchEditor();
        searchEditor.SetFocused(initialView == EmoterViewMode.Picker);
        if (editorLayout is not null)
        {
            searchEditor.SetBounds(DefaultSearchBounds(), editorLayout);
        }

        caretVisible = true;
        statusNotice = null;
        pendingCommand = EmoterCommand.None;
        ClearHoverAndTooltip();
        ResetPointerTracking();
        hoveredAction = null;
        scrollbarHovered = false;
        isDraggingScrollbar = false;
        scrollbarDragDirect = false;
        selectedIndex = 0;
        viewport.Reset();
        settingsViewport.Reset();
        RefreshMatches();
        SyncHighlightTarget(animate: false);
    }

    public void SetViewMode(EmoterViewMode mode)
    {
        if (viewMode == mode)
        {
            return;
        }

        viewMode = mode;
        ClearHoverAndTooltip();
        ResetPointerTracking();
        hoveredAction = null;
        scrollbarHovered = false;
        isDraggingScrollbar = false;
        scrollbarDragDirect = false;
        if (mode == EmoterViewMode.Settings)
        {
            searchEditor.SetFocused(false);
            searchEditor.ClearInteraction();
            settingsViewport.Reset();
        }
        else
        {
            searchEditor.SetFocused(true);
            caretVisible = true;
            SyncHighlightTarget(animate: false);
        }
    }

    public void RefreshTheme()
    {
        EmoterTheme resolved = ResolveTheme();
        if (ReferenceEquals(resolved, theme))
        {
            return;
        }

        theme = resolved;
        if (searchEditor is not null)
        {
            string currentText = searchEditor.Text;
            bool wasFocused = searchEditor.Focused;
            searchEditor = CreateSearchEditor(currentText);
            searchEditor.SetFocused(wasFocused);
            if (editorLayout is not null)
            {
                searchEditor.SetBounds(DefaultSearchBounds(), editorLayout);
            }
        }
    }

    public void OnEmojiInsertedWhileOpen(string insertedGlyph, string? notice = null)
    {
        statusNotice = string.IsNullOrWhiteSpace(notice) ? null : notice;
        ClearHoverAndTooltip();
        ResetPointerTracking();
        RefreshMatches();

        int newIndex = FindMatchIndex(insertedGlyph);
        if (newIndex >= 0)
        {
            selectedIndex = newIndex;
            viewport.EnsureIndexVisible(selectedIndex, matches.Count);
            SyncHighlightTarget(animate: true);
        }
    }

    public void OnDismissed()
    {
        searchEditor.SetFocused(false);
        searchEditor.ClearInteraction();
        ClearHoverAndTooltip();
        ResetPointerTracking();
        hoveredAction = null;
        scrollbarHovered = false;
        isDraggingScrollbar = false;
        scrollbarDragDirect = false;
        pendingCommand = EmoterCommand.None;
    }

    public void SetStatusNotice(string? message)
    {
        statusNotice = string.IsNullOrWhiteSpace(message) ? null : message;
    }

    public void SetEditorLayout(ITextEditorLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        editorLayout = layout;
    }

    public IReadOnlyList<ElementDescription> Describe(ITextEditorLayout? layout = null)
    {
        UiBuilder ui = new();
        Describe(ui, layout);
        return ui.Complete();
    }

    public void Describe(UiBuilder ui, ITextEditorLayout? layout = null)
    {
        if (layout is not null)
        {
            editorLayout = layout;
        }

        GridWindow window = viewport.ComputeWindow(matches.Count);
        lastWindow = window;
        GridWindow settingsWindow = settingsViewport.ComputeWindow(SettingDescriptors.Length);
        lastSettingsWindow = settingsWindow;

        using (ui.OpenElement("emoter-root", new()
               {
                   Layout = new(ElementDirection.Column, Padding: ShadowMargin)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow
                   }
               }))
        {
            using (ui.OpenElement(CardElementId, new()
                   {
                       Layout = new(ElementDirection.Column, Padding: RootPadding, Gap: RootGap)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Grow
                       },
                       Background = new(theme.SurfaceColor, CardCornerRadius),
                       Border = new(theme.SurfaceBorderColor, 1, CardCornerRadius)
                   }))
            {
                if (viewMode == EmoterViewMode.Settings)
                {
                    DescribeSettingsHeader(ui);
                    DescribeSettingsSectionHeader(ui);
                    DescribeSettingsArea(ui, settingsWindow);
                }
                else
                {
                    DescribeSearchInput(ui);
                    DescribeSectionHeader(ui);
                    DescribeGridArea(ui, window);
                }

                DescribeFooter(ui);
            }
        }
    }

    public ElementFrame PresentFrame(ElementFrame arrangedFrame)
    {
        ArgumentNullException.ThrowIfNull(arrangedFrame);
        if (viewMode == EmoterViewMode.Picker)
        {
            SyncSearchBounds(arrangedFrame);
        }

        if (!TryFindElement(arrangedFrame, CardElementId, out ArrangedElement? card) || card is null)
        {
            return arrangedFrame;
        }

        bool hasSources = arrangedFrame.CommandSources.Count == arrangedFrame.Commands.Count;
        bool isSettings = viewMode == EmoterViewMode.Settings;
        float scrollOffsetY = isSettings
            ? (lastSettingsWindow.SubRowFraction > 0f ? -lastSettingsWindow.SubRowFraction * SettingRowPitch : 0f)
            : (lastWindow.SubRowFraction > 0f ? -lastWindow.SubRowFraction * RowPitch : 0f);
        bool hasHighlight = !isSettings && matches.Count > 0 && selectedIndex >= 0 && highlightSpring.HasTarget;
        bool needScrollPass = hasSources && (scrollOffsetY != 0f || hasHighlight);
        string scrollContainerId = isSettings ? SettingsListElementId : GridRowsElementId;
        ArrangedElement? scrollContainer = needScrollPass &&
            TryFindElement(arrangedFrame, scrollContainerId, out ArrangedElement? foundContainer)
                ? foundContainer
                : null;
        string? scrollContainerPath = scrollContainer?.Path;
        DrawRect scrollBounds = scrollContainer?.Bounds ?? default;

        int shadowCount = ShadowLayers.Length;
        int extraCapacity = shadowCount + (scrollContainer is not null ? 4 : 0) + (TooltipText is not null ? 4 : 0);
        List<DrawCommand> commands = new(arrangedFrame.Commands.Count + extraCapacity);
        List<DrawCommandSource>? sources = hasSources
            ? new List<DrawCommandSource>(arrangedFrame.CommandSources.Count + extraCapacity)
            : null;

        DrawRect cardBounds = card.Bounds;
        for (int i = 0; i < shadowCount; i++)
        {
            (float spread, float offsetY, float alpha) = ShadowLayers[i];
            DrawRect shadowRect = new(
                cardBounds.X - spread,
                cardBounds.Y - spread + offsetY,
                cardBounds.Width + spread * 2f,
                cardBounds.Height + spread * 2f);
            commands.Add(new RoundedRectangleCommand(
                shadowRect,
                CardCornerRadius + spread * 0.75f,
                new DrawColor(0f, 0f, 0f, alpha * theme.ShadowAlphaScale)));
            sources?.Add(new DrawCommandSource(card.Path));
        }

        IReadOnlyList<ArrangedElement> presentedElements = arrangedFrame.Elements;

        if (scrollContainerPath is null)
        {
            commands.AddRange(arrangedFrame.Commands);
            sources?.AddRange(arrangedFrame.CommandSources);
        }
        else
        {
            bool clipOpen = false;
            bool highlightEmitted = false;
            DrawCommandSource containerSource = new(scrollContainerPath);

            for (int i = 0; i < arrangedFrame.Commands.Count; i++)
            {
                DrawCommand command = arrangedFrame.Commands[i];
                DrawCommandSource source = arrangedFrame.CommandSources[i];
                bool inContainer = IsDescendantPath(source.ElementPath, scrollContainerPath);

                if (inContainer && !clipOpen)
                {
                    commands.Add(new PushClipCommand(scrollBounds));
                    sources!.Add(containerSource);
                    clipOpen = true;

                    if (hasHighlight && !highlightEmitted)
                    {
                        EmitHighlightCommands(commands, sources!, containerSource, scrollBounds);
                        highlightEmitted = true;
                    }
                }
                else if (!inContainer && clipOpen)
                {
                    commands.Add(new PopClipCommand());
                    sources!.Add(containerSource);
                    clipOpen = false;
                }

                commands.Add(inContainer && scrollOffsetY != 0f ? OffsetCommandY(command, scrollOffsetY) : command);
                sources!.Add(source);
            }

            if (clipOpen)
            {
                commands.Add(new PopClipCommand());
                sources!.Add(containerSource);
            }

            if (scrollOffsetY != 0f)
            {
                var elements = new ArrangedElement[arrangedFrame.Elements.Count];
                for (int i = 0; i < arrangedFrame.Elements.Count; i++)
                {
                    ArrangedElement element = arrangedFrame.Elements[i];
                    if (IsDescendantPath(element.Path, scrollContainerPath))
                    {
                        DrawRect shifted = new(element.Bounds.X, element.Bounds.Y + scrollOffsetY, element.Bounds.Width, element.Bounds.Height);
                        elements[i] = element with { Bounds = IntersectRect(shifted, scrollBounds) };
                    }
                    else
                    {
                        elements[i] = element;
                    }
                }

                presentedElements = Array.AsReadOnly(elements);
            }
        }

        if (TooltipText is { } tooltipLabel &&
            TryFindElement(presentedElements, $"cell-{hoveredIndex}", out ArrangedElement? hoveredCell) &&
            hoveredCell is not null &&
            hoveredCell.Bounds.Width > 0f &&
            hoveredCell.Bounds.Height > 0f)
        {
            EmitTooltipCommands(commands, sources, card, hoveredCell.Bounds, tooltipLabel);
        }

        return sources is not null
            ? arrangedFrame with
            {
                Commands = commands.AsReadOnly(),
                CommandSources = sources.AsReadOnly(),
                Elements = presentedElements
            }
            : arrangedFrame with
            {
                Commands = commands.AsReadOnly(),
                Elements = presentedElements
            };
    }

    private void EmitHighlightCommands(
        List<DrawCommand> commands,
        List<DrawCommandSource> sources,
        DrawCommandSource gridSource,
        DrawRect gridBounds)
    {
        float originX = gridBounds.X;
        float originY = gridBounds.Y - viewport.CurrentScrollRows * RowPitch;
        DrawRect rect = highlightSpring.GetPresentedRect(originX, originY, CellWidth, CellHeight);
        if (rect.Bottom < gridBounds.Y - 4f || rect.Y > gridBounds.Bottom + 4f)
        {
            return;
        }

        commands.Add(new RoundedRectangleCommand(rect, 6f, theme.CellSelectedBg));
        sources.Add(gridSource);
        commands.Add(new RoundedBorderCommand(rect, 6f, 1f, theme.CellSelectedBorder));
        sources.Add(gridSource);
    }

    private void EmitTooltipCommands(
        List<DrawCommand> commands,
        List<DrawCommandSource>? sources,
        ArrangedElement card,
        DrawRect cellBounds,
        string label)
    {
        DrawRect cardBounds = card.Bounds;
        float textWidth = editorLayout is not null
            ? editorLayout.Measure(label, TooltipStyle).Width
            : label.Length * 6.5f;
        float maxWidth = MathF.Max(48f, cardBounds.Width - 16f);
        float width = Math.Clamp(textWidth + TooltipPaddingX * 2f, 36f, maxWidth);
        float x = cellBounds.X + cellBounds.Width * 0.5f - width * 0.5f;
        x = Math.Clamp(x, cardBounds.X + 6f, MathF.Max(cardBounds.X + 6f, cardBounds.Right - 6f - width));

        float y = cellBounds.Y - TooltipHeight - TooltipGap;
        if (y < cardBounds.Y + 4f)
        {
            y = cellBounds.Bottom + TooltipGap;
        }

        DrawRect pillBounds = new(x, y, width, TooltipHeight);
        DrawRect shadowBounds = new(x, y + 2f, width, TooltipHeight);
        DrawRect textBounds = new(x + TooltipPaddingX, y + 4f, MathF.Max(8f, width - TooltipPaddingX * 2f), TooltipHeight - 8f);
        DrawCommandSource source = new(card.Path);

        commands.Add(new RoundedRectangleCommand(shadowBounds, TooltipCornerRadius, theme.TooltipShadowColor));
        sources?.Add(source);
        commands.Add(new RoundedRectangleCommand(pillBounds, TooltipCornerRadius, theme.TooltipBgColor));
        sources?.Add(source);
        commands.Add(new RoundedBorderCommand(pillBounds, TooltipCornerRadius, 1f, theme.TooltipBorderColor));
        sources?.Add(source);
        commands.Add(new TextBoxCommand(label, TooltipStyle, textBounds, Wrap: false, theme.TextPrimary));
        sources?.Add(source);
    }

    private static (float Spread, float OffsetY, float Alpha)[] CreateShadowLayers()
    {
        const int count = 20;
        const float maxSpread = 22f;
        const float minSpread = 1f;
        const float maxOffsetY = 8f;
        const float minOffsetY = 1f;

        var layers = new (float Spread, float OffsetY, float Alpha)[count];
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)(count - 1);
            float spread = maxSpread + (minSpread - maxSpread) * t;
            float offsetY = maxOffsetY + (minOffsetY - maxOffsetY) * t;
            float alpha = 0.0025f + 0.048f * t * t;
            layers[i] = (spread, offsetY, alpha);
        }

        return layers;
    }

    private static bool IsDescendantPath(string path, string ancestorPath) =>
        path.Length > ancestorPath.Length &&
        path.StartsWith(ancestorPath, StringComparison.Ordinal) &&
        path[ancestorPath.Length] == '/';

    private static DrawCommand OffsetCommandY(DrawCommand command, float dy) =>
        command switch
        {
            RoundedRectangleCommand rect => rect with { Bounds = OffsetRectY(rect.Bounds, dy) },
            RoundedBorderCommand border => border with { Bounds = OffsetRectY(border.Bounds, dy) },
            TextBoxCommand text => text with { Bounds = OffsetRectY(text.Bounds, dy) },
            PushClipCommand clip => clip with { Bounds = OffsetRectY(clip.Bounds, dy) },
            _ => command
        };

    private static DrawRect OffsetRectY(DrawRect rect, float dy) =>
        new(rect.X, rect.Y + dy, rect.Width, rect.Height);

    private static DrawRect IntersectRect(DrawRect a, DrawRect b)
    {
        float left = MathF.Max(a.X, b.X);
        float top = MathF.Max(a.Y, b.Y);
        float right = MathF.Min(a.Right, b.Right);
        float bottom = MathF.Min(a.Bottom, b.Bottom);
        return right > left && bottom > top
            ? new DrawRect(left, top, right - left, bottom - top)
            : new DrawRect(left, top, 0, 0);
    }

    public bool HandleInput(WindowsUiInputEvent input)
    {
        switch (input.Kind)
        {
            case WindowsUiInputKind.CaretBlink:
                if (viewMode != EmoterViewMode.Picker || !searchEditor.Focused)
                {
                    return false;
                }

                caretVisible = !caretVisible;
                return true;

            case WindowsUiInputKind.PointerMoved:
                return HandlePointerMoved(input);

            case WindowsUiInputKind.PointerLeft:
                bool hadHover = hoveredIndex >= 0 || tooltipVisible || scrollbarHovered || hoveredAction is not null;
                ClearHoverAndTooltip();
                ResetPointerTracking();
                hoveredAction = null;
                scrollbarHovered = false;
                return hadHover;

            case WindowsUiInputKind.PointerDown:
                return HandlePointerDown(input);

            case WindowsUiInputKind.PointerUp:
                searchEditor.PointerUp();
                if (isDraggingScrollbar)
                {
                    isDraggingScrollbar = false;
                    scrollbarDragDirect = false;
                    return true;
                }

                return false;

            case WindowsUiInputKind.PointerCaptureLost:
                searchEditor.ClearInteraction();
                if (isDraggingScrollbar)
                {
                    isDraggingScrollbar = false;
                    scrollbarDragDirect = false;
                    return true;
                }

                return false;

            case WindowsUiInputKind.PointerWheel:
                if (viewMode == EmoterViewMode.Settings)
                {
                    return settingsViewport.ScrollByWheel(input.WheelDelta, SettingDescriptors.Length, rowsPerNotch: 1);
                }

                bool hidTooltip = tooltipVisible;
                tooltipVisible = false;
                hoverElapsedSeconds = 0;
                return viewport.ScrollByWheel(input.WheelDelta, matches.Count) || hidTooltip;

            case WindowsUiInputKind.Character:
                return viewMode == EmoterViewMode.Picker && HandleCharacter(input);

            case WindowsUiInputKind.KeyDown:
                return HandleKeyDown(input);

            default:
                return false;
        }
    }

    public bool ActivateAction(string? action)
    {
        if (string.IsNullOrEmpty(action))
        {
            return false;
        }

        switch (action)
        {
            case ToggleSettingsAction:
                SetViewMode(viewMode == EmoterViewMode.Settings ? EmoterViewMode.Picker : EmoterViewMode.Settings);
                return true;

            case KeepOpenSettingAction:
                settings.SetKeepOpen(!settings.KeepOpen);
                return true;

            case ThemeSystemAction:
                settings.SetTheme(EmoterThemePreference.System);
                RefreshTheme();
                return true;

            case ThemeLightAction:
                settings.SetTheme(EmoterThemePreference.Light);
                RefreshTheme();
                return true;

            case ThemeDarkAction:
                settings.SetTheme(EmoterThemePreference.Dark);
                RefreshTheme();
                return true;
        }

        if (viewMode == EmoterViewMode.Picker &&
            TryParseEmojiAction(action, out int index) && index >= 0 && index < matches.Count)
        {
            selectedIndex = index;
            SyncHighlightTarget(animate: false);
            pendingCommand = EmoterCommand.Insert(matches[index].Entry.Glyph);
            return true;
        }

        return false;
    }

    private void DescribeSearchInput(UiBuilder ui)
    {
        using (ui.OpenElement(SearchElementId, new()
               {
                   Layout = new()
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(SearchHeight)
                   },
                   EditableText = searchEditor.Snapshot(caretVisible),
                   Interaction = new(SearchElementId),
                   Cursor = UiCursor.Text
               }))
        {
        }
    }

    private void DescribeSettingsHeader(UiBuilder ui)
    {
        bool backHovered = string.Equals(hoveredAction, ToggleSettingsAction, StringComparison.Ordinal);
        using (ui.OpenElement("settings-header", new()
               {
                   Layout = new(ElementDirection.Row, Gap: 8)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(SearchHeight)
                   }
               }))
        {
            using (ui.OpenElement("settings-title", new()
                   {
                       Layout = new(ElementDirection.Row, Padding: 4)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Grow
                       },
                       Text = new("Settings", SettingsHeaderStyle, theme.TextPrimary, Wrap: false)
                   }))
            {
            }

            using (ui.OpenElement("settings-back", new()
                   {
                       Layout = new(ElementDirection.Row, Padding: 6)
                       {
                           Width = ElementSize.Fixed(60),
                           Height = ElementSize.Fixed(28)
                       },
                       Background = new(backHovered ? theme.ControlHoverBg : theme.ControlBg, 6),
                       Border = new(theme.SettingRowBorder, 1, 6),
                       Text = new("← Back", ControlLabelStyle, theme.TextPrimary, Wrap: false),
                       Interaction = new(ToggleSettingsAction, Radius: 6),
                       Cursor = UiCursor.Pointer
                   }))
            {
            }
        }
    }

    private void DescribeSettingsSectionHeader(UiBuilder ui)
    {
        using (ui.OpenElement("section-header", new()
               {
                   Layout = new(ElementDirection.Row, Gap: 6)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(SectionHeaderHeight)
                   }
               }))
        {
            using (ui.OpenElement("section-title", new()
                   {
                       Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Grow },
                       Text = new("Preferences", SectionStyle, theme.TextMuted, Wrap: false)
                   }))
            {
            }

            using (ui.OpenElement("section-hint", new()
                   {
                       Layout = new() { Height = ElementSize.Grow },
                       Text = new($"{SettingDescriptors.Length} items", SectionStyle, theme.TextMuted, Wrap: false)
                   }))
            {
            }
        }
    }

    private void DescribeSettingsArea(UiBuilder ui, GridWindow window)
    {
        using (ui.OpenElement("settings-area", new()
               {
                   Layout = new(ElementDirection.Row, Gap: 6)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(GridHeight)
                   }
               }))
        {
            using (ui.OpenElement(SettingsListElementId, new()
                   {
                       Layout = new(ElementDirection.Column, Gap: SettingRowGap)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Fixed(GridHeight)
                       }
                   }))
            {
                int rowsToRender = Math.Min(window.RenderRows, Math.Max(0, window.TotalRows - window.FirstRow));
                for (int rowOffset = 0; rowOffset < rowsToRender; rowOffset++)
                {
                    int index = window.FirstRow + rowOffset;
                    DescribeSettingRow(ui, index, SettingDescriptors[index]);
                }
            }

            DescribeScrollbar(ui, window);
        }
    }

    private void DescribeSettingRow(UiBuilder ui, int index, EmoterSettingDescriptor item)
    {
        using (ui.OpenElement($"setting-row-{index}", new()
               {
                   Layout = new(ElementDirection.Column, Padding: 10, Gap: 6)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(SettingRowHeight)
                   },
                   Background = new(theme.SettingRowBg, 8),
                   Border = new(theme.SettingRowBorder, 1, 8)
               }))
        {
            using (ui.OpenElement($"setting-top-{index}", new()
                   {
                       Layout = new(ElementDirection.Row, Gap: 8)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Fixed(24)
                       }
                   }))
            {
                using (ui.OpenElement($"setting-title-{index}", new()
                       {
                           Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Grow },
                           Text = new(item.Title, SettingTitleStyle, item.IsImplemented ? theme.TextPrimary : theme.TextMuted, Wrap: false)
                       }))
                {
                }

                switch (item.Id)
                {
                    case EmoterSettingId.KeepOpen:
                        DescribeKeepOpenToggle(ui);
                        break;

                    case EmoterSettingId.Theme:
                        DescribeThemeSelector(ui);
                        break;

                    default:
                        using (ui.OpenElement($"setting-soon-{index}", new()
                               {
                                   Layout = new(ElementDirection.Row, Padding: 4)
                                   {
                                       Width = ElementSize.Fixed(86),
                                       Height = ElementSize.Fixed(22)
                                   },
                                   Background = new(theme.DisabledBadgeBg, 5),
                                   Text = new("Coming soon", ControlLabelStyle, theme.DisabledBadgeText, Wrap: false)
                               }))
                        {
                        }
                        break;
                }
            }

            using (ui.OpenElement($"setting-sub-{index}", new()
                   {
                       Layout = new()
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Fixed(18)
                       },
                       Text = new(item.Subtitle, SettingSubtitleStyle, theme.TextMuted, Wrap: false)
                   }))
            {
            }
        }
    }

    private void DescribeKeepOpenToggle(UiBuilder ui)
    {
        bool isOn = settings.KeepOpen;
        bool isHovered = string.Equals(hoveredAction, KeepOpenSettingAction, StringComparison.Ordinal);
        DrawColor bg = isOn
            ? theme.ControlActiveBg
            : isHovered ? theme.ControlHoverBg : theme.ControlBg;
        DrawColor fg = isOn ? theme.ControlActiveText : theme.TextPrimary;

        using (ui.OpenElement("setting-keep-open-toggle", new()
               {
                   Layout = new(ElementDirection.Row, Padding: 4)
                   {
                       Width = ElementSize.Fixed(48),
                       Height = ElementSize.Fixed(24)
                   },
                   Background = new(bg, 6),
                   Border = new(isOn ? theme.CellSelectedBorder : theme.SettingRowBorder, 1, 6),
                   Text = new(isOn ? "On" : "Off", ControlLabelStyle, fg, Wrap: false),
                   Interaction = new(KeepOpenSettingAction, Radius: 6),
                   Cursor = UiCursor.Pointer
               }))
        {
        }
    }

    private void DescribeThemeSelector(UiBuilder ui)
    {
        using (ui.OpenElement("setting-theme-group", new()
               {
                   Layout = new(ElementDirection.Row, Gap: 4)
                   {
                       Height = ElementSize.Fixed(24)
                   }
               }))
        {
            DescribeThemeOption(ui, "theme-system", "System", 54, EmoterThemePreference.System, ThemeSystemAction);
            DescribeThemeOption(ui, "theme-light", "Light", 44, EmoterThemePreference.Light, ThemeLightAction);
            DescribeThemeOption(ui, "theme-dark", "Dark", 44, EmoterThemePreference.Dark, ThemeDarkAction);
        }
    }

    private void DescribeThemeOption(
        UiBuilder ui,
        string elementId,
        string label,
        float width,
        EmoterThemePreference option,
        string action)
    {
        bool isSelected = settings.Theme == option;
        bool isHovered = string.Equals(hoveredAction, action, StringComparison.Ordinal);
        DrawColor bg = isSelected
            ? theme.ControlActiveBg
            : isHovered ? theme.ControlHoverBg : theme.ControlBg;
        DrawColor fg = isSelected ? theme.ControlActiveText : theme.TextPrimary;

        using (ui.OpenElement(elementId, new()
               {
                   Layout = new(ElementDirection.Row, Padding: 4)
                   {
                       Width = ElementSize.Fixed(width),
                       Height = ElementSize.Fixed(24)
                   },
                   Background = new(bg, 6),
                   Border = new(isSelected ? theme.CellSelectedBorder : theme.SettingRowBorder, 1, 6),
                   Text = new(label, ControlLabelStyle, fg, Wrap: false),
                   Interaction = new(action, Radius: 6),
                   Cursor = UiCursor.Pointer
               }))
        {
        }
    }

    private void DescribeSectionHeader(UiBuilder ui)
    {
        bool hasQuery = !string.IsNullOrWhiteSpace(searchEditor.Text);
        bool hasRecents = recents.Items.Count > 0;
        string leftLabel = hasQuery
            ? $"Results ({matches.Count})"
            : hasRecents ? "Recent & All Emojis" : "All Emojis";
        string rightLabel = hasQuery
            ? string.Empty
            : "Type to fuzzy search";

        using (ui.OpenElement("section-header", new()
               {
                   Layout = new(ElementDirection.Row, Gap: 6)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(SectionHeaderHeight)
                   }
               }))
        {
            using (ui.OpenElement("section-title", new()
                   {
                       Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Grow },
                       Text = new(leftLabel, SectionStyle, theme.TextMuted, Wrap: false)
                   }))
            {
            }

            if (rightLabel.Length > 0)
            {
                using (ui.OpenElement("section-hint", new()
                       {
                           Layout = new() { Height = ElementSize.Grow },
                           Text = new(rightLabel, SectionStyle, theme.TextMuted, Wrap: false)
                       }))
                {
                }
            }
        }
    }

    private void DescribeGridArea(UiBuilder ui, GridWindow window)
    {
        using (ui.OpenElement("grid-area", new()
               {
                   Layout = new(ElementDirection.Row, Gap: 4)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(GridHeight)
                   }
               }))
        {
            using (ui.OpenElement(GridRowsElementId, new()
                   {
                       Layout = new(ElementDirection.Column, Gap: CellGap)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Fixed(GridHeight)
                       }
                   }))
            {
                if (matches.Count == 0)
                {
                    using (ui.OpenElement("empty-state", new()
                           {
                               Layout = new(ElementDirection.Row, Padding: 12)
                               {
                                   Width = ElementSize.Grow,
                                   Height = ElementSize.Fixed(GridHeight)
                               },
                               Text = new("No matching emojis", EmptyStateStyle, theme.TextMuted, Wrap: false)
                           }))
                    {
                    }
                }
                else
                {
                    int rowsToRender = Math.Min(window.RenderRows, Math.Max(0, window.TotalRows - window.FirstRow));
                    for (int rowOffset = 0; rowOffset < rowsToRender; rowOffset++)
                    {
                        int rowIndex = window.FirstRow + rowOffset;
                        int rowStart = rowIndex * GridColumns;
                        int rowEnd = Math.Min(matches.Count, rowStart + GridColumns);

                        using (ui.OpenElement($"row-{rowIndex}", new()
                               {
                                   Layout = new(ElementDirection.Row, Gap: CellGap)
                                   {
                                       Width = ElementSize.Grow,
                                       Height = ElementSize.Fixed(CellHeight)
                                   }
                               }))
                        {
                            for (int itemIndex = rowStart; itemIndex < rowEnd; itemIndex++)
                            {
                                DescribeEmojiCell(ui, itemIndex, matches[itemIndex]);
                            }
                        }
                    }
                }
            }

            DescribeScrollbar(ui, window);
        }
    }

    private void DescribeEmojiCell(UiBuilder ui, int index, EmojiMatch match)
    {
        bool isHovered = index == hoveredIndex && index != selectedIndex;
        ElementBackground? background = isHovered ? new(theme.CellHoverBg, 6) : null;

        using (ui.OpenElement($"cell-{index}", new()
               {
                   Layout = new(ElementDirection.Row, Padding: 5)
                   {
                       Width = ElementSize.Fixed(CellWidth),
                       Height = ElementSize.Fixed(CellHeight)
                   },
                   Background = background,
                   Text = new(match.Entry.Glyph, EmojiStyle, theme.TextPrimary, Wrap: false, CacheBitmap: true),
                   Interaction = new($"{EmojiActionPrefix}{index}", Radius: 6),
                   Cursor = UiCursor.Pointer
               }))
        {
        }
    }

    private void DescribeScrollbar(UiBuilder ui, GridWindow window)
    {
        float trackHeight = GridHeight;
        float thumbHeight = Math.Max(16f, trackHeight * window.ThumbHeightFraction);
        float thumbOffset = Math.Clamp(trackHeight * window.ThumbOffsetFraction, 0f, Math.Max(0f, trackHeight - thumbHeight));
        bool canScroll = window.TotalRows > window.VisibleRows;
        DrawColor thumbColor = isDraggingScrollbar
            ? theme.ScrollbarThumbActiveColor
            : scrollbarHovered ? theme.ScrollbarThumbHoverColor : theme.ScrollbarThumbColor;

        using (ui.OpenElement(ScrollbarTrackElementId, new()
               {
                   Layout = new(ElementDirection.Column)
                   {
                       Width = ElementSize.Fixed(ScrollbarWidth),
                       Height = ElementSize.Fixed(trackHeight)
                   },
                   Background = new(theme.ScrollbarTrackColor, 3),
                   Interaction = canScroll ? new(ScrollbarTrackElementId, Radius: 3) : null,
                   Cursor = canScroll ? UiCursor.Pointer : UiCursor.Default
               }))
        {
            if (thumbOffset > 0.5f)
            {
                using (ui.OpenElement("scrollbar-spacer", new()
                       {
                           Layout = new()
                           {
                               Width = ElementSize.Fixed(ScrollbarWidth),
                               Height = ElementSize.Fixed(thumbOffset)
                           }
                       }))
                {
                }
            }

            if (canScroll)
            {
                using (ui.OpenElement(ScrollbarThumbElementId, new()
                       {
                           Layout = new()
                           {
                               Width = ElementSize.Fixed(ScrollbarWidth),
                               Height = ElementSize.Fixed(thumbHeight)
                           },
                           Background = new(thumbColor, 3),
                           Interaction = new(ScrollbarThumbElementId, Radius: 3),
                           Cursor = UiCursor.Pointer
                       }))
                {
                }
            }
        }
    }

    private void DescribeFooter(UiBuilder ui)
    {
        bool settingsHovered = string.Equals(hoveredAction, ToggleSettingsAction, StringComparison.Ordinal);
        bool inSettings = viewMode == EmoterViewMode.Settings;

        using (ui.OpenElement("footer", new()
               {
                   Layout = new(ElementDirection.Row, Gap: 8)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(FooterHeight)
                   }
               }))
        {
            if (inSettings)
            {
                using (ui.OpenElement("footer-settings-hint", new()
                       {
                           Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Grow },
                           Text = new("Changes save automatically", FooterHintStyle, theme.TextMuted, Wrap: false)
                       }))
                {
                }
            }
            else if (!string.IsNullOrEmpty(statusNotice))
            {
                using (ui.OpenElement("footer-status", new()
                       {
                           Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Grow },
                           Text = new(statusNotice, FooterNameStyle, theme.AccentText, Wrap: false)
                       }))
                {
                }
            }
            else
            {
                string selectedName = SelectedEntry?.Name ?? "No emoji selected";
                using (ui.OpenElement("footer-name", new()
                       {
                           Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Grow },
                           Text = new(selectedName, FooterNameStyle, theme.TextPrimary, Wrap: false)
                       }))
                {
                }

                using (ui.OpenElement("footer-hint", new()
                       {
                           Layout = new() { Height = ElementSize.Grow },
                           Text = new("Enter · Ctrl+C", FooterHintStyle, theme.TextMuted, Wrap: false)
                       }))
                {
                }
            }

            using (ui.OpenElement("footer-settings-toggle", new()
                   {
                       Layout = new(ElementDirection.Row, Padding: 2)
                       {
                           Width = ElementSize.Fixed(56),
                           Height = ElementSize.Grow
                       },
                       Background = new(settingsHovered ? theme.ControlHoverBg : theme.ControlBg, 5),
                       Text = new(inSettings ? "Emojis" : "Settings", ControlLabelStyle, theme.TextPrimary, Wrap: false),
                       Interaction = new(ToggleSettingsAction, Radius: 5),
                       Cursor = UiCursor.Pointer
                   }))
            {
            }
        }
    }

    private bool HandlePointerMoved(WindowsUiInputEvent input)
    {
        LogicalPoint point = WindowsUiGeometry.ClientPixelsToDips(input.ClientX, input.ClientY, input.Dpi);
        if (isDraggingScrollbar)
        {
            if (TryFindElement(input.PresentedFrame, ScrollbarTrackElementId, out ArrangedElement? liveTrack) &&
                liveTrack is not null)
            {
                scrollbarTrackBounds = liveTrack.Bounds;
            }

            if (!scrollbarDragDirect)
            {
                if (MathF.Abs(point.Y - scrollbarDragStartY) < ScrollbarDragThreshold)
                {
                    return false;
                }

                scrollbarDragDirect = true;
            }

            return UpdateScrollbarDrag(point.Y, animate: false);
        }

        bool changed = false;

        if (viewMode == EmoterViewMode.Picker &&
            editorLayout is not null &&
            TryGetSearchBounds(input.PresentedFrame, out DrawRect bounds))
        {
            searchEditor.SetBounds(bounds, editorLayout);
            if (searchEditor.PointerMove(point.X, point.Y, editorLayout))
            {
                changed = true;
            }
        }

        bool overScrollbar = TryFindElement(input.PresentedFrame, ScrollbarTrackElementId, out ArrangedElement? track) &&
                             track is not null &&
                             IsPointInScrollbarHitRect(point, track.Bounds);
        if (overScrollbar != scrollbarHovered)
        {
            scrollbarHovered = overScrollbar;
            changed = true;
        }

        string? nextAction = overScrollbar ? null : ResolveAction(input.PresentedFrame, input.ElementPath);
        if (!string.Equals(nextAction, hoveredAction, StringComparison.Ordinal))
        {
            hoveredAction = nextAction;
            changed = true;
        }

        bool pointerMoved = input.ClientX != lastPointerClientX || input.ClientY != lastPointerClientY;
        lastPointerClientX = input.ClientX;
        lastPointerClientY = input.ClientY;

        int nextHovered = viewMode == EmoterViewMode.Picker && !overScrollbar
            ? ResolveEmojiIndex(input.PresentedFrame, input.ElementPath)
            : -1;
        if (pointerMoved && (nextHovered != hoveredIndex || (nextHovered >= 0 && nextHovered != selectedIndex)))
        {
            hoveredIndex = nextHovered;
            hoverElapsedSeconds = 0;
            tooltipVisible = false;
            changed = true;

            if (nextHovered >= 0 && nextHovered < matches.Count && nextHovered != selectedIndex)
            {
                selectedIndex = nextHovered;
                SyncHighlightTarget(animate: true);
            }
        }

        return changed;
    }

    private bool HandlePointerDown(WindowsUiInputEvent input)
    {
        if (input.Button != WindowsUiPointerButton.Primary)
        {
            return false;
        }

        LogicalPoint clickPoint = WindowsUiGeometry.ClientPixelsToDips(input.ClientX, input.ClientY, input.Dpi);

        if (input.PresentedFrame is not null &&
            TryFindElement(input.PresentedFrame, CardElementId, out ArrangedElement? card) &&
            card is not null)
        {
            DrawRect cardBounds = card.Bounds;
            bool insideCard = clickPoint.X >= cardBounds.X && clickPoint.X <= cardBounds.Right &&
                              clickPoint.Y >= cardBounds.Y && clickPoint.Y <= cardBounds.Bottom;
            if (!insideCard)
            {
                pendingCommand = EmoterCommand.Dismiss;
                return true;
            }
        }

        if (TryBeginScrollbarDrag(input.PresentedFrame, clickPoint))
        {
            return true;
        }

        if (viewMode == EmoterViewMode.Settings)
        {
            return false;
        }

        if (IsSearchElement(input.ElementPath) && editorLayout is not null &&
            TryGetSearchBounds(input.PresentedFrame, out DrawRect bounds))
        {
            searchEditor.SetFocused(true);
            caretVisible = true;
            searchEditor.SetBounds(bounds, editorLayout);
            searchEditor.PointerDown(clickPoint.X, clickPoint.Y, input.TimeSeconds, editorLayout);
            return true;
        }

        int index = ResolveEmojiIndex(input.PresentedFrame, input.ElementPath);
        if (index >= 0 && index < matches.Count)
        {
            selectedIndex = index;
            SyncHighlightTarget(animate: false);
            return true;
        }

        return false;
    }

    private EmojiGridViewport ActiveViewport =>
        viewMode == EmoterViewMode.Settings ? settingsViewport : viewport;

    private int ActiveItemCount =>
        viewMode == EmoterViewMode.Settings ? SettingDescriptors.Length : matches.Count;

    private bool TryBeginScrollbarDrag(ElementFrame? frame, LogicalPoint point)
    {
        EmojiGridViewport activeViewport = ActiveViewport;
        int itemCount = ActiveItemCount;
        if (activeViewport.MaxScrollRowFor(itemCount) <= 0 ||
            !TryFindElement(frame, ScrollbarTrackElementId, out ArrangedElement? track) ||
            track is null ||
            !IsPointInScrollbarHitRect(point, track.Bounds))
        {
            return false;
        }

        GridWindow window = activeViewport.ComputeWindow(itemCount);
        DrawRect trackBounds = track.Bounds;
        float trackHeight = trackBounds.Height;
        float thumbHeight = Math.Max(16f, trackHeight * window.ThumbHeightFraction);
        float thumbTravel = Math.Max(0f, trackHeight - thumbHeight);
        float thumbTop = trackBounds.Y + Math.Clamp(trackHeight * window.ThumbOffsetFraction, 0f, thumbTravel);

        scrollbarTrackBounds = trackBounds;
        isDraggingScrollbar = true;
        scrollbarHovered = true;
        scrollbarDragStartY = point.Y;
        ClearHoverAndTooltip();

        bool clickedThumb = point.Y >= thumbTop && point.Y <= thumbTop + thumbHeight;
        if (clickedThumb)
        {
            scrollbarDragDirect = true;
            scrollbarDragGrabOffset = point.Y - thumbTop;
            return true;
        }

        scrollbarDragDirect = false;
        scrollbarDragGrabOffset = thumbHeight * 0.5f;
        UpdateScrollbarDrag(point.Y, animate: true);
        return true;
    }

    private bool UpdateScrollbarDrag(float pointerY, bool animate)
    {
        EmojiGridViewport activeViewport = ActiveViewport;
        int itemCount = ActiveItemCount;
        GridWindow window = activeViewport.ComputeWindow(itemCount);
        float trackHeight = scrollbarTrackBounds.Height;
        if (trackHeight <= 0f)
        {
            return false;
        }

        float thumbHeight = Math.Max(16f, trackHeight * window.ThumbHeightFraction);
        float thumbTravel = Math.Max(0f, trackHeight - thumbHeight);
        float fraction = thumbTravel > 0f
            ? Math.Clamp((pointerY - scrollbarDragGrabOffset - scrollbarTrackBounds.Y) / thumbTravel, 0f, 1f)
            : 0f;
        return activeViewport.SetScrollFraction(fraction, itemCount, animate);
    }

    private static bool IsPointInScrollbarHitRect(LogicalPoint point, DrawRect trackBounds) =>
        point.X >= trackBounds.X - ScrollbarHitMargin &&
        point.X <= trackBounds.Right + ScrollbarHitMargin &&
        point.Y >= trackBounds.Y &&
        point.Y <= trackBounds.Bottom;

    private bool HandleCharacter(WindowsUiInputEvent input)
    {
        if (editorLayout is null)
        {
            return false;
        }

        SyncSearchBounds(input.PresentedFrame);
        searchEditor.SetFocused(true);
        string previous = searchEditor.Text;
        bool handled = searchEditor.Character(input.Character, editorLayout);
        if (!handled)
        {
            return false;
        }

        caretVisible = true;
        statusNotice = null;

        if (!string.Equals(previous, searchEditor.Text, StringComparison.Ordinal))
        {
            OnQueryChanged();
        }

        return true;
    }

    private bool HandleKeyDown(WindowsUiInputEvent input)
    {
        if (input.Key is null)
        {
            return false;
        }

        WindowsUiKey key = input.Key.Value;

        if (viewMode == EmoterViewMode.Settings)
        {
            switch (key)
            {
                case WindowsUiKey.Escape:
                    SetViewMode(EmoterViewMode.Picker);
                    return true;

                case WindowsUiKey.Up:
                    return settingsViewport.ScrollByRows(-1, SettingDescriptors.Length);

                case WindowsUiKey.Down:
                    return settingsViewport.ScrollByRows(1, SettingDescriptors.Length);

                case WindowsUiKey.PageUp:
                    return settingsViewport.ScrollByRows(-VisibleSettingsRows, SettingDescriptors.Length);

                case WindowsUiKey.PageDown:
                    return settingsViewport.ScrollByRows(VisibleSettingsRows, SettingDescriptors.Length);

                default:
                    return false;
            }
        }

        switch (key)
        {
            case WindowsUiKey.Escape:
                pendingCommand = EmoterCommand.Dismiss;
                return true;

            case WindowsUiKey.Enter:
                if (SelectedEntry is { } selected)
                {
                    pendingCommand = input.Control
                        ? EmoterCommand.Copy(selected.Glyph)
                        : EmoterCommand.Insert(selected.Glyph);
                    return true;
                }

                return false;

            case WindowsUiKey.C when input.Control && !searchEditor.HasSelection:
                if (SelectedEntry is { } copyEntry)
                {
                    pendingCommand = EmoterCommand.Copy(copyEntry.Glyph);
                    return true;
                }

                return false;

            case WindowsUiKey.Left:
                return MoveSelection(-1);

            case WindowsUiKey.Right:
                return MoveSelection(1);

            case WindowsUiKey.Up:
                return MoveSelection(-GridColumns);

            case WindowsUiKey.Down:
                return MoveSelection(GridColumns);

            case WindowsUiKey.PageUp:
                return MoveSelection(-GridColumns * VisibleGridRows);

            case WindowsUiKey.PageDown:
                return MoveSelection(GridColumns * VisibleGridRows);
        }

        if (editorLayout is null)
        {
            return false;
        }

        TextEditorKey? editorKey = MapEditorKey(key);
        if (editorKey is null)
        {
            return false;
        }

        SyncSearchBounds(input.PresentedFrame);
        string previous = searchEditor.Text;
        bool handled = searchEditor.KeyDown(editorKey.Value, input.Control, input.Shift, editorLayout, clipboard);
        if (!handled)
        {
            return false;
        }

        caretVisible = true;
        statusNotice = null;
        if (!string.Equals(previous, searchEditor.Text, StringComparison.Ordinal))
        {
            OnQueryChanged();
        }

        return true;
    }

    private bool MoveSelection(int delta)
    {
        if (matches.Count == 0)
        {
            return false;
        }

        int next = Math.Clamp(selectedIndex + delta, 0, matches.Count - 1);
        bool selectionChanged = next != selectedIndex;
        selectedIndex = next;
        if (selectionChanged)
        {
            SyncHighlightTarget(animate: true);
        }

        bool hadHoverOrTooltip = hoveredIndex >= 0 || tooltipVisible;
        ClearHoverAndTooltip();

        bool scrolled = viewport.EnsureIndexVisible(selectedIndex, matches.Count);
        if (selectionChanged || scrolled || hadHoverOrTooltip)
        {
            statusNotice = null;
            return true;
        }

        return false;
    }

    private void OnQueryChanged()
    {
        RefreshMatches();
        selectedIndex = matches.Count > 0 ? 0 : -1;
        ClearHoverAndTooltip();
        viewport.Reset();
        SyncHighlightTarget(animate: false);
    }

    private void RefreshMatches()
    {
        matches = EmojiFuzzyMatcher.Search(catalog, searchEditor.Text, recents.Items);
        if (matches.Count == 0)
        {
            selectedIndex = -1;
        }
        else
        {
            selectedIndex = Math.Clamp(selectedIndex, 0, matches.Count - 1);
        }

        viewport.ClampScroll(matches.Count);
        SyncHighlightTarget(animate: false);
    }

    private void SyncHighlightTarget(bool animate)
    {
        if (selectedIndex < 0 || selectedIndex >= matches.Count)
        {
            highlightSpring.Reset();
            return;
        }

        int col = selectedIndex % GridColumns;
        int row = selectedIndex / GridColumns;
        highlightSpring.SetTarget(col * CellPitchX, row * RowPitch, animate);
    }

    private void ClearHoverAndTooltip()
    {
        hoveredIndex = -1;
        hoverElapsedSeconds = 0;
        tooltipVisible = false;
    }

    private void ResetPointerTracking()
    {
        lastPointerClientX = int.MinValue;
        lastPointerClientY = int.MinValue;
    }

    private int FindMatchIndex(string glyph)
    {
        for (int i = 0; i < matches.Count; i++)
        {
            if (string.Equals(matches[i].Entry.Glyph, glyph, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private EmoterTheme ResolveTheme() =>
        EmoterTheme.Resolve(settings.Theme, isSystemLightTheme());

    private TextEditor CreateSearchEditor(string initialText = "") =>
        new(initialText, SearchStyle, multiLine: false, appearance: theme.SearchAppearance);

    private static TextEditorKey? MapEditorKey(WindowsUiKey key) => key switch
    {
        WindowsUiKey.Backspace => TextEditorKey.Backspace,
        WindowsUiKey.Delete => TextEditorKey.Delete,
        WindowsUiKey.Home => TextEditorKey.Home,
        WindowsUiKey.End => TextEditorKey.End,
        WindowsUiKey.A => TextEditorKey.A,
        WindowsUiKey.C => TextEditorKey.C,
        WindowsUiKey.X => TextEditorKey.X,
        WindowsUiKey.V => TextEditorKey.V,
        WindowsUiKey.Z => TextEditorKey.Z,
        WindowsUiKey.Y => TextEditorKey.Y,
        _ => null
    };

    private void SyncSearchBounds(ElementFrame? frame)
    {
        if (editorLayout is null)
        {
            return;
        }

        if (TryGetSearchBounds(frame, out DrawRect bounds))
        {
            searchEditor.SetBounds(bounds, editorLayout);
        }
        else
        {
            searchEditor.SetBounds(DefaultSearchBounds(), editorLayout);
        }
    }

    private static DrawRect DefaultSearchBounds() =>
        new(ShadowMargin + RootPadding, ShadowMargin + RootPadding, CardWidth - RootPadding * 2f, SearchHeight);

    private static bool TryFindElement(ElementFrame? frame, string localId, out ArrangedElement? element) =>
        TryFindElement(frame?.Elements, localId, out element);

    private static bool TryFindElement(IReadOnlyList<ArrangedElement>? elements, string localId, out ArrangedElement? element)
    {
        if (elements is not null)
        {
            for (int i = 0; i < elements.Count; i++)
            {
                ArrangedElement candidate = elements[i];
                if (string.Equals(candidate.Id, localId, StringComparison.Ordinal))
                {
                    element = candidate;
                    return true;
                }
            }
        }

        element = null;
        return false;
    }

    private static bool IsSearchElement(string? path) =>
        path is not null && (path == SearchElementId || path.EndsWith($"/{SearchElementId}", StringComparison.Ordinal));

    private static bool TryGetSearchBounds(ElementFrame? frame, out DrawRect bounds)
    {
        if (frame is not null)
        {
            IReadOnlyList<ArrangedElement> elements = frame.Elements;
            for (int i = 0; i < elements.Count; i++)
            {
                if (elements[i].Id == SearchElementId)
                {
                    bounds = elements[i].Bounds;
                    return true;
                }
            }
        }

        bounds = default;
        return false;
    }

    private static string? ResolveAction(ElementFrame? frame, string? elementPath)
    {
        if (frame is null || string.IsNullOrEmpty(elementPath))
        {
            return null;
        }

        IReadOnlyList<ArrangedElement> elements = frame.Elements;
        for (int i = 0; i < elements.Count; i++)
        {
            if (string.Equals(elements[i].Path, elementPath, StringComparison.Ordinal))
            {
                return elements[i].Options.Interaction?.Action;
            }
        }

        return null;
    }

    private static int ResolveEmojiIndex(ElementFrame? frame, string? elementPath)
    {
        if (frame is null || string.IsNullOrEmpty(elementPath))
        {
            return -1;
        }

        IReadOnlyList<ArrangedElement> elements = frame.Elements;
        for (int i = 0; i < elements.Count; i++)
        {
            if (string.Equals(elements[i].Path, elementPath, StringComparison.Ordinal) &&
                TryParseEmojiAction(elements[i].Options.Interaction?.Action, out int index))
            {
                return index;
            }
        }

        return -1;
    }

    private static bool TryParseEmojiAction(string? action, out int index)
    {
        if (action is not null &&
            action.StartsWith(EmojiActionPrefix, StringComparison.Ordinal) &&
            int.TryParse(action.AsSpan(EmojiActionPrefix.Length), out index))
        {
            return true;
        }

        index = -1;
        return false;
    }
}
