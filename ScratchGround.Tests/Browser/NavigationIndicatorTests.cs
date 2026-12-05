using ScratchGround;
using ScratchGround.Browser;
using ScratchGround.Browser.Tabs;

namespace ScratchGround.Tests.Browser;

public sealed class NavigationIndicatorTests
{
    private sealed class StubTextMeasurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(text.Length * 7f, 16f);

        public TextSize Measure(string text, TextStyle style, TextShape shape) =>
            new(text.Length * 7f, 16f);
    }

    [Fact]
    public async Task BrowserModeShowsNavigationIndicatorOnTabAndStatusBarWhileLoading()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakeBrowserPageSession { NavigateGate = gate };

        using var scene = new BrowserScene(
            new BrowserLaunchOptions(BrowserSessionMode.Browser, "https://example.com/docs"),
            sessionFactory: (_, _, _) => fake);

        // Wait until TabWorker publishes IsLoading = true for the initial navigation.
        bool observedLoading = false;
        for (int i = 0; i < 40; i++)
        {
            scene.AdvanceAnimations(0.1 * i);
            if (scene.ActiveTab!.IsLoading)
            {
                observedLoading = true;
                break;
            }
            await Task.Delay(10);
        }

        Assert.True(observedLoading, "Tab should report IsLoading while navigation is in flight.");

        IReadOnlyList<ElementDescription> loadingTree = scene.Describe(isMaximized: false, new StubTextMeasurer());
        ElementDescription statusText = FindById(loadingTree, "status-bar-text")!;
        ElementDescription statusMeta = FindById(loadingTree, "status-bar-meta")!;
        ElementDescription collapsedGlyph = FindById(loadingTree, $"rail-tab-glyph-{scene.ActiveTab!.Id}")!;

        Assert.Contains("Navigating to https://example.com/docs", statusText.Options.Text!.Content);
        Assert.Equal("Navigating…", statusMeta.Options.Text!.Content);
        Assert.NotEqual(scene.ActiveTab.Monogram, collapsedGlyph.Options.Text!.Content);

        // PresentFrame should emit animated indeterminate progress bars on tab, status bar, and viewport.
        var arranged = new ElementFrame(
            new DrawRect(0, 0, 1200, 800),
            [],
            [
                new ArrangedElement("root", "root", new DrawRect(0, 0, 1200, 800), new ElementOptions()),
                new ArrangedElement("root/body", "body", new DrawRect(0, 36, 1200, 740), new ElementOptions()),
                new ArrangedElement($"root/body/tab-rail/rail-tab-{scene.ActiveTab.Id}", $"rail-tab-{scene.ActiveTab.Id}", new DrawRect(6, 76, 32, 32), new ElementOptions()),
                new ArrangedElement("root/body/web-viewport", "web-viewport", new DrawRect(44, 36, 1156, 740), new ElementOptions()),
                new ArrangedElement("root/status-bar", "status-bar", new DrawRect(0, 776, 1200, 24), new ElementOptions())
            ]);

        ElementFrame presented = scene.PresentFrame(arranged);
        Assert.Contains(presented.CommandSources, s => s.ElementPath.Contains($"/rail-tab-{scene.ActiveTab.Id}/loading/segment", StringComparison.Ordinal));
        Assert.Contains(presented.CommandSources, s => s.ElementPath.Contains("/status-bar/loading/segment", StringComparison.Ordinal));
        Assert.Contains(presented.CommandSources, s => s.ElementPath.Contains("/web-viewport/loading-bar/segment", StringComparison.Ordinal));

        // Complete navigation and verify indicators clear cleanly.
        gate.SetResult();
        await scene.ActiveTab.Worker!.FlushAsync();
        scene.AdvanceAnimations(2.0);

        Assert.False(scene.ActiveTab.IsLoading);

        IReadOnlyList<ElementDescription> readyTree = scene.Describe(isMaximized: false, new StubTextMeasurer());
        ElementDescription readyStatus = FindById(readyTree, "status-bar-text")!;
        ElementDescription readyGlyph = FindById(readyTree, $"rail-tab-glyph-{scene.ActiveTab.Id}")!;

        Assert.Equal("https://example.com/docs", readyStatus.Options.Text!.Content);
        Assert.Equal(scene.ActiveTab.Monogram, readyGlyph.Options.Text!.Content);

        ElementFrame readyPresented = scene.PresentFrame(arranged);
        Assert.DoesNotContain(readyPresented.CommandSources, s => s.ElementPath.Contains("/loading/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PinnedAndHoverOverlayTabsShowLoadingIndicatorsWhileNavigating()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakeBrowserPageSession { NavigateGate = gate };

        using var scene = new BrowserScene(
            new BrowserLaunchOptions(BrowserSessionMode.Browser, "https://example.com/"),
            sessionFactory: (_, _, _) => fake);

        for (int i = 0; i < 40 && !scene.ActiveTab!.IsLoading; i++)
        {
            scene.AdvanceAnimations(0.15);
            await Task.Delay(10);
        }

        Assert.True(scene.ActiveTab!.IsLoading);

        // Hover-expanded overlay should include the tab's loading bar.
        var arranged = new ElementFrame(
            new DrawRect(0, 0, 1200, 800),
            [],
            [
                new ArrangedElement("root", "root", new DrawRect(0, 0, 1200, 800), new ElementOptions()),
                new ArrangedElement("root/body", "body", new DrawRect(0, 36, 1200, 740), new ElementOptions()),
                new ArrangedElement("root/body/web-viewport", "web-viewport", new DrawRect(44, 36, 1156, 740), new ElementOptions())
            ]);
        scene.PresentFrame(arranged);
        scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.PointerMoved, null, null, null, ClientX: 20, ClientY: 120, Dpi: 96, TimeSeconds: 1.0));
        scene.AdvanceAnimations(1.2);

        ElementFrame overlayFrame = scene.PresentFrame(arranged);
        Assert.Contains(overlayFrame.CommandSources, s => s.ElementPath.Contains($"/tab-{scene.ActiveTab.Id}/loading/segment", StringComparison.Ordinal));

        // Pinned expanded rail should show spinner in tab row title.
        scene.ToggleRailPin();
        IReadOnlyList<ElementDescription> pinnedTree = scene.Describe(isMaximized: false, new StubTextMeasurer());
        ElementDescription rowTitle = FindById(pinnedTree, $"rail-row-title-{scene.ActiveTab.Id}")!;
        Assert.Contains("Navigating…", rowTitle.Options.Text!.Content);

        gate.SetResult();
        await scene.ActiveTab.Worker!.FlushAsync();
    }

    [Fact]
    public async Task MinimalModeShowsViewportLoadingBarAndPillWhileNavigatingAndStaysChromelessWhenIdle()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakeBrowserPageSession { NavigateGate = gate };

        using var scene = new BrowserScene(
            new BrowserLaunchOptions(BrowserSessionMode.Minimal, "https://example.com/app"),
            sessionFactory: (_, _, _) => fake);

        for (int i = 0; i < 40 && !scene.ActiveTab!.IsLoading; i++)
        {
            scene.AdvanceAnimations(0.2);
            await Task.Delay(10);
        }

        Assert.True(scene.ActiveTab!.IsLoading);

        // Minimal mode has no permanent status-bar element.
        IReadOnlyList<ElementDescription> minimalTree = scene.Describe(isMaximized: false, new StubTextMeasurer());
        Assert.Null(FindById(minimalTree, "status-bar"));

        var arranged = new ElementFrame(
            new DrawRect(0, 0, 1000, 700),
            [],
            [
                new ArrangedElement("root", "root", new DrawRect(0, 0, 1000, 700), new ElementOptions()),
                new ArrangedElement("root/body", "body", new DrawRect(0, 0, 1000, 700), new ElementOptions()),
                new ArrangedElement("root/body/web-viewport", "web-viewport", new DrawRect(0, 0, 1000, 700), new ElementOptions())
            ]);

        ElementFrame loadingFrame = scene.PresentFrame(arranged);
        Assert.Contains(loadingFrame.CommandSources, s => s.ElementPath.Contains("/web-viewport/loading-bar/segment", StringComparison.Ordinal));
        Assert.Contains(loadingFrame.CommandSources, s => s.ElementPath.Contains("/web-viewport/status-banner", StringComparison.Ordinal));

        gate.SetResult();
        await scene.ActiveTab.Worker!.FlushAsync();
        scene.AdvanceAnimations(1.0);

        ElementFrame idleFrame = scene.PresentFrame(arranged);
        Assert.DoesNotContain(idleFrame.CommandSources, s => s.ElementPath.Contains("/web-viewport/loading-bar", StringComparison.Ordinal));
        Assert.DoesNotContain(idleFrame.CommandSources, s => s.ElementPath.Contains("/web-viewport/status-banner", StringComparison.Ordinal));
    }

    private static ElementDescription? FindById(IReadOnlyList<ElementDescription> elements, string id)
    {
        foreach (ElementDescription element in elements)
        {
            if (element.Id == id)
            {
                return element;
            }

            ElementDescription? found = FindById(element.Children, id);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }
}
