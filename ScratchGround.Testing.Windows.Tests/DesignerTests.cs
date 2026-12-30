using ScratchGround.Designer;

namespace ScratchGround.Testing.Windows.Tests;

/// <summary>The desktop Designer in its own window.</summary>
public sealed class DesignerTests
{
    private static readonly WindowsOptions Laptop = new() { Width = 1366, Height = 768 };

    [Fact]
    public async Task DraggingAPanelsEdgeResizesIt()
    {
        await using WindowsApp app = await OpenSampleAsync();
        float before = app.Get("left-dock-panel").Bounds.Width;
        await app.Get("dock-resize-Left").DragByAsync(80, 0);
        Assert.Equal(before + 80, app.Get("left-dock-panel").Bounds.Width, 1f);
    }

    [Fact]
    public async Task AnElementCanBeRenamedFromTheKeyboard()
    {
        await using WindowsApp app = await OpenSampleAsync();
        await app.GetByAction("select-node:root/toolbar").TapAsync();
        await app.Get("row-id").Get("inp").TapAsync();
        await app.PressKeyAsync(UiKey.A, UiModifiers.Control);
        await app.TypeAsync("header");
        await app.PressKeyAsync(UiKey.Enter);
        Assert.True(app.GetByAction("select-node:root/header").Exists, app.Tree());
    }

    [Fact]
    public async Task EverythingFitsWithTheWindowsOwnText()
    {
        await using WindowsApp app = await OpenSampleAsync();
        await app.AssertNoOverflowAsync();
    }

    [Fact]
    [Trait("Pictures", "yes")]
    public async Task ItLooksTheSame()
    {
        await using WindowsApp app = await WindowsApp.StartAsync(() => new DesignerWindow(), Laptop);
        await app.SettleAsync();
        await app.AssertPictureAsync("designer-start");
        await app.GetByAction("welcome-open-sample").TapAsync();
        await app.SettleAsync();
        await app.AssertPictureAsync("designer");
        await app.SetColorSchemeAsync(UiColorScheme.Dark);
        await app.SettleAsync();
        await app.AssertPictureAsync("designer-dark");
    }

    private static async Task<WindowsApp> OpenSampleAsync()
    {
        WindowsApp app = await WindowsApp.StartAsync(() => new DesignerWindow(), Laptop);
        await app.GetByAction("welcome-open-sample").TapAsync();
        await app.SettleAsync();
        return app;
    }
}
