using ScratchGround.Browser.Starling.Diagnostics;
using ScratchGround.Browser.Starling.Engine;
using ScratchGround.Browser.Starling.Palette;
using ScratchGround.Browser.Starling.Tabs;
using ScratchGround.Browser.Starling.Viewport;

namespace ScratchGround.Browser.Starling;

public sealed class BrowserScene : IDisposable
{
    private static readonly DrawColor SurfaceBg = new(0.08f, 0.09f, 0.11f);
    private static readonly DrawColor ChromeBg = new(0.11f, 0.12f, 0.15f);
    private static readonly DrawColor ChromeBorder = new(0.19f, 0.21f, 0.26f);
    private static readonly DrawColor ControlBg = new(0.16f, 0.18f, 0.23f);
    private static readonly DrawColor ViewportBg = new(0.10f, 0.11f, 0.14f);
    private static readonly DrawColor BannerBg = new(0.14f, 0.16f, 0.21f, 0.94f);
    private static readonly DrawColor ErrorBannerBg = new(0.38f, 0.14f, 0.16f, 0.95f);
    private static readonly DrawColor ScrimColor = new(0.02f, 0.03f, 0.05f, 0.56f);
    private static readonly DrawColor PaletteCardBg = new(0.12f, 0.13f, 0.17f, 0.98f);
    private static readonly DrawColor PaletteBorder = new(0.26f, 0.30f, 0.38f);
    private static readonly DrawColor PaletteSelectedRowBg = new(0.21f, 0.34f, 0.54f);
    private static readonly DrawColor RailBg = new(0.10f, 0.11f, 0.14f);
    private static readonly DrawColor RailOverlayBg = new(0.10f, 0.11f, 0.15f, 0.97f);
    private static readonly DrawColor RailActiveTabBg = new(0.19f, 0.27f, 0.40f);
    private static readonly DrawColor RailTabBg = new(0.14f, 0.15f, 0.19f);
    private static readonly DrawColor RailPausedDot = new(0.95f, 0.72f, 0.25f);
    private static readonly DrawColor RailHibernatedDot = new(0.50f, 0.56f, 0.68f);
    private static readonly DrawColor RailLiveDot = new(0.32f, 0.78f, 0.55f);
    private static readonly DrawColor RailLoadingAccent = new(0.30f, 0.68f, 1.00f);
    private static readonly DrawColor RailLoadingTrack = new(0.18f, 0.25f, 0.36f);
    private static readonly DrawColor SelectionHighlightFill = new(0.24f, 0.56f, 0.96f, 0.34f);
    private static readonly DrawColor StatusErrorForeground = new(0.98f, 0.52f, 0.52f);
    private static readonly DrawColor Foreground = new(0.92f, 0.94f, 0.97f);
    private static readonly DrawColor MutedForeground = new(0.66f, 0.70f, 0.78f);

    private static readonly string[] LoadingSpinnerFrames = ["⠋", "⠙", "⠹", "⠸", "⠼", "⠴", "⠦", "⠧", "⠇", "⠏"];

    private static readonly TextStyle TitleStyle = new("Segoe UI", 13f);
    private static readonly TextStyle ControlStyle = new("Segoe UI", 12f);
    private static readonly TextStyle StatusStyle = new("Segoe UI", 12f);
    private static readonly TextStyle PaletteTitleStyle = new("Segoe UI", 13f);
    private static readonly TextStyle PaletteSubtitleStyle = new("Segoe UI", 11f);

    private readonly BrowserLaunchOptions options;
    private readonly Func<int, int, double, IBrowserPageSession> sessionFactory;
    private readonly ITextClipboard? clipboard;
    private readonly Func<int, int, bool> moveWindowByPixels;
    private readonly Action requestClose;
    private readonly Action? requestInvalidate;
    private readonly List<TabModel> tabs = [];
    private readonly BrowserViewportController viewport = new();
    private readonly CommandPaletteState commandPalette = new();
    private readonly TabRailState tabRail = new();

    private int nextTabId = 1;
    private int activeTabIndex = -1;
    private uint currentDpi = 96;
    private double lastTimeSeconds;
    private DrawRect bodyBounds;
    private ITextEditorLayout? lastEditorLayout;
    private string? headerDragPath;
    private bool draggingWindow;
    private int lastDragX;
    private int lastDragY;
    private bool disposed;

    public BrowserScene(
        BrowserLaunchOptions options,
        Func<int, int, double, IBrowserPageSession>? sessionFactory = null,
        ITextClipboard? clipboard = null,
        Func<int, int, bool>? moveWindowByPixels = null,
        Action? requestClose = null,
        Action? requestInvalidate = null,
        uint initialDpi = 96)
    {
        this.options = options ?? throw new ArgumentNullException(nameof(options));
        this.clipboard = clipboard;
        this.sessionFactory = sessionFactory ?? ((w, h, s) => new StarlingPageSessionAdapter(w, h, s, clipboard));
        this.moveWindowByPixels = moveWindowByPixels ?? ((_, _) => false);
        this.requestClose = requestClose ?? (() => { });
        this.requestInvalidate = requestInvalidate;
        currentDpi = initialDpi > 0 ? initialDpi : 96;

        CreateTab(this.options.ResolveStartUrl(), select: true);
    }

    public BrowserSessionMode Mode => options.Mode;

    public IReadOnlyList<TabModel> Tabs => tabs;

    public TabModel? ActiveTab => activeTabIndex >= 0 && activeTabIndex < tabs.Count ? tabs[activeTabIndex] : null;

    public BrowserViewportController Viewport => viewport;

    public CommandPaletteState CommandPalette => commandPalette;

    public TabRailState TabRail => tabRail;

    public bool HasFocusedTextEditor => commandPalette.IsOpen;

    public bool HasActiveAnimations =>
        tabs.Any(tab => tab.NeedsPolling) ||
        (options.Mode == BrowserSessionMode.Browser && tabRail.IsAnimating);

    public void ToggleRailPin()
    {
        if (options.Mode != BrowserSessionMode.Browser)
        {
            return;
        }

        tabRail.TogglePin(lastTimeSeconds);
    }

    public void OpenCommandPalette(string? initialQuery = null, bool selectAll = false)
    {
        commandPalette.Open(initialQuery, selectAll, lastEditorLayout);
        RefreshPaletteCommands();
    }

    public void RefreshPaletteCommands()
    {
        IReadOnlyList<PaletteCommand> all = CommandRegistry.BuildCommands(
            mode: options.Mode,
            tabs: tabs,
            activeTab: ActiveTab,
            isRailPinned: tabRail.IsPinned,
            navigate: url => ActiveTab?.Navigate(url),
            reload: () => ActiveTab?.Reload(),
            back: () => ActiveTab?.Back(),
            forward: () => ActiveTab?.Forward(),
            newTab: () => CreateTab(BrowserLaunchOptions.DefaultBrowserUrl, select: true),
            closeActiveTab: () =>
            {
                if (activeTabIndex >= 0)
                {
                    CloseTab(activeTabIndex);
                }
            },
            selectTab: SelectTab,
            togglePauseActiveTab: () => _ = TogglePauseActiveTab(),
            toggleHibernateActiveTab: ToggleHibernateActiveTab,
            toggleRailPin: ToggleRailPin,
            quit: requestClose);

        commandPalette.Refresh(options.Mode, all, url => ActiveTab?.Navigate(url));
    }

