namespace ScratchGround.Testing.Browser.Tests;

/// <summary>The web demo used as a person would, through the browser's own input. ScratchGround.Testing.Tests does most of
/// this headless; these check that the real page agrees.</summary>
public sealed class DemoTests
{
    [Theory]
    [InlineData(UiPointerKind.Mouse)]
    [InlineData(UiPointerKind.Touch)]
    [InlineData(UiPointerKind.Pen)]
    public async Task TapsReachTheButton(UiPointerKind kind)
    {
        await using BrowserApp app = await BrowserApp.StartAsync(Apps.Demo);
        await app.Get("increment").TapAsync(kind);
        await app.Get("increment").TapAsync(kind);
        Assert.Equal("Clicked 2 times", app.Get("increment").Text);
    }

    [Fact]
    public async Task TypingAndShortcutsReachTheEditor()
    {
        await using BrowserApp app = await BrowserApp.StartAsync(Apps.Demo);
        await app.Get("name").TapAsync();
        await app.PressKeyAsync(UiKey.A, UiModifiers.Control);
        await app.TypeAsync("Héllo 😀 World");
        Assert.Equal("Héllo 😀 World", app.Get("name").Text);

        await app.PressKeyAsync(UiKey.Backspace);
        Assert.Equal("Héllo 😀 Worl", app.Get("name").Text);

        await app.Get("notes").TapAsync();
        await app.PressKeyAsync(UiKey.A, UiModifiers.Control);
        await app.TypeAsync("one\ntwo");
        Assert.Equal("one\ntwo", app.Get("notes").Text);
    }

    [Fact]
    public async Task AFingerScrollsThePageAndTheButtonUnderItIsNotTapped()
    {
        await using BrowserApp app = await BrowserApp.StartAsync(Apps.Demo with { Width = 390, Height = 480, PixelRatio = 2 });
        float before = app.Get("title").Bounds.Y;
        await app.Get("increment").DragByAsync(0, -120, UiPointerKind.Touch);
        await app.SettleAsync();

        Assert.True(app.Get("title").Bounds.Y < before - 100, app.Tree());
        await app.Get("increment").ScrollIntoViewAsync();
        Assert.Equal("Clicked 0 times", app.Get("increment").Text);
    }

    [Fact]
    public async Task TheWheelReachesWhatIsOutOfView()
    {
        await using BrowserApp app = await BrowserApp.StartAsync(Apps.Demo with { Width = 390, Height = 480 });
        Assert.False(app.Get("swatch-11").IsVisible);
        await app.Get("swatch-11").ScrollIntoViewAsync();
        await app.Get("swatch-11").TapAsync();
        Assert.Contains("Picked: Colour 12", app.Get("status").Text);
    }

    [Fact]
    public async Task TheAppFollowsTheWindow()
    {
        await using BrowserApp app = await BrowserApp.StartAsync(Apps.Demo);
        await app.ResizeAsync(700, 500);
        Assert.Equal(new DrawRect(0, 0, 700, 500), app.Frame.Viewport);
    }

    [Theory]
    [InlineData(320, 568)]
    [InlineData(390, 844)]
    [InlineData(1280, 800)]
    public async Task EverythingFitsWithTheBrowsersOwnText(int width, int height)
    {
        await using BrowserApp app = await BrowserApp.StartAsync(Apps.Demo with { Width = width, Height = height });
        await app.AssertNoOverflowAsync();
    }

    [Fact]
    [Trait("Pictures", "yes")]
    public async Task ItLooksTheSame()
    {
        await using BrowserApp app = await BrowserApp.StartAsync(Apps.Demo);
        await app.AssertPictureAsync("demo");
        await app.Get("increment").TapAsync();
        await app.AssertPictureAsync("demo-clicked");
    }

    [Theory]
    [Trait("Pictures", "yes")]
    [InlineData(UiColorScheme.Light)]
    [InlineData(UiColorScheme.Dark)]
    public async Task ItLooksTheSameOnAPhone(UiColorScheme scheme)
    {
        await using BrowserApp app = await BrowserApp.StartAsync(
            Apps.Demo with { Width = 390, Height = 844, PixelRatio = 2, ColorScheme = scheme });
        await app.AssertPictureAsync($"demo-phone-{scheme.ToString().ToLowerInvariant()}");
    }
}
