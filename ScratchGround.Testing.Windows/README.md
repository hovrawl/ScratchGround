# ScratchGround.Testing.Windows

Runs a ScratchGround Windows app's own window in a test. The steps are the same as `ScratchGround.Testing`'s headless app,
and it can take and compare pictures.

```csharp
await using var app = await WindowsApp.StartAsync(() => new NotesWindow(), new WindowsOptions { Width = 900, Height = 600 });
await app.Get("new-note").TapAsync();
await app.TypeAsync("Buy milk");
await app.AssertPictureAsync("new-note");
```

The window shows on the desktop while the test runs, but takes no notice of your own mouse and keyboard. The app needs no
changes. See [docs/testing.md](https://github.com/hovrawl/ScratchGround/blob/main/docs/testing.md).