    public bool TogglePauseActiveTab()
    {
        TabModel? active = ActiveTab;
        if (active is null || active.LifecycleState == TabLifecycleState.Hibernated)
        {
            return false;
        }

        return active.LifecycleState == TabLifecycleState.Paused
            ? active.Resume(isSelectedTab: true)
            : active.Pause();
    }

    public void ToggleHibernateActiveTab()
    {
        TabModel? active = ActiveTab;
        if (active is null)
        {
            return;
        }

        if (active.LifecycleState == TabLifecycleState.Hibernated)
        {
            active.Wake();
            viewport.ResetGeometryTracking();
            viewport.SyncViewportGeometry(currentDpi, active.Worker);
        }
        else
        {
            _ = HibernateTabAsync(active);
        }
    }

    public Task<TabHibernationSnapshot> HibernateTabAsync(TabModel tab, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(tab);
        return tab.HibernateAsync(ct);
    }

    public TabModel CreateTab(string? url = null, bool select = true)
    {
        var tab = new TabModel(
            nextTabId++,
            sessionFactory,
            initialState: select ? TabLifecycleState.Active : TabLifecycleState.BackgroundLive,
            onSnapshotPublished: requestInvalidate);

        if (viewport.ViewportBounds.Width > 0 && viewport.ViewportBounds.Height > 0)
        {
            tab.SetDeviceScale(BrowserViewportController.DpiToScale(currentDpi));
            tab.Resize(
                Math.Max(1, (int)Math.Round(viewport.ViewportBounds.Width)),
                Math.Max(1, (int)Math.Round(viewport.ViewportBounds.Height)));
        }

        tabs.Add(tab);

        if (select)
        {
            SelectTab(tabs.Count - 1);
        }

        if (!string.IsNullOrWhiteSpace(url))
        {
            tab.Navigate(url);
        }

        return tab;
    }

    public void SelectTab(int index)
    {
        if (index < 0 || index >= tabs.Count)
        {
            return;
        }

        if (activeTabIndex == index)
        {
            tabs[index].Activate();
            return;
        }

        if (ActiveTab is { } previous)
        {
            previous.MoveToBackground();
        }

        activeTabIndex = index;
        TabModel next = tabs[index];
        next.Activate();
        viewport.ResetGeometryTracking();
        viewport.SyncViewportGeometry(currentDpi, next.Worker);
    }

    public bool CloseTab(int index)
    {
        if (index < 0 || index >= tabs.Count)
        {
            return false;
        }

        TabModel closing = tabs[index];
        tabs.RemoveAt(index);
        _ = DisposeTabInBackgroundAsync(closing);

        if (tabs.Count == 0)
        {
            if (options.Mode == BrowserSessionMode.Minimal)
            {
                activeTabIndex = -1;
                requestClose();
                return true;
            }

            CreateTab(BrowserLaunchOptions.DefaultBrowserUrl, select: true);
            return true;
        }

        if (activeTabIndex >= tabs.Count)
        {
            activeTabIndex = tabs.Count - 1;
        }

        tabs[activeTabIndex].Activate();
        viewport.ResetGeometryTracking();
        viewport.SyncViewportGeometry(currentDpi, ActiveTab?.Worker);
        return true;
    }

    public IReadOnlyList<ElementDescription> Describe(bool isMaximized, ITextLayoutMeasurer layout)
    {
        PollAllTabSnapshots();
        lastEditorLayout = layout as ITextEditorLayout;
        var ui = new UiBuilder();

        using (ui.OpenElement("root", new()
        {
            Layout = new(ElementDirection.Column)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Grow
            },
            Background = new(SurfaceBg)
        }))
        {
            if (options.Mode == BrowserSessionMode.Browser)
            {
                DescribeHeaderBar(ui, isMaximized);
            }

            using (ui.OpenElement("body", new()
            {
                Layout = new(ElementDirection.Row)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Grow
                }
            }))
            {
                if (options.Mode == BrowserSessionMode.Browser)
                {
                    DescribeTabRail(ui);
                }

                DescribeViewport(ui);
            }

