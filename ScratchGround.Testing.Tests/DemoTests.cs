using ScratchGround.Web.Scenes;

namespace ScratchGround.Testing.Tests;

/// <summary>The browser demo's own canvas, used as a person would.</summary>
public sealed class DemoTests
{
    private static readonly HeadlessOptions Phone = new(390, 480) { PixelRatio = 2 };

    private static HeadlessApp Start(HeadlessOptions? options = null) =>
        HeadlessApp.Start(() => new DemoCanvas("app", "a test"), options);

    [Theory]
    [InlineData(UiPointerKind.Mouse)]
    [InlineData(UiPointerKind.Touch)]
    public async Task TapsReachTheButton(UiPointerKind kind)
    {
        await using var app = Start();
        await app.Get("increment").TapAsync(kind);
        await app.GetByText("Clicked 1 time").TapAsync(kind);
        Assert.Equal("Clicked 2 times", app.Get("increment").Text);

        await app.GetByAction("reset").TapAsync(kind);
        Assert.Equal("Clicked 0 times", app.Get("increment").Text);
    }

    [Fact]
    public async Task TypingReplacesTheSelectedTextAndCopyReachesTheClipboard()
    {
        await using var app = Start();
        await app.Get("name").TapAsync();
        Assert.True(app.IsTakingText);
        await app.PressKeyAsync(UiKey.A, HeadlessModifiers.Control);
        await app.TypeAsync("Héllo 😀 World");
        Assert.Equal("Héllo 😀 World", app.Get("name").Text);

        await app.PressKeyAsync(UiKey.A, HeadlessModifiers.Control);
        await app.PressKeyAsync(UiKey.C, HeadlessModifiers.Control);
        Assert.Equal("Héllo 😀 World", app.ClipboardText);

        await app.PasteAsync("pasted");
        Assert.Equal("pasted", app.Get("name").Text);
    }

    [Fact]
    public async Task EnterAddsALineOnlyToTheEditorWithSeveral()
    {
        await using var app = Start();
        await app.Get("notes").TapAsync();
        await app.PressKeyAsync(UiKey.A, HeadlessModifiers.Control);
        await app.TypeAsync("one\ntwo");
        Assert.Equal("one\ntwo", app.Get("notes").Text);
    }

    [Fact]
    public async Task ADoubleTapSelectsAWordAndTwoTapsDoNot()
    {
        await using var app = Start();
        string word = new('w', 200); // wide enough to be under the middle of the field
        await app.Get("name").TapAsync();
        await app.PressKeyAsync(UiKey.A, HeadlessModifiers.Control);
        await app.TypeAsync(word);

        await app.Get("name").TapAsync();
        await app.Get("name").TapAsync();
        await app.TypeAsync("w");
        Assert.Equal(word + "w", app.Get("name").Text);

        await app.Get("name").DoubleTapAsync();
        await app.TypeAsync("x");
        Assert.Equal("x", app.Get("name").Text);
    }

    [Fact]
    public async Task AnAnimationRunsOnTheTestsClockAndTheAppIsStillOtherwise()
    {
        await using var app = Start();
        await app.SettleAsync();
        int still = app.FramesDrawn;
        await app.AdvanceAsync(10);
        Assert.Equal(still, app.FramesDrawn);

        await app.Get("animate").TapAsync();
        Assert.True(app.IsAnimating);
        int before = app.FramesDrawn;
        await app.AdvanceAsync(1);
        Assert.InRange(app.FramesDrawn - before, 59, 61);
        var never = await Assert.ThrowsAsync<HeadlessAppException>(() => app.SettleAsync(1));
        Assert.StartsWith("The app was still animating after 1 s.", never.Message);

        await app.Get("animate").TapAsync();
        await app.SettleAsync();
        Assert.False(app.IsAnimating);
    }

