using ScratchGround;
using ScratchGround.Browser;
using ScratchGround.Browser.Engine;
using ScratchGround.Browser.Tabs;

namespace ScratchGround.Tests.Browser;

public sealed class TextSelectionAndBatchingTests
{
    [Fact]
    public async Task TabWorker_PrefersDisplayCommandsOverCpuRenderWhenAvailable()
    {
        var session = new DisplayCommandFakeSession();
        await using var worker = new TabWorker(session, activeTickInterval: TimeSpan.FromSeconds(10));

        worker.Navigate("https://example.com/");
        await worker.FlushAsync();

        Assert.Equal(0, session.CpuRenderCount);
        Assert.True(session.DisplayCommandBuildCount >= 1);
        Assert.NotNull(worker.LatestSnapshot.DisplayCommands);
        Assert.NotEmpty(worker.LatestSnapshot.DisplayCommands!);
    }

    [Fact]
    public async Task TabWorker_BatchesRapidQueuedInputBeforeRenderingOnce()
    {
        var session = new SlowInputFakeSession();
        await using var worker = new TabWorker(session, activeTickInterval: TimeSpan.FromSeconds(10));

        worker.Navigate("https://example.com/");
        await worker.FlushAsync();
        int rendersAfterLoad = session.DisplayCommandBuildCount;

        // Block the first queued TypeText briefly so the remaining 4 pile up in the channel.
        session.GateFirstInput = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        worker.TypeText("a");
        worker.TypeText("b");
        worker.TypeText("c");
        worker.TypeText("d");
        worker.TypeText("e");
        session.GateFirstInput.TrySetResult();

        await worker.FlushAsync();

        Assert.Equal("abcde", session.TypedText);
        // All 5 keystrokes were batched into far fewer than 5 renders (ideally 1).
        Assert.InRange(session.DisplayCommandBuildCount - rendersAfterLoad, 1, 2);
    }