            if (options.Mode == BrowserSessionMode.Browser)
            {
                DescribeStatusBar(ui);
            }
        }

        return ui.Complete();
    }

    public ElementFrame PresentFrame(ElementFrame frame)
    {
        headerDragPath = frame.Elements.FirstOrDefault(e => e.Id == "header-drag-region")?.Path;
        ArrangedElement? bodyElement = frame.Elements.FirstOrDefault(e => e.Id == "body");
        if (bodyElement is not null)
        {
            bodyBounds = bodyElement.Bounds;
        }

        ArrangedElement? viewportElement = frame.Elements.FirstOrDefault(e => e.Id == "web-viewport");
        if (viewportElement is not null)
        {
            viewport.UpdateViewportBounds(viewportElement.Bounds, currentDpi, ActiveTab?.Worker);
            frame = AddViewportDisplayCommandsOverlay(frame, viewportElement);
            frame = AddViewportSelectionOverlay(frame, viewportElement);
            frame = AddViewportStatusOverlay(frame, viewportElement);
        }

        if (options.Mode == BrowserSessionMode.Browser)
        {
            frame = AddTabLoadingIndicators(frame);
            frame = AddStatusBarLoadingIndicator(frame);
            frame = AddTabRailOverlay(frame);
        }

        frame = AddCommandPaletteOverlay(frame);
        return frame;
    }

    public void AdvanceAnimations(double elapsedSeconds)
    {
        lastTimeSeconds = Math.Max(lastTimeSeconds, elapsedSeconds);
        if (options.Mode == BrowserSessionMode.Browser)
        {
            tabRail.Advance(lastTimeSeconds);
        }

        PollAllTabSnapshots();
    }

    private void PollAllTabSnapshots()
    {
        foreach (TabModel tab in tabs)
        {
            tab.PollSnapshot();
        }
    }

    public bool HandleInput(WindowsUiInputEvent input)
    {
        if (input.Dpi > 0)
        {
            currentDpi = input.Dpi;
        }

        if (input.TimeSeconds > lastTimeSeconds)
        {
            lastTimeSeconds = input.TimeSeconds;
        }

        if (HandleWindowDrag(input))
        {
            return false;
        }

        if (commandPalette.IsOpen)
        {
            if (input.Kind == WindowsUiInputKind.KeyDown && input.Control && !input.Alt &&
                input.Key is WindowsUiKey.P or WindowsUiKey.K)
            {
                commandPalette.Close();
                return true;
            }

            return commandPalette.HandleInput(input, lastEditorLayout, clipboard, RefreshPaletteCommands);
        }

        if (options.Mode == BrowserSessionMode.Browser)
        {
            double scale = BrowserViewportController.DpiToScale(currentDpi);
            float dipX = (float)(input.ClientX / scale);
            float dipY = (float)(input.ClientY / scale);

            if (input.Kind == WindowsUiInputKind.PointerMoved)
            {
                if (tabRail.UpdatePointer(dipX, dipY, bodyBounds, lastTimeSeconds))
                {
                    return true;
                }
            }
            else if (input.Kind == WindowsUiInputKind.PointerLeft)
            {
                if (tabRail.OnPointerLeftWindow(lastTimeSeconds))
                {
                    return true;
                }
            }

            if (input.Kind is WindowsUiInputKind.PointerDown or WindowsUiInputKind.PointerUp or WindowsUiInputKind.PointerWheel &&
                tabRail.ContainsOverlayPoint(dipX, dipY, bodyBounds))
            {
                // Keep pointer interactions on the hover-expanded rail overlay from leaking into the web viewport.
                return false;
            }
        }

        if (HandleGlobalShortcuts(input))
        {
            return true;
        }

        TabModel? active = ActiveTab;
        if (active is null)
        {
            return false;
        }

        // Do not forward interactive input to hibernated or paused tabs.
        bool suppressViewportInput = active.LifecycleState is TabLifecycleState.Hibernated or TabLifecycleState.Paused;
        return viewport.ForwardInput(input, active.Worker, suppressViewportInput);
    }

    public void Activate(string? action)
    {
        if (string.IsNullOrWhiteSpace(action))
        {
            return;
        }

        if (action.StartsWith("palette-item:", StringComparison.Ordinal) &&
            int.TryParse(action["palette-item:".Length..], out int paletteIndex))
        {
            commandPalette.ExecuteAt(paletteIndex);
            return;
        }

        if (action.StartsWith("tab-select:", StringComparison.Ordinal) &&
            int.TryParse(action["tab-select:".Length..], out int selectIndex))
        {
            SelectTab(selectIndex);
            return;
        }

        if (action.StartsWith("tab-close:", StringComparison.Ordinal) &&
            int.TryParse(action["tab-close:".Length..], out int closeIndex))
        {
            CloseTab(closeIndex);
            return;
        }

        if (action.StartsWith("tab-hibernate:", StringComparison.Ordinal) &&
            int.TryParse(action["tab-hibernate:".Length..], out int hibernateIndex) &&
            hibernateIndex >= 0 && hibernateIndex < tabs.Count)
        {
            TabModel target = tabs[hibernateIndex];
            if (target.LifecycleState == TabLifecycleState.Hibernated)
            {
                target.Wake();
                if (hibernateIndex == activeTabIndex)
                {
                    viewport.ResetGeometryTracking();
                    viewport.SyncViewportGeometry(currentDpi, target.Worker);
                }
            }
            else
            {
                _ = HibernateTabAsync(target);
            }
            return;
        }

        switch (action)
        {
            case "open-palette":
                OpenCommandPalette();
                break;
            case "rail-toggle-pin":
                ToggleRailPin();
                break;
            case "tab-new":
                CreateTab(BrowserLaunchOptions.DefaultBrowserUrl, select: true);
                break;
            case "nav-back":
                ActiveTab?.Back();
                break;
            case "nav-forward":
                ActiveTab?.Forward();
                break;
            case "nav-reload":
                ActiveTab?.Reload();
                break;
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        Task[] disposals = tabs.Select(t => t.DisposeAsync().AsTask()).ToArray();
        tabs.Clear();

        if (disposals.Length > 0)
        {
            try
            {
                Task.WaitAll(disposals, TimeSpan.FromSeconds(2));
            }
            catch (AggregateException ex)
            {
                BrowserDiagnostics.LogWarning("Browser.Scene", "Tab disposal error during shutdown", ex);
            }
        }
    }

    private void DescribeHeaderBar(UiBuilder ui, bool isMaximized)
    {
        TabModel? active = ActiveTab;
        string headerTitle = active is null
            ? "ScratchGround Browser"
            : string.IsNullOrWhiteSpace(active.Url)
                ? active.Title
                : $"{active.Title}  —  {active.Url}";

        using (ui.OpenElement("header", new()
        {
            Layout = new(ElementDirection.Row, Padding: 6, Gap: 6)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(36)
            },
            Background = new(ChromeBg),
            Border = new(ChromeBorder, 1)
        }))
        {
            using (ui.OpenElement("header-drag-region", new()
            {
                Layout = new(ElementDirection.Row, Padding: 4)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Grow
                }
            }))
            {
                using (ui.OpenElement("header-title", new()
                {
                    Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fit },
                    Text = new(headerTitle, TitleStyle, Foreground)
                }))
                {
                }
            }

            using (ui.OpenElement("header-palette-btn", new()
            {
                Layout = new(ElementDirection.Row, Padding: 4)
                {
                    Width = ElementSize.Fixed(76),
                    Height = ElementSize.Fixed(24)
                },
                Background = new(ControlBg, 4),
                Interaction = new("open-palette", 4)
            }))
            {
                using (ui.OpenElement("header-palette-label", new()
                {
                    Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fit },
                    Text = new("Ctrl+P", ControlStyle, MutedForeground)
                }))
                {
                }
            }

            DescribeWindowControl(ui, "win-min", "_", "minimize");
            DescribeWindowControl(ui, "win-max", isMaximized ? "❐" : "□", "maximize");
            DescribeWindowControl(ui, "win-close", "×", "close");
        }
    }

    private static void DescribeWindowControl(UiBuilder ui, string id, string label, string action)
    {
        using (ui.OpenElement(id, new()
        {
            Layout = new(ElementDirection.Row, Padding: 4)
            {
                Width = ElementSize.Fixed(28),
                Height = ElementSize.Fixed(24)
            },
            Background = new(ControlBg, 4),
            Interaction = new(action, 4)
        }))
        {
            using (ui.OpenElement(id + "-label", new()
            {
                Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fit },
                Text = new(label, ControlStyle, Foreground)
            }))
            {
            }
        }
    }

    private void DescribeTabRail(UiBuilder ui)
    {
        using (ui.OpenElement("tab-rail", new()
        {
            Layout = new(ElementDirection.Column, Padding: 6, Gap: 6)
            {
                Width = ElementSize.Fixed(tabRail.LayoutWidthDips),
                Height = ElementSize.Grow
            },
            Background = new(RailBg),
            Border = new(ChromeBorder, 1)
        }))
        {
            if (tabRail.IsPinned)
            {
                DescribePinnedRailContents(ui);
            }
            else
            {
                DescribeCollapsedRailContents(ui);
            }
        }
    }

    private void DescribeCollapsedRailContents(UiBuilder ui)
    {
        using (ui.OpenElement("rail-pin", new()
        {
            Layout = new(ElementDirection.Row, Padding: 6)
            {
                Width = ElementSize.Fixed(32),
                Height = ElementSize.Fixed(28)
            },
            Background = new(ControlBg, 6),
            Interaction = new("rail-toggle-pin", 6)
        }))
        {
            using (ui.OpenElement("rail-pin-label", new()
            {
                Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fit },
                Text = new("»", ControlStyle, Foreground)
            }))
            {
            }
        }

        for (int i = 0; i < tabs.Count; i++)
        {
            TabModel tab = tabs[i];
            bool isActive = i == activeTabIndex;
            bool isLoading = tab.IsLoading;
            DrawColor bg = isActive ? RailActiveTabBg : RailTabBg;
            DrawColor textColor = isLoading
                ? RailLoadingAccent
                : tab.LifecycleState == TabLifecycleState.Hibernated
                    ? MutedForeground
                    : Foreground;
            DrawColor badgeBorder = StatusDotColor(tab);
            string glyph = isLoading ? GetSpinnerGlyph(lastTimeSeconds) : tab.Monogram;

            using (ui.OpenElement($"rail-tab-{tab.Id}", new()
            {
                Layout = new(ElementDirection.Row, Padding: 6)
                {
                    Width = ElementSize.Fixed(32),
                    Height = ElementSize.Fixed(32)
                },
                Background = new(bg, 6),
                Border = new(badgeBorder, isActive || isLoading ? 2 : 1, 6),
                Interaction = new($"tab-select:{i}", 6)
            }))
            {
                using (ui.OpenElement($"rail-tab-glyph-{tab.Id}", new()
                {
                    Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fit },
                    Text = new(glyph, ControlStyle, textColor)
                }))
                {
                }
            }
        }

        using (ui.OpenElement("rail-new-tab", new()
        {
            Layout = new(ElementDirection.Row, Padding: 6)
            {
                Width = ElementSize.Fixed(32),
                Height = ElementSize.Fixed(28)
            },
            Background = new(ControlBg, 6),
            Interaction = new("tab-new", 6)
        }))
        {
            using (ui.OpenElement("rail-new-tab-label", new()
            {
                Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fit },
                Text = new("+", ControlStyle, Foreground)
            }))
            {
            }
        }
    }

    private void DescribePinnedRailContents(UiBuilder ui)
    {
        using (ui.OpenElement("rail-header", new()
        {
            Layout = new(ElementDirection.Row, Gap: 6)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(28)
            }
        }))
        {
            using (ui.OpenElement("rail-new-tab", new()
            {
                Layout = new(ElementDirection.Row, Padding: 5)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(28)
                },
                Background = new(ControlBg, 6),
                Interaction = new("tab-new", 6)
            }))
            {
                using (ui.OpenElement("rail-new-tab-label", new()
                {
                    Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fit },
                    Text = new("+ New Tab", ControlStyle, Foreground)
                }))
                {
                }
            }

            using (ui.OpenElement("rail-pin", new()
            {
                Layout = new(ElementDirection.Row, Padding: 5)
                {
                    Width = ElementSize.Fixed(28),
                    Height = ElementSize.Fixed(28)
                },
                Background = new(ControlBg, 6),
                Interaction = new("rail-toggle-pin", 6)
            }))
            {
                using (ui.OpenElement("rail-pin-label", new()
                {
                    Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fit },
                    Text = new("«", ControlStyle, Foreground)
                }))
                {
                }
            }
        }

        for (int i = 0; i < tabs.Count; i++)
        {
            TabModel tab = tabs[i];
            bool isActive = i == activeTabIndex;
            bool isLoading = tab.IsLoading;
            DrawColor bg = isActive ? RailActiveTabBg : RailTabBg;
            DrawColor textColor = isLoading
                ? RailLoadingAccent
                : tab.LifecycleState == TabLifecycleState.Hibernated
                    ? MutedForeground
                    : Foreground;
            string tabLabel = FormatExpandedTabLabel(tab, lastTimeSeconds);

            using (ui.OpenElement($"rail-row-{tab.Id}", new()
            {
                Layout = new(ElementDirection.Row, Padding: 4, Gap: 4)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(34)
                },
                Background = new(bg, 6),
                Border = new(StatusDotColor(tab), isActive || isLoading ? 1.5f : 0.75f, 6)
            }))
            {
                using (ui.OpenElement($"rail-row-select-{tab.Id}", new()
                {
                    Layout = new(ElementDirection.Row, Padding: 4)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Grow
                    },
                    Interaction = new($"tab-select:{i}", 4)
                }))
                {
                    using (ui.OpenElement($"rail-row-title-{tab.Id}", new()
                    {
                        Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fit },
                        Text = new(tabLabel, ControlStyle, textColor)
                    }))
                    {
                    }
                }

                string hibGlyph = tab.LifecycleState == TabLifecycleState.Hibernated ? "☀" : "☾";
                using (ui.OpenElement($"rail-row-hib-{tab.Id}", new()
                {
                    Layout = new(ElementDirection.Row, Padding: 4)
                    {
                        Width = ElementSize.Fixed(24),
                        Height = ElementSize.Fixed(24)
                    },
                    Background = new(ControlBg, 4),
                    Interaction = new($"tab-hibernate:{i}", 4)
                }))
                {
                    using (ui.OpenElement($"rail-row-hib-label-{tab.Id}", new()
                    {
                        Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fit },
                        Text = new(hibGlyph, ControlStyle, MutedForeground)
                    }))
                    {
                    }
                }

                using (ui.OpenElement($"rail-row-close-{tab.Id}", new()
                {
                    Layout = new(ElementDirection.Row, Padding: 4)
                    {
                        Width = ElementSize.Fixed(24),
                        Height = ElementSize.Fixed(24)
                    },
                    Background = new(ControlBg, 4),
                    Interaction = new($"tab-close:{i}", 4)
                }))
                {
                    using (ui.OpenElement($"rail-row-close-label-{tab.Id}", new()
                    {
                        Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fit },
                        Text = new("×", ControlStyle, MutedForeground)
                    }))
                    {
                    }
                }
            }
        }
    }

    private ElementFrame AddTabRailOverlay(ElementFrame frame)
    {
        if (!tabRail.IsOverlayVisible || bodyBounds.Width < 100 || bodyBounds.Height < 80)
        {
            return frame;
        }

        var commands = frame.Commands.ToList();
        var sources = frame.CommandSources.ToList();
        var elements = frame.Elements.ToList();

        float width = tabRail.VisualWidthDips;
        var overlayRect = new DrawRect(bodyBounds.X, bodyBounds.Y, width, bodyBounds.Height);
        const string overlayPath = "root/body/tab-rail-overlay";

        commands.Add(new PushClipCommand(overlayRect));
        sources.Add(new DrawCommandSource(overlayPath));

        commands.Add(new RoundedRectangleCommand(overlayRect, 0f, RailOverlayBg));
        sources.Add(new DrawCommandSource(overlayPath));

        commands.Add(new RoundedBorderCommand(overlayRect, 0f, 1f, ChromeBorder));
        sources.Add(new DrawCommandSource(overlayPath));

        const float pad = 6f;
        float contentWidth = Math.Max(32f, width - pad * 2f);
        float y = overlayRect.Y + pad;

        // Top controls: + New Tab and Pin toggle
        const float pinWidth = 28f;
        var newTabRect = new DrawRect(overlayRect.X + pad, y, Math.Max(32f, contentWidth - pinWidth - 6f), 28f);
        var pinRect = new DrawRect(overlayRect.X + pad + contentWidth - pinWidth, y, pinWidth, 28f);

        AddOverlayButton(overlayPath + "/new-tab", "overlay-new-tab", "+ New Tab", "tab-new", newTabRect, ControlBg, Foreground);
        AddOverlayButton(overlayPath + "/pin", "overlay-pin", "»", "rail-toggle-pin", pinRect, ControlBg, Foreground);
        y += 34f;

        for (int i = 0; i < tabs.Count; i++)
        {
            TabModel tab = tabs[i];
            if (y + 34f > overlayRect.Bottom - pad)
            {
                break;
            }

            bool isActive = i == activeTabIndex;
            bool isLoading = tab.IsLoading;
            var rowRect = new DrawRect(overlayRect.X + pad, y, contentWidth, 34f);
            string rowPath = $"{overlayPath}/tab-{tab.Id}";
            DrawColor rowBg = isActive ? RailActiveTabBg : RailTabBg;
            DrawColor textColor = isLoading
                ? RailLoadingAccent
                : tab.LifecycleState == TabLifecycleState.Hibernated
                    ? MutedForeground
                    : Foreground;

            commands.Add(new RoundedRectangleCommand(rowRect, 6f, rowBg));
            sources.Add(new DrawCommandSource(rowPath));
            commands.Add(new RoundedBorderCommand(rowRect, 6f, isActive || isLoading ? 1.5f : 0.75f, StatusDotColor(tab)));
            sources.Add(new DrawCommandSource(rowPath));

            if (isLoading)
            {
                AppendIndeterminateBar(commands, sources, rowPath + "/loading", rowRect, lastTimeSeconds, barHeight: 2.5f, atBottom: true, horizontalInset: 4f);
            }

            var closeRect = new DrawRect(rowRect.Right - 28f, rowRect.Y + 5f, 24f, 24f);
            var hibRect = new DrawRect(closeRect.X - 28f, rowRect.Y + 5f, 24f, 24f);
            var selectRect = new DrawRect(rowRect.X + 4f, rowRect.Y + 2f, Math.Max(20f, hibRect.X - rowRect.X - 8f), 30f);

            string tabLabel = FormatExpandedTabLabel(tab, lastTimeSeconds);

            commands.Add(new TextBoxCommand(
                tabLabel,
                ControlStyle,
                new DrawRect(selectRect.X + 6f, selectRect.Y + 7f, Math.Max(10f, selectRect.Width - 10f), 18f),
                false,
                textColor));
            sources.Add(new DrawCommandSource(rowPath));

            elements.Add(new ArrangedElement(
                rowPath + "/select",
                $"overlay-tab-select-{tab.Id}",
                selectRect,
                new ElementOptions { Interaction = new($"tab-select:{i}", 4f) }));

            string hibGlyph = tab.LifecycleState == TabLifecycleState.Hibernated ? "☀" : "☾";
            AddOverlayButton(rowPath + "/hib", $"overlay-tab-hib-{tab.Id}", hibGlyph, $"tab-hibernate:{i}", hibRect, ControlBg, MutedForeground);
            AddOverlayButton(rowPath + "/close", $"overlay-tab-close-{tab.Id}", "×", $"tab-close:{i}", closeRect, ControlBg, MutedForeground);

            y += 40f;
        }

        commands.Add(new PopClipCommand());
        sources.Add(new DrawCommandSource(overlayPath));

        return frame with
        {
            Commands = Array.AsReadOnly(commands.ToArray()),
            CommandSources = Array.AsReadOnly(sources.ToArray()),
            Elements = Array.AsReadOnly(elements.ToArray())
        };

        void AddOverlayButton(string path, string id, string label, string action, DrawRect rect, DrawColor bg, DrawColor fg)
        {
            commands.Add(new RoundedRectangleCommand(rect, 4f, bg));
            sources.Add(new DrawCommandSource(path));
            commands.Add(new TextBoxCommand(
                label,
                ControlStyle,
                new DrawRect(rect.X + 6f, rect.Y + 5f, Math.Max(8f, rect.Width - 12f), Math.Max(8f, rect.Height - 8f)),
                false,
                fg));
            sources.Add(new DrawCommandSource(path));
            elements.Add(new ArrangedElement(path, id, rect, new ElementOptions { Interaction = new(action, 4f) }));
        }
    }

    private static DrawColor StatusDotColor(TabModel tab)
    {
        if (tab.IsLoading)
        {
            return RailLoadingAccent;
        }

        return tab.LifecycleState switch
        {
            TabLifecycleState.Paused => RailPausedDot,
            TabLifecycleState.Hibernated => RailHibernatedDot,
            _ => RailLiveDot
        };
    }

    internal static string GetSpinnerGlyph(double timeSeconds)
    {
        int index = (int)Math.Floor(Math.Max(0.0, timeSeconds) * 10.0) % LoadingSpinnerFrames.Length;
        return LoadingSpinnerFrames[index];
    }

    internal static string FormatExpandedTabLabel(TabModel tab, double timeSeconds)
    {
        if (tab.IsLoading)
        {
            string title = string.IsNullOrWhiteSpace(tab.Title) || tab.Title == "New Tab"
                ? "Navigating…"
                : tab.Title;
            return $"{GetSpinnerGlyph(timeSeconds)} {title}";
        }

        string suffix = tab.LifecycleState switch
        {
            TabLifecycleState.Paused => " [Paused]",
            TabLifecycleState.Hibernated => " [Sleep]",
            _ => string.Empty
        };

        return tab.Title + suffix;
    }

    internal static string FormatStatusBarText(TabModel? tab, double timeSeconds)
    {
        if (tab is null)
        {
            return "Ready";
        }

        if (tab.IsLoading)
        {
            string status = !string.IsNullOrWhiteSpace(tab.NavigationStatus)
                ? tab.NavigationStatus!
                : string.IsNullOrWhiteSpace(tab.Url)
                    ? "Navigating…"
                    : $"Navigating to {tab.Url}…";
            return $"{GetSpinnerGlyph(timeSeconds)} {status}";
        }

        if (!string.IsNullOrWhiteSpace(tab.ErrorMessage))
        {
            return $"⚠ Load error: {tab.ErrorMessage}";
        }

        if (tab.LifecycleState == TabLifecycleState.Paused)
        {
            return "⏸ Tab paused in memory — Ctrl+P to Resume";
        }

        if (tab.LifecycleState == TabLifecycleState.Hibernated)
        {
            return "☾ Tab hibernated — select or reload to wake";
        }

        return string.IsNullOrWhiteSpace(tab.Url) ? "Ready" : tab.Url;
    }

    internal static DrawRect ComputeIndeterminateBarSegment(
        DrawRect container,
        double timeSeconds,
        float barHeight = 2.5f,
        bool atBottom = true,
        float horizontalInset = 0f)
    {
        float trackX = container.X + horizontalInset;
        float trackWidth = Math.Max(4f, container.Width - horizontalInset * 2f);
        float segmentWidth = Math.Clamp(trackWidth * 0.34f, 8f, trackWidth);
        double phase = (Math.Max(0.0, timeSeconds) * 1.15) % 1.0;
        // Sweep cleanly back and forth across the track using a smooth ping-pong wave.
        double pingPong = phase < 0.5 ? phase * 2.0 : (1.0 - phase) * 2.0;
        float travel = Math.Max(0f, trackWidth - segmentWidth);
        float segX = trackX + (float)(travel * pingPong);
        float segY = atBottom ? container.Bottom - barHeight : container.Y;
        return new DrawRect(segX, segY, segmentWidth, barHeight);
    }

    private static void AppendIndeterminateBar(
        List<DrawCommand> commands,
        List<DrawCommandSource> sources,
        string path,
        DrawRect container,
        double timeSeconds,
        float barHeight,
        bool atBottom,
        float horizontalInset = 0f)
    {
        if (container.Width <= horizontalInset * 2f + 4f || container.Height < barHeight)
        {
            return;
        }

        float trackX = container.X + horizontalInset;
        float trackWidth = container.Width - horizontalInset * 2f;
        float y = atBottom ? container.Bottom - barHeight : container.Y;
        var trackRect = new DrawRect(trackX, y, trackWidth, barHeight);
        DrawRect segmentRect = ComputeIndeterminateBarSegment(container, timeSeconds, barHeight, atBottom, horizontalInset);

        commands.Add(new RoundedRectangleCommand(trackRect, barHeight * 0.5f, RailLoadingTrack));
        sources.Add(new DrawCommandSource(path + "/track"));
        commands.Add(new RoundedRectangleCommand(segmentRect, barHeight * 0.5f, RailLoadingAccent));
        sources.Add(new DrawCommandSource(path + "/segment"));
    }

    private void DescribeStatusBar(UiBuilder ui)
    {
        TabModel? active = ActiveTab;
        string statusText = FormatStatusBarText(active, lastTimeSeconds);
        DrawColor statusColor = active switch
        {
            { IsLoading: true } => RailLoadingAccent,
            { ErrorMessage: not null } => StatusErrorForeground,
            { LifecycleState: TabLifecycleState.Paused } => RailPausedDot,
            _ => MutedForeground
        };

        string metaText = active?.IsLoading == true
            ? "Navigating…"
            : $"{tabs.Count} {(tabs.Count == 1 ? "tab" : "tabs")}  •  Ctrl+P";
        DrawColor metaColor = active?.IsLoading == true ? RailLoadingAccent : MutedForeground;

        using (ui.OpenElement("status-bar", new()
        {
            Layout = new(ElementDirection.Row, Padding: 4, Gap: 8)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(24)
            },
            Background = new(ChromeBg),
            Border = new(ChromeBorder, 1)
        }))
        {
            using (ui.OpenElement("status-bar-text", new()
            {
                Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fit },
                Text = new(statusText, StatusStyle, statusColor)
            }))
            {
            }

            using (ui.OpenElement("status-bar-meta", new()
            {
                Layout = new() { Width = ElementSize.Fit, Height = ElementSize.Fit },
                Text = new(metaText, StatusStyle, metaColor)
            }))
            {
            }
        }
    }

    private ElementFrame AddTabLoadingIndicators(ElementFrame frame)
    {
        if (!tabs.Any(t => t.IsLoading))
        {
            return frame;
        }

        List<DrawCommand>? commands = null;
        List<DrawCommandSource>? sources = null;

        foreach (TabModel tab in tabs)
        {
            if (!tab.IsLoading)
            {
                continue;
            }

            string targetId = tabRail.IsPinned ? $"rail-row-{tab.Id}" : $"rail-tab-{tab.Id}";
            ArrangedElement? element = frame.Elements.FirstOrDefault(e => e.Id == targetId);
            if (element is null)
            {
                continue;
            }

            commands ??= frame.Commands.ToList();
            sources ??= frame.CommandSources.ToList();
            AppendIndeterminateBar(
                commands,
                sources,
                element.Path + "/loading",
                element.Bounds,
                lastTimeSeconds,
                barHeight: 2.5f,
                atBottom: true,
                horizontalInset: 3f);
        }

        if (commands is null || sources is null)
        {
            return frame;
        }

        return frame with
        {
            Commands = Array.AsReadOnly(commands.ToArray()),
            CommandSources = Array.AsReadOnly(sources.ToArray())
        };
    }

    private ElementFrame AddStatusBarLoadingIndicator(ElementFrame frame)
    {
        if (ActiveTab?.IsLoading != true)
        {
            return frame;
        }

        ArrangedElement? statusBar = frame.Elements.FirstOrDefault(e => e.Id == "status-bar");
        if (statusBar is null)
        {
            return frame;
        }

        var commands = frame.Commands.ToList();
        var sources = frame.CommandSources.ToList();
        AppendIndeterminateBar(
            commands,
            sources,
            statusBar.Path + "/loading",
            statusBar.Bounds,
            lastTimeSeconds,
            barHeight: 2f,
            atBottom: false,
            horizontalInset: 0f);

        return frame with
        {
            Commands = Array.AsReadOnly(commands.ToArray()),
            CommandSources = Array.AsReadOnly(sources.ToArray())
        };
    }

    private void DescribeViewport(UiBuilder ui)
    {
        TabModel? active = ActiveTab;
        PixelImage? frame = active?.DisplayFrame;

        using (ui.OpenElement("web-viewport", new()
        {
            Layout = new()
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Grow
            },
            Background = new(ViewportBg),
            Image = frame is not null ? new ElementImage(frame) : null
        }))
        {
        }
    }

    private ElementFrame AddViewportDisplayCommandsOverlay(ElementFrame frame, ArrangedElement viewportElement)
    {
        TabModel? active = ActiveTab;
        IReadOnlyList<DrawCommand>? pageCommands = active?.DisplayCommands;
        if (pageCommands is null || pageCommands.Count == 0 ||
            viewportElement.Bounds.Width <= 0 || viewportElement.Bounds.Height <= 0)
        {
            return frame;
        }

        var commands = frame.Commands.ToList();
        var sources = frame.CommandSources.ToList();
        string path = viewportElement.Path + "/page-display-list";
        DrawRect bounds = viewportElement.Bounds;

        commands.Add(new PushClipCommand(bounds));
        sources.Add(new DrawCommandSource(path));

        for (int i = 0; i < pageCommands.Count; i++)
        {
            commands.Add(TranslateDrawCommand(pageCommands[i], bounds.X, bounds.Y));
            sources.Add(new DrawCommandSource(path));
        }

        commands.Add(new PopClipCommand());
        sources.Add(new DrawCommandSource(path));

        return frame with
        {
            Commands = Array.AsReadOnly(commands.ToArray()),
            CommandSources = Array.AsReadOnly(sources.ToArray())
        };
    }

    private ElementFrame AddViewportSelectionOverlay(ElementFrame frame, ArrangedElement viewportElement)
    {
        TabModel? active = ActiveTab;
        if (active is null || active.SelectionRects.Count == 0 ||
            viewportElement.Bounds.Width <= 0 || viewportElement.Bounds.Height <= 0)
        {
            return frame;
        }

        var commands = frame.Commands.ToList();
        var sources = frame.CommandSources.ToList();
        string path = viewportElement.Path + "/text-selection";
        DrawRect bounds = viewportElement.Bounds;

        commands.Add(new PushClipCommand(bounds));
        sources.Add(new DrawCommandSource(path));

        foreach (BrowserSelectionRect sel in active.SelectionRects)
        {
            if (sel.Width <= 0 || sel.Height <= 0)
            {
                continue;
            }

            var rect = new DrawRect(bounds.X + sel.X, bounds.Y + sel.Y, sel.Width, sel.Height);
            commands.Add(new RoundedRectangleCommand(rect, 2f, SelectionHighlightFill));
            sources.Add(new DrawCommandSource(path));
        }

        commands.Add(new PopClipCommand());
        sources.Add(new DrawCommandSource(path));

        return frame with
        {
            Commands = Array.AsReadOnly(commands.ToArray()),
            CommandSources = Array.AsReadOnly(sources.ToArray())
        };
    }

    internal static DrawCommand TranslateDrawCommand(DrawCommand command, float dx, float dy)
    {
        if (dx == 0f && dy == 0f)
        {
            return command;
        }

        return command switch
        {
            RoundedRectangleCommand r => r with { Bounds = OffsetRect(r.Bounds, dx, dy) },
            RoundedBorderCommand b => b with { Bounds = OffsetRect(b.Bounds, dx, dy) },
            LineSegmentCommand l => l with { StartX = l.StartX + dx, StartY = l.StartY + dy, EndX = l.EndX + dx, EndY = l.EndY + dy },
            EllipseCommand e => e with { Bounds = OffsetRect(e.Bounds, dx, dy) },
            ImageCommand img => img with { Bounds = OffsetRect(img.Bounds, dx, dy) },
            TextBoxCommand t => t with { Bounds = OffsetRect(t.Bounds, dx, dy) },
            PushClipCommand c => c with { Bounds = OffsetRect(c.Bounds, dx, dy) },
            PathCommand p => p with { Figures = OffsetPathFigures(p.Figures, dx, dy) },
            _ => command
        };
    }

    private static DrawRect OffsetRect(DrawRect r, float dx, float dy) => new(r.X + dx, r.Y + dy, r.Width, r.Height);

    private static IReadOnlyList<PathFigure> OffsetPathFigures(IReadOnlyList<PathFigure> figures, float dx, float dy)
    {
        var result = new PathFigure[figures.Count];
        for (int i = 0; i < figures.Count; i++)
        {
            PathFigure f = figures[i];
            var segs = new PathSegment[f.Segments.Count];
            for (int j = 0; j < f.Segments.Count; j++)
            {
                segs[j] = f.Segments[j] switch
                {
                    LineToSegment ls => new LineToSegment(ls.X + dx, ls.Y + dy),
                    QuadraticBezierToSegment qs => new QuadraticBezierToSegment(qs.ControlX + dx, qs.ControlY + dy, qs.EndX + dx, qs.EndY + dy),
                    CubicBezierToSegment cs => new CubicBezierToSegment(cs.Control1X + dx, cs.Control1Y + dy, cs.Control2X + dx, cs.Control2Y + dy, cs.EndX + dx, cs.EndY + dy),
                    ArcToSegment a => a with { EndX = a.EndX + dx, EndY = a.EndY + dy },
                    _ => f.Segments[j]
                };
            }

            result[i] = new PathFigure(new DrawPoint(f.Start.X + dx, f.Start.Y + dy), segs, f.IsClosed);
        }

        return result;
    }

    private ElementFrame AddViewportStatusOverlay(ElementFrame frame, ArrangedElement viewportElement)
    {
        TabModel? active = ActiveTab;
        if (active is null)
        {
            return frame;
        }

        bool showTopProgressBar = active.IsLoading && viewportElement.Bounds.Width >= 40 && viewportElement.Bounds.Height >= 8;

        string? bannerText = null;
        DrawColor bannerColor = BannerBg;
        DrawColor bannerForeground = MutedForeground;

        if (!string.IsNullOrWhiteSpace(active.ErrorMessage))
        {
            bannerText = $"⚠ Load error: {active.ErrorMessage}";
            bannerColor = ErrorBannerBg;
            bannerForeground = Foreground;
        }
        else if (options.Mode == BrowserSessionMode.Minimal)
        {
            // Minimal mode has no permanent status bar, so show a floating pill when navigating, paused, or hibernated.
            if (active.IsLoading)
            {
                bannerText = FormatStatusBarText(active, lastTimeSeconds);
                bannerForeground = RailLoadingAccent;
            }
            else if (active.LifecycleState == TabLifecycleState.Paused)
            {
                bannerText = "⏸ Tab paused in memory — open Command Palette (Ctrl+P) to Resume";
            }
            else if (active.LifecycleState == TabLifecycleState.Hibernated)
            {
                bannerText = "☾ Tab hibernated — select or reload to wake";
            }
        }

        bool showBanner = bannerText is not null && viewportElement.Bounds.Width >= 120 && viewportElement.Bounds.Height >= 40;
        if (!showTopProgressBar && !showBanner)
        {
            return frame;
        }

        var commands = frame.Commands.ToList();
        var sources = frame.CommandSources.ToList();

        if (showTopProgressBar)
        {
            AppendIndeterminateBar(
                commands,
                sources,
                viewportElement.Path + "/loading-bar",
                viewportElement.Bounds,
                lastTimeSeconds,
                barHeight: 3f,
                atBottom: false,
                horizontalInset: 0f);
        }

        if (showBanner && bannerText is not null)
        {
            string path = viewportElement.Path + "/status-banner";
            float bannerHeight = 28f;
            var rect = new DrawRect(
                viewportElement.Bounds.X + 12f,
                viewportElement.Bounds.Bottom - bannerHeight - 12f,
                Math.Min(viewportElement.Bounds.Width - 24f, 640f),
                bannerHeight);

            commands.Add(new RoundedRectangleCommand(rect, 6f, bannerColor));
            sources.Add(new DrawCommandSource(path));
            commands.Add(new TextBoxCommand(
                bannerText,
                StatusStyle,
                new DrawRect(rect.X + 10f, rect.Y + 6f, rect.Width - 20f, rect.Height - 10f),
                false,
                bannerForeground));
            sources.Add(new DrawCommandSource(path));
        }

        return frame with
        {
            Commands = Array.AsReadOnly(commands.ToArray()),
            CommandSources = Array.AsReadOnly(sources.ToArray())
        };
    }

    private ElementFrame AddCommandPaletteOverlay(ElementFrame frame)
    {
        if (!commandPalette.IsOpen)
        {
            return frame;
        }

        ArrangedElement? root = frame.Elements.FirstOrDefault(e => e.Id == "root");
        if (root is null || root.Bounds.Width < 240 || root.Bounds.Height < 160)
        {
            return frame;
        }

        var commands = frame.Commands.ToList();
        var sources = frame.CommandSources.ToList();
        var elements = frame.Elements.ToList();

        float modalWidth = Math.Min(560f, root.Bounds.Width - 48f);
        int visibleCount = Math.Min(CommandPaletteState.MaxVisibleResults, commandPalette.FilteredCommands.Count);
        const float padding = 12f;
        const float inputHeight = 36f;
        const float rowHeight = 44f;
        const float rowGap = 4f;
        float listHeight = visibleCount > 0 ? visibleCount * rowHeight + (visibleCount - 1) * rowGap : 36f;
        float modalHeight = padding * 2f + inputHeight + 10f + listHeight;
        float modalX = root.Bounds.X + (root.Bounds.Width - modalWidth) / 2f;
        float modalY = root.Bounds.Y + Math.Min(72f, Math.Max(20f, (root.Bounds.Height - modalHeight) * 0.18f));

        var modalRect = new DrawRect(modalX, modalY, modalWidth, modalHeight);
        var inputRect = new DrawRect(modalX + padding, modalY + padding, modalWidth - padding * 2f, inputHeight);
        commandPalette.UpdateBounds(modalRect, inputRect, lastEditorLayout);

        const string overlayPath = "root/command-palette";
        commands.Add(new RoundedRectangleCommand(root.Bounds, 0f, ScrimColor));
        sources.Add(new DrawCommandSource(overlayPath));

        commands.Add(new RoundedRectangleCommand(modalRect, 10f, PaletteCardBg));
        sources.Add(new DrawCommandSource(overlayPath));

        commands.Add(new RoundedBorderCommand(modalRect, 10f, 1f, PaletteBorder));
        sources.Add(new DrawCommandSource(overlayPath));

        commands.Add(new TextEditorCommand(inputRect, commandPalette.Editor.Snapshot(commandPalette.CaretVisible)));
        sources.Add(new DrawCommandSource(overlayPath + "/input"));

        float rowY = inputRect.Bottom + 10f;
        if (visibleCount == 0)
        {
            commands.Add(new TextBoxCommand(
                "No matching commands — type a URL to navigate",
                PaletteSubtitleStyle,
                new DrawRect(modalX + padding + 6f, rowY + 8f, modalWidth - padding * 2f - 12f, 20f),
                false,
                MutedForeground));
            sources.Add(new DrawCommandSource(overlayPath + "/empty"));
        }
        else
        {
            for (int i = 0; i < visibleCount; i++)
            {
                PaletteCommand item = commandPalette.FilteredCommands[i];
                var rowRect = new DrawRect(modalX + padding, rowY, modalWidth - padding * 2f, rowHeight);
                string rowPath = $"{overlayPath}/item-{i}";

                if (i == commandPalette.SelectedIndex)
                {
                    commands.Add(new RoundedRectangleCommand(rowRect, 6f, PaletteSelectedRowBg));
                    sources.Add(new DrawCommandSource(rowPath));
                }

                float shortcutReserve = string.IsNullOrEmpty(item.ShortcutHint) ? 0f : 78f;
                commands.Add(new TextBoxCommand(
                    item.Title,
                    PaletteTitleStyle,
                    new DrawRect(rowRect.X + 10f, rowRect.Y + 5f, rowRect.Width - 20f - shortcutReserve, 18f),
                    false,
                    Foreground));
                sources.Add(new DrawCommandSource(rowPath));

                if (!string.IsNullOrEmpty(item.Subtitle))
                {
                    commands.Add(new TextBoxCommand(
                        item.Subtitle,
                        PaletteSubtitleStyle,
                        new DrawRect(rowRect.X + 10f, rowRect.Y + 23f, rowRect.Width - 20f - shortcutReserve, 16f),
                        false,
                        MutedForeground));
                    sources.Add(new DrawCommandSource(rowPath));
                }

                if (!string.IsNullOrEmpty(item.ShortcutHint))
                {
                    commands.Add(new TextBoxCommand(
                        item.ShortcutHint,
                        PaletteSubtitleStyle,
                        new DrawRect(rowRect.Right - shortcutReserve, rowRect.Y + 13f, shortcutReserve - 10f, 18f),
                        false,
                        MutedForeground));
                    sources.Add(new DrawCommandSource(rowPath));
                }

                elements.Add(new ArrangedElement(
                    rowPath,
                    $"palette-item-{i}",
                    rowRect,
                    new ElementOptions { Interaction = new($"palette-item:{i}", 6f) }));

                rowY += rowHeight + rowGap;
            }
        }

        return frame with
        {
            Commands = Array.AsReadOnly(commands.ToArray()),
            CommandSources = Array.AsReadOnly(sources.ToArray()),
            Elements = Array.AsReadOnly(elements.ToArray())
        };
    }

    private bool HandleWindowDrag(WindowsUiInputEvent input)
    {
        switch (input.Kind)
        {
            case WindowsUiInputKind.PointerDown when input.Button == WindowsUiPointerButton.Primary:
                bool onHeader = headerDragPath is not null &&
                                input.ElementPath is not null &&
                                (input.ElementPath == headerDragPath || input.ElementPath.StartsWith(headerDragPath + "/", StringComparison.Ordinal));
                bool minimalAltDrag = options.Mode == BrowserSessionMode.Minimal && input.Alt;

                if (onHeader || minimalAltDrag)
                {
                    draggingWindow = true;
                    lastDragX = input.ClientX;
                    lastDragY = input.ClientY;
                    return true;
                }

                return false;

            case WindowsUiInputKind.PointerMoved when draggingWindow:
                int dx = input.ClientX - lastDragX;
                int dy = input.ClientY - lastDragY;
                if (moveWindowByPixels(dx, dy))
                {
                    return true;
                }

                lastDragX = input.ClientX;
                lastDragY = input.ClientY;
                return true;

            case WindowsUiInputKind.PointerUp when draggingWindow:
            case WindowsUiInputKind.PointerCaptureLost when draggingWindow:
                draggingWindow = false;
                return true;

            default:
                return false;
        }
    }

    private bool HandleGlobalShortcuts(WindowsUiInputEvent input)
    {
        if (input.Kind != WindowsUiInputKind.KeyDown || input.Key is not { } key)
        {
            return false;
        }

        if (input.Control && !input.Alt)
        {
            switch (key)
            {
                case WindowsUiKey.C:
                    if (!string.IsNullOrEmpty(ActiveTab?.SelectedText))
                    {
                        clipboard?.TryWriteText(ActiveTab.SelectedText);
                        return true;
                    }
                    return false;
                case WindowsUiKey.P:
                case WindowsUiKey.K:
                    OpenCommandPalette();
                    return true;
                case WindowsUiKey.L:
                    OpenCommandPalette(ActiveTab?.Url, selectAll: true);
                    return true;
                case WindowsUiKey.R:
                    ActiveTab?.Reload();
                    return true;
                case WindowsUiKey.T when options.Mode == BrowserSessionMode.Browser:
                    CreateTab(BrowserLaunchOptions.DefaultBrowserUrl, select: true);
                    return true;
                case WindowsUiKey.W:
                    if (activeTabIndex >= 0)
                    {
                        CloseTab(activeTabIndex);
                    }
                    return true;
            }
        }

        if (input.Alt && !input.Control)
        {
            switch (key)
            {
                case WindowsUiKey.Left:
                    ActiveTab?.Back();
                    return true;
                case WindowsUiKey.Right:
                    ActiveTab?.Forward();
                    return true;
            }
        }

        return false;
    }

    private static async Task DisposeTabInBackgroundAsync(TabModel tab)
    {
        try
        {
            await tab.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            BrowserDiagnostics.LogWarning("Browser.Scene", $"Background tab disposal error ({tab.Url})", ex);
        }
    }
}
