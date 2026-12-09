using ScratchGround;
using ScratchGround.Browser.Ladybird.Engine;
using ScratchGround.Browser.Ladybird.Native;
using ScratchGround.Browser.Ladybird.Tabs;

namespace ScratchGround.Browser.Ladybird;

internal sealed class LadybirdBrowserScene : IDisposable
{
    private static readonly DrawColor SurfaceBg = new(0.08f, 0.09f, 0.11f);
    private static readonly DrawColor ChromeBg = new(0.11f, 0.12f, 0.15f);
    private static readonly DrawColor ChromeBorder = new(0.19f, 0.21f, 0.26f);
    private static readonly DrawColor ControlBg = new(0.16f, 0.18f, 0.23f);
    private static readonly DrawColor ViewportBg = new(0.10f, 0.11f, 0.14f);
    private static readonly DrawColor RailBg = new(0.10f, 0.11f, 0.14f);
    private static readonly DrawColor RailOverlayBg = new(0.09f, 0.10f, 0.14f, 0.84f);
    private static readonly DrawColor RailActiveTabBg = new(0.19f, 0.27f, 0.40f);
    private static readonly DrawColor RailOverlayActiveTabBg = new(0.20f, 0.30f, 0.46f, 0.90f);
    private static readonly DrawColor RailTabBg = new(0.14f, 0.15f, 0.19f);
    private static readonly DrawColor RailOverlayTabBg = new(0.14f, 0.16f, 0.21f, 0.78f);
    private static readonly DrawColor RailLiveBorder = new(0.32f, 0.78f, 0.55f);
    private static readonly DrawColor RailInactiveBorder = new(0.26f, 0.30f, 0.38f);
    private static readonly DrawColor RailLoadingAccent = new(0.30f, 0.68f, 1.00f);
    private static readonly DrawColor RailLoadingTrack = new(0.18f, 0.25f, 0.36f);
    private static readonly DrawColor Foreground = new(0.92f, 0.94f, 0.97f);
    private static readonly DrawColor MutedForeground = new(0.66f, 0.70f, 0.78f);
    private static readonly DrawColor AccentForeground = new(0.45f, 0.76f, 1.00f);

    private static readonly string[] LoadingSpinnerFrames = ["⠋", "⠙", "⠹", "⠸", "⠼", "⠴", "⠦", "⠧", "⠇", "⠏"];

    private static readonly TextStyle ControlStyle = new("Segoe UI", 12f);
    private static readonly TextStyle AddressStyle = new("Segoe UI", 13f);
    private static readonly TextStyle StatusStyle = new("Segoe UI", 11f);

    private const float ResizeBorderDips = 6f;
    private const float MinWindowWidthDips = 480f;
    private const float MinWindowHeightDips = 320f;

    private readonly LadybirdEngineHost engine;
    private readonly ITextClipboard clipboard;
    private readonly Func<ScreenPixelRect> getWindowBounds;
    private readonly Func<bool> isWindowMaximized;
    private readonly Func<ScreenPixelRect, bool> setWindowBounds;
    private readonly Action toggleMaximize;
    private readonly Action capturePointer;
    private readonly Action releasePointerCapture;
    private readonly Action requestInvalidate;
    private readonly Action<UiCursor?> setCursorOverride;
    private readonly string defaultNewTabUrl;

    private readonly List<LadybirdTab> tabs = [];
    private readonly Stack<string> closedTabUrls = new();
    private readonly TabRailState tabRail = new();
    private int nextTabId = 1;
    private int activeTabIndex = -1;

    private TextEditor addressEditor;
    private bool addressBarFocused;
    private bool caretVisible = true;
    private string lastSyncedUrl = string.Empty;
    private DrawRect toolbarBounds;
    private DrawRect headerDragBounds;
    private DrawRect addressBarBounds;
    private DrawRect bodyBounds;
    private DrawRect viewportBounds;
    private ITextEditorLayout? lastEditorLayout;

    private bool draggingWindow;
    private WindowResizeEdge activeResizeEdge;
    private WindowResizeEdge hoverResizeEdge;
    private ScreenPixelRect interactionStartBounds;
    private int interactionStartScreenX;
    private int interactionStartScreenY;
    private double lastHeaderClickTime = -1;

    private uint currentDpi;
    private double lastTimeSeconds;
    private int currentViewportDeviceWidth;
    private int currentViewportDeviceHeight;
    private double currentViewportScale;

    private int activeMouseButtons;
    private double lastPrimaryDownTime;
    private int lastPrimaryDownX;
    private int lastPrimaryDownY;
    private int primaryClickCount;
    private bool disposed;

    public LadybirdBrowserScene(
        LaunchOptions options,
        LadybirdRuntimeConfig runtimeConfig,
        ITextClipboard clipboard,
        Func<ScreenPixelRect> getWindowBounds,
        Func<bool> isWindowMaximized,
        Func<ScreenPixelRect, bool> setWindowBounds,
        Action toggleMaximize,
        Action capturePointer,
        Action releasePointerCapture,
        Action requestInvalidate,
        Action<UiCursor?>? setCursorOverride = null,
        uint initialDpi = 96)
    {
        this.clipboard = clipboard;
        this.getWindowBounds = getWindowBounds;
        this.isWindowMaximized = isWindowMaximized;
        this.setWindowBounds = setWindowBounds;
        this.toggleMaximize = toggleMaximize;
        this.capturePointer = capturePointer;
        this.releasePointerCapture = releasePointerCapture;
        this.requestInvalidate = requestInvalidate;
        this.setCursorOverride = setCursorOverride ?? (_ => { });
        defaultNewTabUrl = options.StartUrl;
        currentDpi = initialDpi > 0 ? initialDpi : 96;

        addressEditor = CreateAddressEditor(options.StartUrl);
        lastSyncedUrl = options.StartUrl;

        double scale = DpiToScale(currentDpi);
        currentViewportDeviceWidth = Math.Max(1, (int)Math.Round(Math.Max(200, options.WidthDips - TabRailState.CollapsedWidthDips) * scale));
        currentViewportDeviceHeight = Math.Max(1, (int)Math.Round(Math.Max(200, options.HeightDips - 62) * scale));
        currentViewportScale = scale;

        engine = new LadybirdEngineHost(runtimeConfig, options.TemporaryProfile);
        CreateTab(options.StartUrl, select: true);
    }

    public LadybirdTab? ActiveTab => activeTabIndex >= 0 && activeTabIndex < tabs.Count ? tabs[activeTabIndex] : null;

    public bool HasFocusedTextEditor => addressBarFocused;

