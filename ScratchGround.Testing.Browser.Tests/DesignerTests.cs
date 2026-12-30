namespace ScratchGround.Testing.Browser.Tests;

/// <summary>The web Designer, as deployed but for being readable.</summary>
public sealed class DesignerTests
{
    [Fact]
    public async Task DraggingAPanelsEdgeResizesIt()
    {
        await using BrowserApp app = await OpenSampleAsync(Apps.Designer with { Width = 1366, Height = 768 });
        float before = app.Get("left-dock-panel").Bounds.Width;
        await app.Get("dock-resize-Left").DragByAsync(80, 0);
        Assert.Equal(before + 80, app.Get("left-dock-panel").Bounds.Width, 1f);
    }

    [Fact]
    public async Task AFingerScrollsThePhonesSheetWithoutMovingARow()
    {
        await using BrowserApp app = await OpenSampleAsync(Apps.Designer with { Width = 390, Height = 844, PixelRatio = 3 },
            UiPointerKind.Touch);
        UiElement row = app.GetByAction("select-node:root/toolbar");
        float before = row.Bounds.Y;
        await app.Get("bottom-sheet-body").GetByText("toolbar", exact: false).DragByAsync(0, -90, UiPointerKind.Touch);
        await app.SettleAsync();
        Assert.True(row.Bounds.Y < before - 50, app.Tree());
    }

    [Fact]
    [Trait("Pictures", "yes")]
    public async Task ItLooksTheSame()
    {
        await using BrowserApp app = await OpenSampleAsync(Apps.Designer with { Width = 1366, Height = 768 });
        await app.AssertPictureAsync("designer");
        await app.SetColorSchemeAsync(UiColorScheme.Dark);
        await app.SettleAsync();
        await app.AssertPictureAsync("designer-dark");
    }

    [Fact]
    [Trait("Pictures", "yes")]
    public async Task ItLooksTheSameOnAPhone()
    {
        await using BrowserApp app = await BrowserApp.StartAsync(Apps.Designer with { Width = 390, Height = 844, PixelRatio = 2 });
        await app.AssertPictureAsync("designer-phone-start");
        await app.GetByAction("welcome-open-sample").TapAsync(UiPointerKind.Touch);
        await app.SettleAsync();
        await app.AssertPictureAsync("designer-phone");
    }

    // The Designer makes its rows taller once it has been touched, so a test that uses a finger has to from the start.
    private static async Task<BrowserApp> OpenSampleAsync(BrowserOptions options, UiPointerKind kind = UiPointerKind.Mouse)
    {
        BrowserApp app = await BrowserApp.StartAsync(options);
        await app.GetByAction("welcome-open-sample").TapAsync(kind);
        await app.SettleAsync();
        return app;
    }
}
