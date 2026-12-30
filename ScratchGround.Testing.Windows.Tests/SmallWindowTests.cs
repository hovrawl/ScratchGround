namespace ScratchGround.Testing.Windows.Tests;

/// <summary>What a test does reaches a window as Windows' own messages.</summary>
public sealed class SmallWindowTests
{
    [Fact]
    public async Task TapsHoversAndTheWheelReachTheWindow()
    {
        await using WindowsApp app = await WindowsApp.StartAsync(() => new SmallWindow());
        await app.Get("tap").TapAsync();
        await app.Get("tap").TapAsync();
        Assert.Equal("Tapped 2", app.Get("tap").Text);

        await app.Get("root").WheelAsync(-120);
        Assert.Equal("-120", app.Get("wheel").Text);
    }

    [Fact]
    public async Task KeysTypeWhatTheKeyboardWould()
    {
        await using WindowsApp app = await WindowsApp.StartAsync(() => new SmallWindow());
        await app.TypeAsync("Héllo 😀 World 42");
        Assert.Equal("Héllo 😀 World 42", app.Get("typed").Text);

        await app.PressKeyAsync(UiKey.S, UiModifiers.Control | UiModifiers.Shift);
        Assert.Equal("Ctrl+Shift+S", app.Get("keys").Text);
        Assert.Equal("Héllo 😀 World 42", app.Get("typed").Text);
    }

    [Fact]
    public async Task ItResizesAndSettles()
    {
        await using WindowsApp app = await WindowsApp.StartAsync(() => new SmallWindow(), new WindowsOptions { Width = 500, Height = 350 });
        Assert.Equal(new DrawRect(0, 0, 500, 350), app.Frame.Viewport);
        await app.ResizeAsync(300, 200);
        Assert.Equal(new DrawRect(0, 0, 300, 200), app.Frame.Viewport);

        await app.Get("spin").TapAsync();
        Assert.True(app.IsBusy);
        await Assert.ThrowsAsync<UiTestException>(() => app.SettleAsync(0.3));
        await app.Get("spin").TapAsync();
        await app.SettleAsync();
    }

    [Fact]
    public async Task WhatTheAppThrowsFailsTheStep()
    {
        await using WindowsApp app = await WindowsApp.StartAsync(() => new SmallWindow());
        var failure = await Assert.ThrowsAsync<UiTestException>(() => app.Get("break").TapAsync());
        Assert.Contains("The app threw and stopped: It broke.", failure.Message);
        Assert.IsType<InvalidOperationException>(failure.InnerException);
    }

    [Fact]
    [Trait("Pictures", "yes")]
    public async Task ItLooksTheSame()
    {
        await using WindowsApp app = await WindowsApp.StartAsync(() => new SmallWindow());
        await app.AssertPictureAsync("small");
        await app.Get("tap").HoverAsync();
        await app.SetColorSchemeAsync(UiColorScheme.Dark);
        await app.AssertPictureAsync("small-dark-hover");
    }
}