    public bool HasActiveAnimations => tabRail.IsAnimating || tabs.Any(tab => tab.IsLoading);

    public void AdvanceAnimations(double elapsedSeconds)
    {
        lastTimeSeconds = Math.Max(lastTimeSeconds, elapsedSeconds);
        tabRail.Advance(lastTimeSeconds);
    }

    public IReadOnlyList<ElementDescription> Describe(bool isMaximized, ITextLayoutMeasurer layout)
    {
        lastEditorLayout = layout as ITextEditorLayout;
        PollAllTabs();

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
            DescribeToolbar(ui, isMaximized);

            using (ui.OpenElement("body", new()
            {
                Layout = new(ElementDirection.Row)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Grow
                }
            }))
            {
                DescribeTabRail(ui);
                DescribeViewport(ui);
            }

            DescribeStatusBar(ui);
        }

        return ui.Complete();
    }

    public ElementFrame PresentFrame(ElementFrame frame)
    {
        toolbarBounds = frame.Elements.FirstOrDefault(e => e.Id == "toolbar")?.Bounds ?? default;
        headerDragBounds = frame.Elements.FirstOrDefault(e => e.Id == "header-drag-region")?.Bounds ?? default;

        ArrangedElement? bodyElement = frame.Elements.FirstOrDefault(e => e.Id == "body");
        if (bodyElement is not null)
        {
            bodyBounds = bodyElement.Bounds;
        }

        ArrangedElement? addrElement = frame.Elements.FirstOrDefault(e => e.Id == "address-bar");
        if (addrElement is not null)
        {
            addressBarBounds = addrElement.Bounds;
            if (lastEditorLayout is not null && addressBarBounds.Width > 0 && addressBarBounds.Height > 0)
            {
                addressEditor.SetBounds(addressBarBounds, lastEditorLayout);
            }
        }

        ArrangedElement? vpElement = frame.Elements.FirstOrDefault(e => e.Id == "viewport");
        if (vpElement is not null)
        {
            viewportBounds = vpElement.Bounds;
            SyncActiveTabGeometry();
        }

        if (addrElement is not null && addressBarBounds.Width > 0 && addressBarBounds.Height > 0)
        {
            var commands = new List<DrawCommand>(frame.Commands.Count + 1);
            var sources = new List<DrawCommandSource>(frame.CommandSources.Count + 1);
            commands.AddRange(frame.Commands);
            sources.AddRange(frame.CommandSources);

            commands.Add(new TextEditorCommand(addressBarBounds, addressEditor.Snapshot(addressBarFocused && caretVisible)));
            sources.Add(new DrawCommandSource(addrElement.Path));

            frame = frame with
            {
                Commands = Array.AsReadOnly(commands.ToArray()),
                CommandSources = Array.AsReadOnly(sources.ToArray())
            };
        }

        frame = AddTabLoadingIndicators(frame);
        frame = AddTabRailOverlay(frame);
        return frame;
    }

    public void Activate(string? action)
    {
        if (string.IsNullOrEmpty(action))
        {
            return;
        }

        switch (action)
        {
            case "back":
                ActiveTab?.View.GoBack();
                return;

            case "forward":
                ActiveTab?.View.GoForward();
                return;

            case "reload-or-stop":
                if (ActiveTab is { } active)
                {
                    if (active.IsLoading)
                    {
                        active.View.Stop();
                    }
                    else
                    {
                        active.View.Reload();
                    }
                }

                return;

            case "rail-toggle-pin":
                tabRail.TogglePin(lastTimeSeconds);
                requestInvalidate();
                return;

            case "tab-new":
                CreateTab(defaultNewTabUrl, select: true);
                SetAddressBarFocus(true, selectAll: true);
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
        }
    }

    public bool HandleInput(WindowsUiInputEvent input)
    {
        if (input.Dpi > 0 && input.Dpi != currentDpi)
        {
            currentDpi = input.Dpi;
            SyncActiveTabGeometry();
        }

        if (input.TimeSeconds > lastTimeSeconds)
        {
            lastTimeSeconds = input.TimeSeconds;
        }

        if (HandleWindowResizeAndDrag(input))
        {
            return true;
        }

        if (HandleMiddleClickTabClose(input))
        {
            return true;
        }

        if (HandleGlobalShortcuts(input))
        {
            return true;
        }

        if (input.Kind == WindowsUiInputKind.CaretBlink)
        {
            if (!addressBarFocused)
            {
                return false;
            }

            caretVisible = !caretVisible;
            return true;
        }

        if (input.Kind == WindowsUiInputKind.FocusLost)
        {
            EndWindowInteraction();
            activeMouseButtons = LadybirdNative.ButtonNone;
            SetAddressBarFocus(false);
            ActiveTab?.View.SetFocus(false);
            return true;
        }

        if (HandleTabRailPointer(input, out bool consumedByOverlay))
        {
            return true;
        }

        if (consumedByOverlay)
        {
            return false;
        }

        if (HandleAddressBarPointer(input))
        {
            return true;
        }

        if (addressBarFocused && HandleAddressBarKeyboard(input))
        {
            return true;
        }

        ForwardViewportInput(input);
        return false;
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        EndWindowInteraction();
        foreach (LadybirdTab tab in tabs)
        {
            tab.Dispose();
        }

        tabs.Clear();
        activeTabIndex = -1;
        engine.Dispose();
    }

    private LadybirdTab CreateTab(string url, bool select)
    {
        LadybirdView view = engine.CreateView(
            currentViewportDeviceWidth,
            currentViewportDeviceHeight,
            currentViewportScale,
            onStateChanged: requestInvalidate);

        var tab = new LadybirdTab(
            nextTabId++,
            view,
            currentViewportDeviceWidth,
            currentViewportDeviceHeight,
            currentViewportScale);

        tabs.Add(tab);

        if (select)
        {
            SelectTab(tabs.Count - 1);
        }

        if (!string.IsNullOrWhiteSpace(url))
        {
            view.LoadUrl(url);
        }

        requestInvalidate();
        return tab;
    }

    private void SelectTab(int index)
    {
        if (index < 0 || index >= tabs.Count)
        {
            return;
        }

        if (activeTabIndex == index)
        {
            ActiveTab?.View.SetFocus(!addressBarFocused);
            return;
        }

        if (ActiveTab is { } previous)
        {
            previous.View.SetFocus(false);
        }

        activeTabIndex = index;
        activeMouseButtons = LadybirdNative.ButtonNone;

        LadybirdTab next = tabs[index];
        next.SyncGeometry(currentViewportDeviceWidth, currentViewportDeviceHeight, currentViewportScale);
        next.View.SetFocus(!addressBarFocused);
        SyncAddressBarToActiveTab(force: true);
        requestInvalidate();
    }

    private void CloseTab(int index)
    {
        if (index < 0 || index >= tabs.Count)
        {
            return;
        }

        LadybirdTab closing = tabs[index];
        if (!string.IsNullOrWhiteSpace(closing.CurrentState.Url))
        {
            closedTabUrls.Push(closing.CurrentState.Url);
        }

        tabs.RemoveAt(index);
        closing.Dispose();

        if (tabs.Count == 0)
        {
            activeTabIndex = -1;
            CreateTab(defaultNewTabUrl, select: true);
            return;
        }

        if (activeTabIndex > index)
        {
            activeTabIndex--;
        }
        else if (activeTabIndex >= tabs.Count)
        {
            activeTabIndex = tabs.Count - 1;
        }

        LadybirdTab active = tabs[activeTabIndex];
        active.SyncGeometry(currentViewportDeviceWidth, currentViewportDeviceHeight, currentViewportScale);
        active.View.SetFocus(!addressBarFocused);
        SyncAddressBarToActiveTab(force: true);
        requestInvalidate();
    }

    private void PollAllTabs()
    {
        List<(string Url, bool Activate)>? pendingNewTabs = null;
        foreach (LadybirdTab tab in tabs)
        {
            tab.Poll();
            while (tab.View.TryDequeueNewTabRequest(out string targetUrl, out bool activate))
            {
                pendingNewTabs ??= [];
                pendingNewTabs.Add((targetUrl, activate));
            }
        }

        if (pendingNewTabs is not null)
        {
            foreach ((string targetUrl, bool activate) in pendingNewTabs)
            {
                CreateTab(targetUrl, select: activate);
            }
        }

        SyncAddressBarToActiveTab(force: false);
    }

    private void SyncAddressBarToActiveTab(bool force)
    {
        if (addressBarFocused && !force)
        {
            return;
        }

        string url = ActiveTab?.CurrentState.Url ?? string.Empty;
        if (!force && (string.IsNullOrEmpty(url) || string.Equals(url, lastSyncedUrl, StringComparison.Ordinal)))
        {
            return;
        }

        lastSyncedUrl = url;
        addressEditor = CreateAddressEditor(url);
        if (lastEditorLayout is not null && addressBarBounds.Width > 0 && addressBarBounds.Height > 0)
        {
            addressEditor.SetBounds(addressBarBounds, lastEditorLayout);
        }
    }

    private void DescribeToolbar(UiBuilder ui, bool isMaximized)
    {
        bool isLoading = ActiveTab?.IsLoading ?? false;

        using (ui.OpenElement("toolbar", new()
        {
            Layout = new(ElementDirection.Row, Padding: 6, Gap: 6)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(40)
            },
            Background = new(ChromeBg),
            Border = new(ChromeBorder, 1)
        }))
        {
            DescribeToolbarButton(ui, "nav-back", "←", "back");
            DescribeToolbarButton(ui, "nav-forward", "→", "forward");
            DescribeToolbarButton(ui, "nav-reload", isLoading ? "×" : "↻", "reload-or-stop");

            using (ui.OpenElement("address-bar", new()
            {
                Layout = new(ElementDirection.Row)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(28)
                },
                Cursor = UiCursor.Text
            }))
            {
            }

            using (ui.OpenElement("header-drag-region", new()
            {
                Layout = new(ElementDirection.Row, Padding: 4)
                {
                    Width = ElementSize.Fixed(84),
                    Height = ElementSize.Fixed(28)
                },
                Cursor = UiCursor.Move
            }))
            {
                using (ui.OpenElement("header-drag-label", new()
                {
                    Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fit },
                    Text = new("Ladybird", StatusStyle, MutedForeground)
                }))
                {
                }
            }

            DescribeToolbarButton(ui, "win-min", "_", "minimize");
            DescribeToolbarButton(ui, "win-max", isMaximized ? "❐" : "□", "maximize");
            DescribeToolbarButton(ui, "win-close", "×", "close");
        }
    }

    private static void DescribeToolbarButton(UiBuilder ui, string id, string label, string action)
    {
        using (ui.OpenElement(id, new()
        {
            Layout = new(ElementDirection.Row, Padding: 4)
            {
                Width = ElementSize.Fixed(28),
                Height = ElementSize.Fixed(28)
            },
            Background = new(ControlBg, 4),
            Interaction = new(action, 4),
            Cursor = UiCursor.Pointer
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
            Border = new(ChromeBorder, 1),
            Cursor = UiCursor.Default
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
            Interaction = new("rail-toggle-pin", 6),
            Cursor = UiCursor.Pointer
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
            LadybirdTab tab = tabs[i];
            bool isActive = i == activeTabIndex;
            bool isLoading = tab.IsLoading;
            DrawColor bg = isActive ? RailActiveTabBg : RailTabBg;
            DrawColor textColor = isLoading ? RailLoadingAccent : Foreground;
            DrawColor badgeBorder = isLoading ? RailLoadingAccent : isActive ? RailLiveBorder : RailInactiveBorder;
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
                Interaction = new($"tab-select:{i}", 6),
                Cursor = UiCursor.Pointer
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
            Interaction = new("tab-new", 6),
            Cursor = UiCursor.Pointer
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
                Layout = new(ElementDirection.Row, Padding: 6)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(28)
                },
                Background = new(ControlBg, 6),
                Interaction = new("tab-new", 6),
                Cursor = UiCursor.Pointer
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
                Layout = new(ElementDirection.Row, Padding: 6)
                {
                    Width = ElementSize.Fixed(28),
                    Height = ElementSize.Fixed(28)
                },
                Background = new(ControlBg, 6),
                Interaction = new("rail-toggle-pin", 6),
                Cursor = UiCursor.Pointer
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
            LadybirdTab tab = tabs[i];
            bool isActive = i == activeTabIndex;
            bool isLoading = tab.IsLoading;
            DrawColor rowBg = isActive ? RailActiveTabBg : RailTabBg;
            DrawColor textColor = isLoading ? RailLoadingAccent : Foreground;
            DrawColor rowBorder = isLoading ? RailLoadingAccent : isActive ? RailLiveBorder : RailInactiveBorder;
            string label = FormatExpandedTabLabel(tab, lastTimeSeconds);

            using (ui.OpenElement($"rail-tab-{tab.Id}", new()
            {
                Layout = new(ElementDirection.Row, Padding: 4, Gap: 4)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(34)
                },
                Background = new(rowBg, 6),
                Border = new(rowBorder, isActive || isLoading ? 1.5f : 0.75f, 6)
            }))
            {
                using (ui.OpenElement($"rail-tab-select-{tab.Id}", new()
                {
                    Layout = new(ElementDirection.Row, Padding: 4)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Grow
                    },
                    Interaction = new($"tab-select:{i}", 4),
                    Cursor = UiCursor.Pointer
                }))
                {
                    using (ui.OpenElement($"rail-tab-title-{tab.Id}", new()
                    {
                        Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fit },
                        Text = new(label, ControlStyle, textColor)
                    }))
                    {
                    }
                }

                using (ui.OpenElement($"rail-tab-close-{tab.Id}", new()
                {
                    Layout = new(ElementDirection.Row, Padding: 4)
                    {
                        Width = ElementSize.Fixed(24),
                        Height = ElementSize.Fixed(24)
                    },
                    Background = new(ControlBg, 4),
                    Interaction = new($"tab-close:{i}", 4),
                    Cursor = UiCursor.Pointer
                }))
                {
                    using (ui.OpenElement($"rail-tab-close-label-{tab.Id}", new()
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

    private ElementFrame AddTabLoadingIndicators(ElementFrame frame)
    {
        if (!tabs.Any(t => t.IsLoading))
        {
            return frame;
        }

        var commands = frame.Commands.ToList();
        var sources = frame.CommandSources.ToList();
        bool added = false;

        foreach (LadybirdTab tab in tabs)
        {
            if (!tab.IsLoading)
            {
                continue;
            }

            string id = $"rail-tab-{tab.Id}";
            ArrangedElement? tabElement = frame.Elements.FirstOrDefault(e => e.Id == id);
            if (tabElement is null || tabElement.Bounds.Width < 12f || tabElement.Bounds.Height < 10f)
            {
                continue;
            }

            AppendIndeterminateBar(commands, sources, tabElement.Path + "/loading", tabElement.Bounds, lastTimeSeconds, barHeight: 2.5f, atBottom: true, horizontalInset: 3f);
            added = true;
        }

        if (!added)
        {
            return frame;
        }

        return frame with
        {
            Commands = Array.AsReadOnly(commands.ToArray()),
            CommandSources = Array.AsReadOnly(sources.ToArray())
        };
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

        // Claim the cursor over the translucent rail so webpage cursors don't bleed through.
        elements.Add(new ArrangedElement(
            overlayPath,
            "tab-rail-overlay",
            overlayRect,
            new ElementOptions { Cursor = UiCursor.Default }));

        const float pad = 6f;
        float contentWidth = Math.Max(32f, width - pad * 2f);
        float y = overlayRect.Y + pad;

        const float pinWidth = 28f;
        var newTabRect = new DrawRect(overlayRect.X + pad, y, Math.Max(32f, contentWidth - pinWidth - 6f), 28f);
        var pinRect = new DrawRect(overlayRect.X + pad + contentWidth - pinWidth, y, pinWidth, 28f);

        AddOverlayButton(overlayPath + "/new-tab", "overlay-new-tab", "+ New Tab", "tab-new", newTabRect, ControlBg, Foreground);
        AddOverlayButton(overlayPath + "/pin", "overlay-pin", "»", "rail-toggle-pin", pinRect, ControlBg, Foreground);
        y += 34f;

        for (int i = 0; i < tabs.Count; i++)
        {
            LadybirdTab tab = tabs[i];
            if (y + 34f > overlayRect.Bottom - pad)
            {
                break;
            }

            bool isActive = i == activeTabIndex;
            bool isLoading = tab.IsLoading;
            var rowRect = new DrawRect(overlayRect.X + pad, y, contentWidth, 34f);
            string rowPath = $"{overlayPath}/tab-{tab.Id}";
            DrawColor rowBg = isActive ? RailOverlayActiveTabBg : RailOverlayTabBg;
            DrawColor textColor = isLoading ? RailLoadingAccent : Foreground;
            DrawColor rowBorder = isLoading ? RailLoadingAccent : isActive ? RailLiveBorder : RailInactiveBorder;

            commands.Add(new RoundedRectangleCommand(rowRect, 6f, rowBg));
            sources.Add(new DrawCommandSource(rowPath));
            commands.Add(new RoundedBorderCommand(rowRect, 6f, isActive || isLoading ? 1.5f : 0.75f, rowBorder));
            sources.Add(new DrawCommandSource(rowPath));

            if (isLoading)
            {
                AppendIndeterminateBar(commands, sources, rowPath + "/loading", rowRect, lastTimeSeconds, barHeight: 2.5f, atBottom: true, horizontalInset: 4f);
            }

            var closeRect = new DrawRect(rowRect.Right - 28f, rowRect.Y + 5f, 24f, 24f);
            var selectRect = new DrawRect(rowRect.X + 4f, rowRect.Y + 2f, Math.Max(20f, closeRect.X - rowRect.X - 8f), 30f);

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
                new ElementOptions
                {
                    Interaction = new($"tab-select:{i}", 4f),
                    Cursor = UiCursor.Pointer
                }));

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
            elements.Add(new ArrangedElement(
                path,
                id,
                rect,
                new ElementOptions
                {
                    Interaction = new(action, 4f),
                    Cursor = UiCursor.Pointer
                }));
        }
    }

    private void DescribeViewport(UiBuilder ui)
    {
        LadybirdTab? active = ActiveTab;
        SharedTextureFrame? gpuFrame = active?.CurrentGpuFrame;
        PixelImage? cpuFrame = gpuFrame is null ? active?.CurrentFrame : null;
        UiCursor viewportCursor = active is not null
            ? LadybirdInputMapper.MapStandardCursor(active.CurrentState.StandardCursor)
            : UiCursor.Default;

        using (ui.OpenElement("viewport", new()
        {
            Layout = new(ElementDirection.Column)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Grow
            },
            Background = new(ViewportBg),
            Image = cpuFrame is not null ? new ElementImage(cpuFrame) : null,
            SharedTexture = gpuFrame is not null ? new ElementSharedTexture(gpuFrame) : null,
            Cursor = viewportCursor
        }))
        {
        }
    }

    private void DescribeStatusBar(UiBuilder ui)
    {
        LadybirdTab? active = ActiveTab;
        LadybirdViewState state = active?.CurrentState ?? default;
        bool showingHoveredUrl = !string.IsNullOrWhiteSpace(state.HoveredUrl);
        string leftStatus = showingHoveredUrl
            ? state.HoveredUrl
            : state.IsLoading
                ? $"Loading…  {active?.DisplayTitle ?? string.Empty}"
                : active?.DisplayTitle ?? string.Empty;
        string tabCountText = tabs.Count == 1 ? "1 tab" : $"{tabs.Count} tabs";
        string pipelineMode = active?.IsUsingGpuPresentation == true ? "GPU" : "CPU";
        string zoomSegment = Math.Abs(state.ZoomLevel - 1.0) > 0.01
            ? $"{Math.Round(state.ZoomLevel * 100.0):0}%  |  "
            : string.Empty;
        string rightStatus = state.FrameGeneration > 0
            ? $"{zoomSegment}{tabCountText}  |  {pipelineMode}  |  {state.FrameWidth}×{state.FrameHeight} px  |  frame #{state.FrameGeneration}"
            : $"{zoomSegment}{tabCountText}  |  Waiting for first frame…";

        using (ui.OpenElement("status-bar", new()
        {
            Layout = new(ElementDirection.Row, Padding: 4, Gap: 8)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(22)
            },
            Background = new(ChromeBg),
            Border = new(ChromeBorder, 1)
        }))
        {
            using (ui.OpenElement("status-left", new()
            {
                Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fit },
                Text = new(leftStatus, StatusStyle, showingHoveredUrl || state.IsLoading ? AccentForeground : MutedForeground)
            }))
            {
            }

            using (ui.OpenElement("status-right", new()
            {
                Layout = new() { Width = ElementSize.Fit, Height = ElementSize.Fit },
                Text = new(rightStatus, StatusStyle, MutedForeground)
            }))
            {
            }
        }
    }

    private void SyncActiveTabGeometry()
    {
        if (viewportBounds.Width <= 0 || viewportBounds.Height <= 0)
        {
            return;
        }

        double scale = DpiToScale(currentDpi);
        int devW = Math.Max(1, (int)Math.Round(viewportBounds.Width * scale));
        int devH = Math.Max(1, (int)Math.Round(viewportBounds.Height * scale));

        currentViewportDeviceWidth = devW;
        currentViewportDeviceHeight = devH;
        currentViewportScale = scale;
        ActiveTab?.SyncGeometry(devW, devH, scale);
    }

    private bool HandleTabRailPointer(WindowsUiInputEvent input, out bool consumedByOverlay)
    {
        consumedByOverlay = false;

        if (input.Kind == WindowsUiInputKind.PointerLeft)
        {
            if (tabRail.OnPointerLeftWindow(lastTimeSeconds))
            {
                return true;
            }

            return false;
        }

        if (input.Kind is not (WindowsUiInputKind.PointerMoved or WindowsUiInputKind.PointerDown or WindowsUiInputKind.PointerUp or WindowsUiInputKind.PointerWheel))
        {
            return false;
        }

        double scale = DpiToScale(input.Dpi > 0 ? input.Dpi : currentDpi);
        float dipX = (float)(input.ClientX / scale);
        float dipY = (float)(input.ClientY / scale);

        bool railChanged = false;
        if (input.Kind == WindowsUiInputKind.PointerMoved)
        {
            railChanged = tabRail.UpdatePointer(dipX, dipY, bodyBounds, lastTimeSeconds);
        }

        if (tabRail.ContainsOverlayPoint(dipX, dipY, bodyBounds))
        {
            consumedByOverlay = true;
            return railChanged;
        }

        return railChanged;
    }

    private bool HandleWindowResizeAndDrag(WindowsUiInputEvent input)
    {
        double scale = DpiToScale(input.Dpi > 0 ? input.Dpi : currentDpi);
        int borderPx = Math.Max(6, (int)Math.Round(ResizeBorderDips * scale));
        ScreenPixelRect bounds = getWindowBounds();
        bool maximized = isWindowMaximized();

        switch (input.Kind)
        {
            case WindowsUiInputKind.PointerDown when input.Button == WindowsUiPointerButton.Primary:
                if (!maximized)
                {
                    WindowResizeEdge edge = WindowState.HitTestResizeEdge(
                        input.ClientX,
                        input.ClientY,
                        bounds.Width,
                        bounds.Height,
                        borderPx);
                    if (edge != WindowResizeEdge.None)
                    {
                        activeResizeEdge = edge;
                        hoverResizeEdge = edge;
                        interactionStartBounds = bounds;
                        interactionStartScreenX = bounds.X + input.ClientX;
                        interactionStartScreenY = bounds.Y + input.ClientY;
                        capturePointer();
                        setCursorOverride(WindowState.CursorForResizeEdge(edge));
                        return true;
                    }
                }

                float dipX = (float)(input.ClientX / scale);
                float dipY = (float)(input.ClientY / scale);
                bool onHeaderDrag = ContainsPoint(headerDragBounds, dipX, dipY);
                bool onEmptyToolbar = ContainsPoint(toolbarBounds, dipX, dipY) &&
                                      input.ElementPath is null &&
                                      !ContainsPoint(addressBarBounds, dipX, dipY);

                if (onHeaderDrag || onEmptyToolbar)
                {
                    if (lastHeaderClickTime >= 0 && input.TimeSeconds - lastHeaderClickTime <= 0.4)
                    {
                        lastHeaderClickTime = -1;
                        toggleMaximize();
                        return true;
                    }

                    lastHeaderClickTime = input.TimeSeconds;
                }

                if (!maximized && (onHeaderDrag || onEmptyToolbar || input.Alt))
                {
                    draggingWindow = true;
                    hoverResizeEdge = WindowResizeEdge.None;
                    interactionStartBounds = bounds;
                    interactionStartScreenX = bounds.X + input.ClientX;
                    interactionStartScreenY = bounds.Y + input.ClientY;
                    capturePointer();
                    setCursorOverride(UiCursor.Move);
                    return true;
                }

                return false;

            case WindowsUiInputKind.PointerMoved when activeResizeEdge != WindowResizeEdge.None:
                {
                    int screenX = bounds.X + input.ClientX;
                    int screenY = bounds.Y + input.ClientY;
                    int dx = screenX - interactionStartScreenX;
                    int dy = screenY - interactionStartScreenY;
                    int minW = Math.Max(320, (int)Math.Round(MinWindowWidthDips * scale));
                    int minH = Math.Max(240, (int)Math.Round(MinWindowHeightDips * scale));
                    ScreenPixelRect resized = WindowState.ComputeResizedBounds(
                        interactionStartBounds,
                        activeResizeEdge,
                        dx,
                        dy,
                        minW,
                        minH);
                    setWindowBounds(resized);
                    return true;
                }

            case WindowsUiInputKind.PointerMoved when draggingWindow:
                {
                    int screenX = bounds.X + input.ClientX;
                    int screenY = bounds.Y + input.ClientY;
                    int dx = screenX - interactionStartScreenX;
                    int dy = screenY - interactionStartScreenY;
                    ScreenPixelRect moved = interactionStartBounds with
                    {
                        X = checked(interactionStartBounds.X + dx),
                        Y = checked(interactionStartBounds.Y + dy)
                    };
                    setWindowBounds(moved);
                    return true;
                }

            case WindowsUiInputKind.PointerMoved:
                {
                    WindowResizeEdge edge = maximized
                        ? WindowResizeEdge.None
                        : WindowState.HitTestResizeEdge(input.ClientX, input.ClientY, bounds.Width, bounds.Height, borderPx);
                    if (edge != hoverResizeEdge)
                    {
                        hoverResizeEdge = edge;
                        setCursorOverride(WindowState.CursorForResizeEdge(edge));
                    }

                    return false;
                }

            case WindowsUiInputKind.PointerLeft:
                if (hoverResizeEdge != WindowResizeEdge.None && activeResizeEdge == WindowResizeEdge.None && !draggingWindow)
                {
                    hoverResizeEdge = WindowResizeEdge.None;
                    setCursorOverride(null);
                }

                return false;

            case WindowsUiInputKind.PointerUp when draggingWindow || activeResizeEdge != WindowResizeEdge.None:
            case WindowsUiInputKind.PointerCaptureLost when draggingWindow || activeResizeEdge != WindowResizeEdge.None:
                EndWindowInteraction();
                return true;

            default:
                return false;
        }
    }

    private void EndWindowInteraction()
    {
        bool wasInteracting = draggingWindow || activeResizeEdge != WindowResizeEdge.None;
        draggingWindow = false;
        activeResizeEdge = WindowResizeEdge.None;
        hoverResizeEdge = WindowResizeEdge.None;
        if (wasInteracting)
        {
            releasePointerCapture();
        }

        setCursorOverride(null);
    }

    private bool HandleMiddleClickTabClose(WindowsUiInputEvent input)
    {
        if (input.Kind != WindowsUiInputKind.PointerDown || input.Button != WindowsUiPointerButton.Middle)
        {
            return false;
        }

        if (input.PresentedFrame is null || string.IsNullOrEmpty(input.ElementPath))
        {
            return false;
        }

        ArrangedElement? target = input.PresentedFrame.FindElement(input.ElementPath);
        string? action = target?.Options.Interaction?.Action;
        if (action is not null &&
            action.StartsWith("tab-select:", StringComparison.Ordinal) &&
            int.TryParse(action["tab-select:".Length..], out int index))
        {
            CloseTab(index);
            return true;
        }

        return false;
    }

    private static bool ContainsPoint(DrawRect rect, float x, float y) =>
        rect.Width > 0 && rect.Height > 0 &&
        x >= rect.X && x < rect.Right &&
        y >= rect.Y && y < rect.Bottom;

    private bool HandleGlobalShortcuts(WindowsUiInputEvent input)
    {
        if (input.Kind != WindowsUiInputKind.KeyDown || input.Key is not { } key)
        {
            return false;
        }

        if (input.Control && !input.Alt && key == WindowsUiKey.L)
        {
            SetAddressBarFocus(true, selectAll: true);
            return true;
        }

        if (input.Control && input.Shift && !input.Alt && key == WindowsUiKey.T)
        {
            if (closedTabUrls.Count > 0)
            {
                CreateTab(closedTabUrls.Pop(), select: true);
            }

            return true;
        }

        if (input.Control && !input.Shift && !input.Alt && key == WindowsUiKey.T)
        {
            CreateTab(defaultNewTabUrl, select: true);
            SetAddressBarFocus(true, selectAll: true);
            return true;
        }

        if (input.Control && !input.Alt && key == WindowsUiKey.W)
        {
            if (activeTabIndex >= 0)
            {
                CloseTab(activeTabIndex);
            }

            return true;
        }

        if (input.Control && !input.Alt && key == WindowsUiKey.B)
        {
            tabRail.TogglePin(lastTimeSeconds);
            return true;
        }

        if (input.Control && !input.Alt && key == WindowsUiKey.Tab && tabs.Count > 1)
        {
            int delta = input.Shift ? -1 : 1;
            int nextIndex = (activeTabIndex + delta + tabs.Count) % tabs.Count;
            SelectTab(nextIndex);
            return true;
        }

        if ((input.Control && !input.Alt && key == WindowsUiKey.R) ||
            (!input.Control && !input.Alt && !input.Shift && key == WindowsUiKey.F5))
        {
            ActiveTab?.View.Reload();
            return true;
        }

        if (!addressBarFocused && !input.Control && !input.Alt && key == WindowsUiKey.Escape && ActiveTab?.IsLoading == true)
        {
            ActiveTab.View.Stop();
            return true;
        }

        if (input.Control && !input.Alt && key == WindowsUiKey.OemPlus)
        {
            ActiveTab?.View.ZoomIn();
            requestInvalidate();
            return true;
        }

        if (input.Control && !input.Alt && key == WindowsUiKey.OemMinus)
        {
            ActiveTab?.View.ZoomOut();
            requestInvalidate();
            return true;
        }

        if (input.Control && !input.Alt && key == WindowsUiKey.D0)
        {
            ActiveTab?.View.ResetZoom();
            requestInvalidate();
            return true;
        }

        if (input.Control && !input.Alt && !input.Shift && key is >= WindowsUiKey.D1 and <= WindowsUiKey.D9 && tabs.Count > 0)
        {
            int targetIndex = key == WindowsUiKey.D9
                ? tabs.Count - 1
                : Math.Min(tabs.Count - 1, (int)(key - WindowsUiKey.D1));
            SelectTab(targetIndex);
            return true;
        }

        if (input.Alt && !input.Control && key == WindowsUiKey.Left)
        {
            ActiveTab?.View.GoBack();
            return true;
        }

        if (input.Alt && !input.Control && key == WindowsUiKey.Right)
        {
            ActiveTab?.View.GoForward();
            return true;
        }

        return false;
    }

    private bool HandleAddressBarPointer(WindowsUiInputEvent input)
    {
        if (input.Kind is not (WindowsUiInputKind.PointerDown or WindowsUiInputKind.PointerMoved or WindowsUiInputKind.PointerUp))
        {
            return false;
        }

        double scale = DpiToScale(input.Dpi > 0 ? input.Dpi : currentDpi);
        float dipX = (float)(input.ClientX / scale);
        float dipY = (float)(input.ClientY / scale);
        bool insideAddressBar = addressBarBounds.Width > 0 &&
                                addressBarBounds.Height > 0 &&
                                dipX >= addressBarBounds.X && dipX <= addressBarBounds.Right &&
                                dipY >= addressBarBounds.Y && dipY <= addressBarBounds.Bottom;

        if (input.Kind == WindowsUiInputKind.PointerDown && input.Button == WindowsUiPointerButton.Primary)
        {
            if (insideAddressBar)
            {
                bool wasFocused = addressBarFocused;
                SetAddressBarFocus(true, selectAll: !wasFocused);
                if (wasFocused && lastEditorLayout is not null)
                {
                    addressEditor.PointerDown(dipX, dipY, input.TimeSeconds, lastEditorLayout);
                    caretVisible = true;
                }

                return true;
            }

            if (addressBarFocused)
            {
                SetAddressBarFocus(false);
            }

            return false;
        }

        if (!addressBarFocused || lastEditorLayout is null)
        {
            return false;
        }

        if (input.Kind == WindowsUiInputKind.PointerMoved && insideAddressBar)
        {
            return addressEditor.PointerMove(dipX, dipY, lastEditorLayout);
        }

        if (input.Kind == WindowsUiInputKind.PointerUp)
        {
            addressEditor.PointerUp();
            return insideAddressBar;
        }

        return false;
    }

    private bool HandleAddressBarKeyboard(WindowsUiInputEvent input)
    {
        if (input.Kind == WindowsUiInputKind.KeyDown && input.Key is { } key)
        {
            switch (key)
            {
                case WindowsUiKey.Enter:
                    string target = LadybirdInputMapper.NormalizeUrl(addressEditor.Text);
                    lastSyncedUrl = target;
                    addressEditor = CreateAddressEditor(target);
                    SetAddressBarFocus(false);
                    ActiveTab?.View.LoadUrl(target);
                    return true;

                case WindowsUiKey.Escape:
                    string currentUrl = ActiveTab?.CurrentState.Url ?? string.Empty;
                    addressEditor = CreateAddressEditor(string.IsNullOrEmpty(currentUrl) ? lastSyncedUrl : currentUrl);
                    SetAddressBarFocus(false);
                    return true;

                default:
                    if (lastEditorLayout is not null && TryMapEditorKey(key, out TextEditorKey editorKey))
                    {
                        if (addressEditor.KeyDown(editorKey, input.Control, input.Shift, lastEditorLayout, clipboard))
                        {
                            caretVisible = true;
                        }
                    }

                    return true;
            }
        }

        if (input.Kind == WindowsUiInputKind.Character && !input.Control && !input.Alt)
        {
            if (lastEditorLayout is not null && addressEditor.Character(input.Character, lastEditorLayout))
            {
                caretVisible = true;
            }

            return true;
        }

        return input.Kind == WindowsUiInputKind.KeyUp;
    }

    private void ForwardViewportInput(WindowsUiInputEvent input)
    {
        LadybirdView? view = ActiveTab?.View;
        if (view is null)
        {
            return;
        }

        int modifiers = LadybirdInputMapper.MapModifiers(input.Shift, input.Control, input.Alt);

        switch (input.Kind)
        {
            case WindowsUiInputKind.PointerMoved:
                if (TryMapToViewportDevicePixels(input.ClientX, input.ClientY, input.Dpi, out int moveX, out int moveY))
                {
                    view.MouseEvent(
                        LadybirdNative.MouseMove,
                        moveX,
                        moveY,
                        LadybirdNative.ButtonNone,
                        activeMouseButtons,
                        modifiers,
                        clickCount: 0);
                }

                break;

            case WindowsUiInputKind.PointerLeft:
                view.MouseEvent(
                    LadybirdNative.MouseLeave,
                    0,
                    0,
                    LadybirdNative.ButtonNone,
                    activeMouseButtons,
                    modifiers,
                    clickCount: 0);
                break;

            case WindowsUiInputKind.PointerDown:
                if (TryMapToViewportDevicePixels(input.ClientX, input.ClientY, input.Dpi, out int downX, out int downY))
                {
                    view.SetFocus(true);
                    int btn = LadybirdInputMapper.MapPointerButton(input.Button);
                    activeMouseButtons |= btn;

                    int clickCount = 1;
                    if (input.Button == WindowsUiPointerButton.Primary)
                    {
                        if (input.TimeSeconds - lastPrimaryDownTime <= 0.45 &&
                            Math.Abs(downX - lastPrimaryDownX) <= 6 &&
                            Math.Abs(downY - lastPrimaryDownY) <= 6)
                        {
                            primaryClickCount = Math.Min(3, primaryClickCount + 1);
                        }
                        else
                        {
                            primaryClickCount = 1;
                        }

                        lastPrimaryDownTime = input.TimeSeconds;
                        lastPrimaryDownX = downX;
                        lastPrimaryDownY = downY;
                        clickCount = primaryClickCount;
                    }

                    view.MouseEvent(
                        LadybirdNative.MouseDown,
                        downX,
                        downY,
                        btn,
                        activeMouseButtons,
                        modifiers,
                        clickCount);
                }

                break;

            case WindowsUiInputKind.PointerUp:
                {
                    int btn = LadybirdInputMapper.MapPointerButton(input.Button);
                    activeMouseButtons &= ~btn;
                    if (TryMapToViewportDevicePixels(input.ClientX, input.ClientY, input.Dpi, out int upX, out int upY))
                    {
                        view.MouseEvent(
                            LadybirdNative.MouseUp,
                            upX,
                            upY,
                            btn,
                            activeMouseButtons,
                            modifiers,
                            clickCount: 1);
                    }
                }

                break;

            case WindowsUiInputKind.PointerWheel:
                if (TryMapToViewportDevicePixels(input.ClientX, input.ClientY, input.Dpi, out int wheelX, out int wheelY))
                {
                    if (input.Control && !input.HorizontalWheel && input.WheelDelta != 0)
                    {
                        if (input.WheelDelta > 0)
                        {
                            view.ZoomIn();
                        }
                        else
                        {
                            view.ZoomOut();
                        }

                        requestInvalidate();
                        break;
                    }

                    double notches = input.WheelDelta / 120.0;
                    double deltaX = input.HorizontalWheel ? notches * LadybirdInputMapper.WheelPixelsPerNotch : 0.0;
                    double deltaY = input.HorizontalWheel ? 0.0 : -notches * LadybirdInputMapper.WheelPixelsPerNotch;
                    view.WheelEvent(wheelX, wheelY, deltaX, deltaY, activeMouseButtons, modifiers);
                }

                break;

            case WindowsUiInputKind.KeyDown when input.Key is { } keyDown:
                {
                    uint code = LadybirdInputMapper.MapKeyCode(keyDown);
                    if (code != 0)
                    {
                        uint codePoint = keyDown switch
                        {
                            WindowsUiKey.Enter => '\r',
                            WindowsUiKey.Tab => '\t',
                            WindowsUiKey.Backspace => '\b',
                            WindowsUiKey.Escape => 0x1B,
                            _ => 0u
                        };
                        view.KeyEvent(
                            isDown: true,
                            keyCode: code,
                            codePoint: codePoint,
                            modifiers: modifiers,
                            repeat: input.IsRepeat,
                            shouldInsertText: false);
                    }
                }

                break;

            case WindowsUiInputKind.KeyUp when input.Key is { } keyUp:
                {
                    uint code = LadybirdInputMapper.MapKeyCode(keyUp);
                    if (code != 0)
                    {
                        view.KeyEvent(
                            isDown: false,
                            keyCode: code,
                            codePoint: 0,
                            modifiers: modifiers,
                            repeat: false,
                            shouldInsertText: false);
                    }
                }

                break;

            case WindowsUiInputKind.Character when !input.Control && !input.Alt && input.Character >= ' ':
                {
                    char ch = input.Character;
                    uint code = LadybirdInputMapper.MapCharacterKeyCode(ch);
                    view.KeyEvent(
                        isDown: true,
                        keyCode: code,
                        codePoint: ch,
                        modifiers: modifiers,
                        repeat: input.IsRepeat,
                        shouldInsertText: true);
                }

                break;
        }
    }

    private bool TryMapToViewportDevicePixels(int clientX, int clientY, uint dpi, out int xPixels, out int yPixels)
    {
        double scale = DpiToScale(dpi > 0 ? dpi : currentDpi);
        double dipX = clientX / scale;
        double dipY = clientY / scale;

        if (viewportBounds.Width <= 0 || viewportBounds.Height <= 0 ||
            dipX < viewportBounds.X || dipX > viewportBounds.Right ||
            dipY < viewportBounds.Y || dipY > viewportBounds.Bottom)
        {
            xPixels = 0;
            yPixels = 0;
            return false;
        }

        xPixels = (int)Math.Round((dipX - viewportBounds.X) * scale);
        yPixels = (int)Math.Round((dipY - viewportBounds.Y) * scale);
        return true;
    }

    private void SetAddressBarFocus(bool focused, bool selectAll = false)
    {
        addressBarFocused = focused;
        addressEditor.SetFocused(focused);
        caretVisible = focused;
        if (focused && selectAll && addressEditor.Text.Length > 0)
        {
            addressEditor.SelectAll();
        }

        ActiveTab?.View.SetFocus(!focused);
        requestInvalidate();
    }

    private static string GetSpinnerGlyph(double timeSeconds)
    {
        int index = (int)Math.Floor(Math.Max(0, timeSeconds) * 10.0) % LoadingSpinnerFrames.Length;
        return LoadingSpinnerFrames[index];
    }

    private static string FormatExpandedTabLabel(LadybirdTab tab, double timeSeconds)
    {
        string prefix = tab.IsLoading ? $"{GetSpinnerGlyph(timeSeconds)} " : string.Empty;
        string title = tab.DisplayTitle;
        const int maxLen = 22;
        if (title.Length > maxLen)
        {
            title = title[..(maxLen - 1)] + "…";
        }

        return prefix + title;
    }

    private static void AppendIndeterminateBar(
        List<DrawCommand> commands,
        List<DrawCommandSource> sources,
        string sourcePath,
        DrawRect container,
        double timeSeconds,
        float barHeight,
        bool atBottom,
        float horizontalInset)
    {
        float trackX = container.X + horizontalInset;
        float trackWidth = container.Width - horizontalInset * 2f;
        if (trackWidth <= 6f)
        {
            return;
        }

        float trackY = atBottom ? container.Bottom - barHeight - 1f : container.Y + 1f;
        var trackRect = new DrawRect(trackX, trackY, trackWidth, barHeight);
        commands.Add(new RoundedRectangleCommand(trackRect, barHeight / 2f, RailLoadingTrack));
        sources.Add(new DrawCommandSource(sourcePath));

        float segmentWidth = Math.Max(8f, trackWidth * 0.34f);
        double cycle = (Math.Max(0, timeSeconds) / 1.15) % 1.0;
        float travel = trackWidth - segmentWidth;
        float segX = trackX + (float)(cycle * travel);
        var segRect = new DrawRect(segX, trackY, segmentWidth, barHeight);
        commands.Add(new RoundedRectangleCommand(segRect, barHeight / 2f, RailLoadingAccent));
        sources.Add(new DrawCommandSource(sourcePath));
    }

    private static double DpiToScale(uint dpi) => dpi > 0 ? dpi / 96.0 : 1.0;

    private static bool TryMapEditorKey(WindowsUiKey key, out TextEditorKey editorKey)
    {
        switch (key)
        {
            case WindowsUiKey.Left: editorKey = TextEditorKey.Left; return true;
            case WindowsUiKey.Right: editorKey = TextEditorKey.Right; return true;
            case WindowsUiKey.Home: editorKey = TextEditorKey.Home; return true;
            case WindowsUiKey.End: editorKey = TextEditorKey.End; return true;
            case WindowsUiKey.Backspace: editorKey = TextEditorKey.Backspace; return true;
            case WindowsUiKey.Delete: editorKey = TextEditorKey.Delete; return true;
            case WindowsUiKey.A: editorKey = TextEditorKey.A; return true;
            case WindowsUiKey.C: editorKey = TextEditorKey.C; return true;
            case WindowsUiKey.V: editorKey = TextEditorKey.V; return true;
            case WindowsUiKey.X: editorKey = TextEditorKey.X; return true;
            case WindowsUiKey.Z: editorKey = TextEditorKey.Z; return true;
            case WindowsUiKey.Y: editorKey = TextEditorKey.Y; return true;
            default: editorKey = default; return false;
        }
    }

    private static TextEditor CreateAddressEditor(string initialText)
    {
        return new TextEditor(
            initialText,
            AddressStyle,
            multiLine: false,
            appearance: new TextEditorAppearance(
                TextColor: Foreground,
                BackgroundColor: ControlBg,
                BorderColor: ChromeBorder,
                FocusBorderColor: AccentForeground,
                SelectionColor: new DrawColor(0.24f, 0.56f, 0.96f, 0.45f),
                CaretColor: Foreground,
                CornerRadius: 4f,
                BorderWidth: 1f,
                HorizontalInset: 8f,
                VerticalInset: 4f));
    }
}
