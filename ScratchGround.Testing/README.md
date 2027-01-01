# ScratchGround.Testing

Runs a ScratchGround app in an ordinary test, with no window and no browser: start its canvas, find elements, tap,
type, drag and scroll, move time by hand, and check what is on screen. It works with any test framework, on any
machine .NET runs on.

```csharp
[Fact]
public async Task CountsClicks()
{
    await using var app = HeadlessApp.Start(() => new CounterCanvas(), new HeadlessOptions(390, 844));

    await app.Get("increment").TapAsync(UiPointerKind.Touch);

    Assert.Equal("Clicked 1 time", app.Get("count").Text);
    await app.AssertNoOverflowAsync();
}
```

It runs the app's own `BrowserUiCanvas` on the real browser host (`ScratchGround.Ui.Browser`), so presses, drags,
capture, focus and frames follow the host's own code. Only the page is a stand-in. Nothing is drawn, and text widths are
approximate: check looks and exact text fit in a real browser with `ScratchGround.Testing.Browser`, which takes the same
steps.

Reference it from test projects only. The guide is [docs/testing.md](https://github.com/hovrawl/ScratchGround/blob/main/docs/testing.md).
