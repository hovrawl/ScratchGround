using ScratchGround;
using ScratchGround.Browser.Starling;
using ScratchGround.Browser.Starling.Palette;

namespace ScratchGround.Tests.Browser;

public sealed class CommandPaletteTests
{
    [Fact]
    public void FiltersCommandsAndOffersDirectUrlNavigation()
    {
        var palette = new CommandPaletteState();
        string? navigatedUrl = null;
        bool reloaded = false;

        List<PaletteCommand> commands =
        [
            new("nav-reload", "Reload Page", "https://example.com/", "Ctrl+R", true, () => reloaded = true),
            new("tab-pause", "Pause Tab", "Freeze timers", null, true, () => { }),
            new("tab-new", "New Tab", "Open tab", "Ctrl+T", false, () => { })
        ];

        palette.Open("pause");
        palette.Refresh(BrowserSessionMode.Browser, commands, url => navigatedUrl = url);

        Assert.Single(palette.FilteredCommands);
        Assert.Equal("tab-pause", palette.FilteredCommands[0].Id);

        palette.Open("starling.dev");
        palette.Refresh(BrowserSessionMode.Browser, commands, url => navigatedUrl = url);

        Assert.NotEmpty(palette.FilteredCommands);
        Assert.Equal("palette-go-url", palette.FilteredCommands[0].Id);
        Assert.True(palette.ExecuteSelected());
        Assert.Equal("https://starling.dev", navigatedUrl);
        Assert.False(palette.IsOpen);
        Assert.False(reloaded);
    }

    [Fact]
    public void RecognizesExplicitGoPrefixAndSchemes()
    {
        Assert.True(CommandPaletteState.TryExtractNavigationUrl("go example.com/docs", out string url1));
        Assert.Equal("https://example.com/docs", url1);

        Assert.True(CommandPaletteState.TryExtractNavigationUrl("http://localhost:8080", out string url2));
        Assert.Equal("http://localhost:8080", url2);

        Assert.True(CommandPaletteState.TryExtractNavigationUrl("file:///C:/test.html", out string url3));
        Assert.Equal("file:///C:/test.html", url3);

        Assert.False(CommandPaletteState.TryExtractNavigationUrl("pause tab", out _));
    }

    [Fact]
    public void MinimalModeHidesMultiTabCommands()
    {
        var fake = new FakeBrowserPageSession();
        using var scene = new BrowserScene(
            new BrowserLaunchOptions(BrowserSessionMode.Minimal, "https://example.com/"),
            sessionFactory: (_, _, _) => fake);

        scene.OpenCommandPalette();

        IReadOnlyList<PaletteCommand> filtered = scene.CommandPalette.FilteredCommands;
        Assert.Contains(filtered, c => c.Id == "nav-reload");
        Assert.Contains(filtered, c => c.Id == "tab-pause");
        Assert.Contains(filtered, c => c.Id == "app-quit");
        Assert.DoesNotContain(filtered, c => c.Id == "tab-new");
        Assert.DoesNotContain(filtered, c => c.Id == "rail-toggle-pin");
        Assert.DoesNotContain(filtered, c => c.Id == "tab-hibernate");
    }

    [Fact]
    public async Task PaletteKeyboardNavigationAndFocusHandoffDoNotLeakToViewport()
    {
        var fake = new FakeBrowserPageSession();
        using var scene = new BrowserScene(
            new BrowserLaunchOptions(BrowserSessionMode.Browser, "https://example.com/"),
            sessionFactory: (_, _, _) => fake);

        await scene.ActiveTab!.Worker!.FlushAsync();
        scene.Viewport.UpdateViewportBounds(new DrawRect(0, 0, 800, 600), 96, scene.ActiveTab.Worker);

        // Open palette via Ctrl+P
        bool handled = scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.KeyDown, null, null, WindowsUiKey.P, 0, 0, 96, 1.0, Control: true));
        Assert.True(handled);
        Assert.True(scene.CommandPalette.IsOpen);
        Assert.True(scene.HasFocusedTextEditor);

        // Move selection down then dismiss with Escape
        scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.KeyDown, null, null, WindowsUiKey.Down, 0, 0, 96, 1.1));
        Assert.Equal(1, scene.CommandPalette.SelectedIndex);

        scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.KeyDown, null, null, WindowsUiKey.Escape, 0, 0, 96, 1.2));
        Assert.False(scene.CommandPalette.IsOpen);
        Assert.False(scene.HasFocusedTextEditor);

        await scene.ActiveTab.Worker.FlushAsync();
        Assert.DoesNotContain("Key:ArrowDown", fake.Operations);
        Assert.DoesNotContain("Key:Escape", fake.Operations);
    }
}