    [Fact]
    public async Task BrowserScene_RendersSelectionHighlightAndCopiesOnCtrlC()
    {
        var fakeSession = new DisplayCommandFakeSession
        {
            SelectionRects = [new BrowserSelectionRect(12, 24, 140, 18)],
            SelectedText = "Highlighted web text"
        };
        var clipboard = new FakeClipboard();

        using var scene = new BrowserScene(
            new BrowserLaunchOptions(BrowserSessionMode.Browser, "https://example.com/"),
            sessionFactory: (_, _, _) => fakeSession,
            clipboard: clipboard);

        await scene.ActiveTab!.Worker!.FlushAsync();
        scene.AdvanceAnimations(0.1);

        var viewportBounds = new DrawRect(44, 36, 900, 700);
        var frame = new ElementFrame(
            new DrawRect(0, 0, 944, 760),
            [],
            [
                new ArrangedElement("root", "root", new DrawRect(0, 0, 944, 760), new ElementOptions()),
                new ArrangedElement("root/body", "body", new DrawRect(0, 36, 944, 700), new ElementOptions()),
                new ArrangedElement("root/body/web-viewport", "web-viewport", viewportBounds, new ElementOptions())
            ]);

        ElementFrame presented = scene.PresentFrame(frame);

        Assert.Contains(presented.CommandSources, s => s.ElementPath.EndsWith("/text-selection", StringComparison.Ordinal));
        Assert.Contains(presented.CommandSources, s => s.ElementPath.EndsWith("/page-display-list", StringComparison.Ordinal));

        bool handled = scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.KeyDown,
            PresentedFrame: presented,
            ElementPath: null,
            Key: WindowsUiKey.C,
            ClientX: 100,
            ClientY: 100,
            Dpi: 96,
            TimeSeconds: 0.2,
            Control: true));

        Assert.True(handled);
        Assert.Equal("Highlighted web text", clipboard.Text);
    }

    [Fact]
    public async Task StarlingPageHost_LoadsLocalHtmlProducesDisplayCommandsTypesInputAndSelectsText()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"starling-host-test-{Guid.NewGuid():N}.html");
        const string html = """
            <!doctype html>
            <html>
            <head><title>Local Host Test</title></head>
            <body style="margin: 20px; font-family: sans-serif;">
              <h1>Hello Starling</h1>
              <p>Selectable paragraph text for dragging across.</p>
              <input id="q" type="text" style="width: 240px; height: 28px;" />
            </body>
            </html>
            """;

        await File.WriteAllTextAsync(tempFile, html);
        try
        {
            string fileUrl = new Uri(tempFile).AbsoluteUri;
            await using var host = new StarlingPageHost(initialWidth: 800, initialHeight: 600, deviceScale: 1.0);

            BrowserPageResult nav = await host.NavigateAsync(fileUrl, CancellationToken.None);
            Assert.True(nav.IsOk, nav.ErrorMessage);
            Assert.Equal("Local Host Test", nav.State!.Title);

            IReadOnlyList<DrawCommand>? commands = await host.BuildDisplayCommandsAsync(CancellationToken.None);
            Assert.NotNull(commands);
            Assert.Contains(commands!, c => c is TextBoxCommand t && t.Text.Contains("Hello", StringComparison.Ordinal));
            Assert.Contains(commands!, c => c is TextBoxCommand t && t.Text.Contains("Starling", StringComparison.Ordinal));
            Assert.False(await host.NeedsRenderAsync(CancellationToken.None));

            // Drag across the paragraph text (find its approximate Y from the emitted TextBoxCommand).
            TextBoxCommand paragraphCmd = commands!
                .OfType<TextBoxCommand>()
                .First(t => t.Text.Contains("Selectable", StringComparison.Ordinal));

            double startX = paragraphCmd.Bounds.X + 2;
            double midY = paragraphCmd.Bounds.Y + paragraphCmd.Style.Size * 0.6;
            double endX = startX + 180;

            await host.MouseDownAsync(startX, midY, button: 0, shift: false, ctrl: false, alt: false, CancellationToken.None);
            BrowserPageState dragState = await host.MoveAsync(endX, midY, CancellationToken.None);
            BrowserPageResult upResult = await host.MouseUpAsync(endX, midY, button: 0, shift: false, ctrl: false, alt: false, CancellationToken.None);

            Assert.True(upResult.IsOk);
            Assert.NotNull(dragState.SelectionRects);
            Assert.NotEmpty(dragState.SelectionRects!);
            Assert.False(string.IsNullOrWhiteSpace(dragState.SelectedText));

            // Escape clears selection.
            BrowserPageState escState = await host.PressKeyAsync("Escape", shift: false, ctrl: false, alt: false, CancellationToken.None);
            Assert.Empty(escState.SelectionRects ?? []);
            Assert.Null(escState.SelectedText);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Fact]
    public async Task StarlingPageSessionAdapter_LoadsLocalHtmlRendersFrameAndBridgesClipboard()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"starling-session-test-{Guid.NewGuid():N}.html");
        const string html = """
            <!doctype html>
            <html>
            <head><title>PageSession Adapter Test</title></head>
            <body style="margin: 20px; font-family: sans-serif;">
              <h1>Hello PageSession</h1>
              <input id="q" type="text" style="width: 240px; height: 28px;" />
            </body>
            </html>
            """;
        await File.WriteAllTextAsync(tempFile, html);

        try
        {
            var clipboard = new FakeClipboard();
            clipboard.TryWriteText("from-os");
            await using var adapter = new StarlingPageSessionAdapter(640, 480, 1.0, clipboard);
            string fileUrl = new Uri(tempFile).AbsoluteUri;

            BrowserPageResult nav = await adapter.NavigateAsync(fileUrl, CancellationToken.None);
            Assert.True(nav.IsOk, nav.ErrorMessage);
            Assert.Equal("PageSession Adapter Test", nav.State!.Title);

            RgbaFrame frame = await adapter.RenderAsync(CancellationToken.None);
            Assert.Equal(640, frame.Width);
            Assert.Equal(480, frame.Height);
            Assert.Equal(640 * 480 * 4, frame.Rgba.Length);

            // Focus the text input via Tab, type text, paste from OS clipboard, select all, and copy back to OS clipboard.
            await adapter.PressKeyAsync("Tab", shift: false, ctrl: false, alt: false, CancellationToken.None);
            await adapter.TypeTextAsync("hi-", CancellationToken.None);
            await adapter.PressKeyAsync("v", shift: false, ctrl: true, alt: false, CancellationToken.None);
            await adapter.PressKeyAsync("a", shift: false, ctrl: true, alt: false, CancellationToken.None);
            await adapter.PressKeyAsync("c", shift: false, ctrl: true, alt: false, CancellationToken.None);

            Assert.Equal("hi-from-os", clipboard.Text);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Fact]
    public void ViewportController_MapsModifiedLetterShortcutsButNotPlainLetters()
    {
        Assert.False(ScratchGround.Browser.Viewport.BrowserViewportController.TryMapDomKey(WindowsUiKey.C, hasCommandModifier: false, out _));
        Assert.True(ScratchGround.Browser.Viewport.BrowserViewportController.TryMapDomKey(WindowsUiKey.C, hasCommandModifier: true, out string copyKey));
        Assert.Equal("c", copyKey);

        Assert.True(ScratchGround.Browser.Viewport.BrowserViewportController.TryMapDomKey(WindowsUiKey.V, hasCommandModifier: true, out string pasteKey));
        Assert.Equal("v", pasteKey);

        Assert.True(ScratchGround.Browser.Viewport.BrowserViewportController.TryMapDomKey(WindowsUiKey.A, hasCommandModifier: true, out string selectAllKey));
        Assert.Equal("a", selectAllKey);
    }

    private sealed class FakeClipboard : ITextClipboard
    {
        public string? Text { get; private set; }
        public string? ReadText() => Text;
        public bool TryWriteText(string text)
        {
            Text = text;
            return true;
        }
    }

    private class DisplayCommandFakeSession : IBrowserPageSession
    {
        private string currentUrl = string.Empty;
        private bool dirty;

        public int CpuRenderCount { get; private set; }
        public int DisplayCommandBuildCount { get; private set; }
        public IReadOnlyList<BrowserSelectionRect> SelectionRects { get; set; } = [];
        public string? SelectedText { get; set; }

        protected BrowserPageState State() => new(
            Url: currentUrl,
            Title: "Fake Page",
            ViewportWidth: 800,
            ViewportHeight: 600,
            ScrollX: 0,
            ScrollY: 0,
            History: string.IsNullOrEmpty(currentUrl) ? [] : [currentUrl],
            HistoryIndex: string.IsNullOrEmpty(currentUrl) ? -1 : 0,
            CanGoBack: false,
            CanGoForward: false,
            SelectionRects: SelectionRects,
            SelectedText: SelectedText,
            HasActiveAnimations: false);

        public Task<BrowserPageResult> NavigateAsync(string url, CancellationToken ct)
        {
            currentUrl = url;
            dirty = true;
            return Task.FromResult(BrowserPageResult.Ok(State()));
        }

        public Task<BrowserPageResult> BackAsync(CancellationToken ct) => Task.FromResult(BrowserPageResult.Ok(State()));
        public Task<BrowserPageResult> ForwardAsync(CancellationToken ct) => Task.FromResult(BrowserPageResult.Ok(State()));
        public Task<BrowserPageResult> ReloadAsync(CancellationToken ct) => Task.FromResult(BrowserPageResult.Ok(State()));
        public Task<BrowserPageState> ResizeAsync(int cssWidth, int cssHeight, CancellationToken ct) => Task.FromResult(State());
        public Task<BrowserPageState> SetDeviceScaleAsync(double scale, CancellationToken ct) => Task.FromResult(State());
        public Task<BrowserPageState> ScrollToAsync(double x, double y, CancellationToken ct) => Task.FromResult(State());
        public Task<BrowserPageState> ScrollAsync(double x, double y, double deltaX, double deltaY, CancellationToken ct) => Task.FromResult(State());
        public Task<BrowserPageState> MoveAsync(double x, double y, CancellationToken ct) => Task.FromResult(State());
        public Task<BrowserPageState> MouseDownAsync(double x, double y, int button, bool shift, bool ctrl, bool alt, CancellationToken ct) => Task.FromResult(State());
        public Task<BrowserPageResult> MouseUpAsync(double x, double y, int button, bool shift, bool ctrl, bool alt, CancellationToken ct) => Task.FromResult(BrowserPageResult.Ok(State()));
        public virtual Task<BrowserPageState> TypeTextAsync(string text, CancellationToken ct) { dirty = true; return Task.FromResult(State()); }
        public Task<BrowserPageState> PressKeyAsync(string key, bool shift, bool ctrl, bool alt, CancellationToken ct) => Task.FromResult(State());
        public Task<BrowserPageState> AdvanceAsync(long? elapsedMs, CancellationToken ct) => Task.FromResult(State());
        public Task<bool> NeedsRenderAsync(CancellationToken ct) => Task.FromResult(dirty);

        public Task<RgbaFrame> RenderAsync(CancellationToken ct)
        {
            CpuRenderCount++;
            dirty = false;
            return Task.FromResult(new RgbaFrame(1, 1, [255, 255, 255, 255]));
        }

        public Task<IReadOnlyList<DrawCommand>?> BuildDisplayCommandsAsync(CancellationToken ct)
        {
            DisplayCommandBuildCount++;
            dirty = false;
            IReadOnlyList<DrawCommand> cmds = [new RoundedRectangleCommand(new DrawRect(0, 0, 800, 600), 0, new DrawColor(1, 1, 1))];
            return Task.FromResult<IReadOnlyList<DrawCommand>?>(cmds);
        }

        public Task<BrowserPageState> GetStateAsync(CancellationToken ct) => Task.FromResult(State());
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class SlowInputFakeSession : DisplayCommandFakeSession
    {
        public TaskCompletionSource? GateFirstInput { get; set; }
        public string TypedText { get; private set; } = string.Empty;

        public override async Task<BrowserPageState> TypeTextAsync(string text, CancellationToken ct)
        {
            if (GateFirstInput is { } gate)
            {
                GateFirstInput = null;
                await gate.Task.WaitAsync(ct).ConfigureAwait(false);
            }

            TypedText += text;
            return await base.TypeTextAsync(text, ct).ConfigureAwait(false);
        }
    }
}
