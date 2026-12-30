# ScratchGround.Testing.Browser

Runs a published ScratchGround web app in a real browser for tests, through [Playwright](https://playwright.dev/dotnet/).
The steps are the same as `ScratchGround.Testing`'s headless app, and it can take and compare pictures.

```csharp
await using var app = await BrowserApp.StartAsync(new BrowserOptions("artifacts/app/wwwroot", "app") { Width = 390, Height = 844 });
await app.Get("increment").TapAsync(UiPointerKind.Touch);
await app.AssertPictureAsync("counted");
```

1. The app references `ScratchGround.Automation` in debug and test builds, and calls `UiAutomation.AttachAsync(canvas)`
   after `MountAsync`.
2. Publish it with `-p:UiAutomation=true`.
3. Install a browser once: `pwsh bin/Debug/net11.0/playwright.ps1 install chromium`.

Fingers and pens need Chromium. See [docs/testing.md](https://github.com/hovrawl/ScratchGround/blob/main/docs/testing.md).