    [Fact]
    public async Task AFingerScrollsThePageAndTheButtonUnderItIsNotTapped()
    {
        await using var app = Start(Phone);
        float before = app.Get("title").Bounds.Y;
        await app.Get("increment").DragByAsync(0, -120, UiPointerKind.Touch);
        await app.SettleAsync();

        Assert.True(app.Get("title").Bounds.Y < before - 100, app.Tree());
        await app.Get("increment").ScrollIntoViewAsync();
        Assert.Equal("Clicked 0 times", app.Get("increment").Text);
    }

    [Fact]
    public async Task SomethingOutOfViewHasToBeScrolledToFirst()
    {
        await using var app = Start(Phone);
        HeadlessElement last = app.Get("swatch-11");
        Assert.True(last.Exists);
        Assert.False(last.IsVisible);
        var hidden = await Assert.ThrowsAsync<HeadlessAppException>(() => last.TapAsync());
        Assert.StartsWith("'swatch-11' is out of view", hidden.Message);

        await app.Get("swatches").DragByAsync(-300, 0, UiPointerKind.Touch);
        await app.SettleAsync();
        await last.TapAsync();
        Assert.Contains("Picked: Colour 12", app.Get("status").Text);
    }

    [Theory]
    [InlineData(390, 480)]
    [InlineData(800, 480)]
    public async Task ASidewaysWheelOverTheSwatchesScrollsThemAndNotThePage(float width, float height)
    {
        await using var app = Start(new HeadlessOptions(width, height));
        float title = app.Get("title").Bounds.Y;
        float before = app.Get("swatch-0").Bounds.X;
        await app.Get("swatch-2").WheelAsync(120, horizontal: true);
        Assert.True(app.Get("swatch-0").Bounds.X < before);
        await app.Get("swatch-11").ScrollIntoViewAsync();
        Assert.True(app.Get("swatch-11").IsVisible);
        Assert.Equal(title, app.Get("title").Bounds.Y);
    }

    [Fact]
    public async Task ThePageScrollsAFieldAboveThePhonesKeyboard()
    {
        await using var app = Start(Phone);
        await app.Get("notes").ScrollIntoViewAsync();
        await app.Get("notes").TapAsync(UiPointerKind.Touch);
        await app.SetKeyboardHeightAsync(260);
        await app.SettleAsync();
        DrawRect notes = app.Get("notes").Bounds;
        Assert.True(notes.Y >= 0 && notes.Bottom <= 480 - 260 + 0.5f, app.Tree());
    }

    [Fact]
    public async Task ScrollingToAnElementTurnsTheWheelOverThePage()
    {
        await using var app = Start(Phone);
        HeadlessElement status = app.Get("status");
        Assert.False(status.IsVisible);
        await status.ScrollIntoViewAsync();
        Assert.True(status.IsVisible);
        Assert.False(app.Get("title").IsVisible);
        await app.Get("title").ScrollIntoViewAsync();
        Assert.True(app.Get("title").IsVisible);
    }

    [Theory]
    [InlineData(390, 844)]
    [InlineData(820, 1180)]
    [InlineData(1280, 800)]
    public async Task NothingOverflowsAtAnySize(float width, float height)
    {
        await using var app = Start();
        await app.ResizeAsync(width, height);
        app.AssertNoOverflow();
    }

    [Fact]
    public async Task HoveringShowsTheElementsCursor()
    {
        await using var app = Start();
        await app.Get("increment").HoverAsync();
        Assert.Equal(UiCursor.Pointer, app.Cursor);
        await app.Get("name").HoverAsync();
        Assert.Equal(UiCursor.Text, app.Cursor);
        await app.PointerMoveAsync(-5, 40, UiPointerKind.Mouse);
        Assert.Equal(UiCursor.Default, app.Cursor);
    }

    [Fact]
    public void TheTreeReadsLikeTheScreen()
    {
        using var app = Start();
        string tree = app.Tree();
        Assert.Contains("increment [increment]", tree);
        Assert.Contains("label \"Clicked 0 times\"", tree);
        Assert.StartsWith("root ", tree);
        Assert.StartsWith("buttons ", app.Get("buttons").Tree());
    }
}
