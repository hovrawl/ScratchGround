using ScratchGround.Browser.Starling.Engine;
using ScratchGround.Browser.Starling.Tabs;

namespace ScratchGround.Tests.Browser;

public sealed class TabWorkerTests
{
    [Fact]
    public async Task NavigateRendersInitialFrameWhenActive()
    {
        var fake = new FakeBrowserPageSession();
        await using var worker = new TabWorker(
            fake,
            TabLifecycleState.Active,
            activeTickInterval: TimeSpan.FromMilliseconds(20),
            backgroundTickInterval: TimeSpan.FromMilliseconds(20));

        worker.Navigate("https://example.com/");
        await worker.FlushAsync();

        TabRenderSnapshot snapshot = worker.LatestSnapshot;
        Assert.False(snapshot.IsLoading);
        Assert.Null(snapshot.ErrorMessage);
        Assert.Equal("https://example.com/", snapshot.Url);
        Assert.Equal("Page https://example.com/", snapshot.Title);
        Assert.Equal(1L, snapshot.FrameGeneration);
        Assert.Equal(2, snapshot.FrameWidth);
        Assert.Equal(2, snapshot.FrameHeight);
        Assert.Equal(1, fake.RenderCount);

        var surface = new PixelSurface();
        long observedFrameGen = 0;
        Assert.True(worker.TryUpdateFrame(surface, ref observedFrameGen, out PixelImage? frame));
        Assert.NotNull(frame);
        Assert.Equal(2, frame!.Width);
        Assert.Equal(2, frame.Height);
        Assert.Equal(1L, observedFrameGen);
        Assert.Equal(1UL, surface.Version);
        // Re-reading without a new render is a no-op.
        Assert.False(worker.TryUpdateFrame(surface, ref observedFrameGen, out _));
    }

    [Fact]
    public async Task BackgroundLiveTicksAdvanceWithoutRenderingUntilReactivated()
    {
        var fake = new FakeBrowserPageSession();
        await using var worker = new TabWorker(
            fake,
            TabLifecycleState.Active,
            activeTickInterval: TimeSpan.FromMilliseconds(15),
            backgroundTickInterval: TimeSpan.FromMilliseconds(15));

        worker.Navigate("https://example.com/");
        await worker.FlushAsync();
        int rendersAfterLoad = fake.RenderCount;

        worker.SetLifecycleState(TabLifecycleState.BackgroundLive);
        await worker.FlushAsync();

        int advancesBefore = fake.AdvanceCount;
        fake.Dirty = true;
        await Task.Delay(90);

        Assert.True(fake.AdvanceCount > advancesBefore, "BackgroundLive should continue calling AdvanceAsync.");
        Assert.Equal(rendersAfterLoad, fake.RenderCount);

        worker.SetLifecycleState(TabLifecycleState.Active);
        await worker.FlushAsync();

        Assert.True(fake.RenderCount > rendersAfterLoad, "Returning to Active should trigger a fresh render.");
    }

    [Fact]
    public async Task PausedStopsAdvanceAndRenderWithoutDisposingSession()
    {
        var fake = new FakeBrowserPageSession();
        await using var worker = new TabWorker(
            fake,
            TabLifecycleState.Active,
            activeTickInterval: TimeSpan.FromMilliseconds(15),
            backgroundTickInterval: TimeSpan.FromMilliseconds(15));

        worker.Navigate("https://example.com/");
        await worker.FlushAsync();

        worker.SetLifecycleState(TabLifecycleState.Paused);
        await worker.FlushAsync();

        int advancesWhilePausedStart = fake.AdvanceCount;
        int rendersWhilePausedStart = fake.RenderCount;
        fake.Dirty = true;

        await Task.Delay(90);

        Assert.Equal(advancesWhilePausedStart, fake.AdvanceCount);
        Assert.Equal(rendersWhilePausedStart, fake.RenderCount);
        Assert.False(fake.Disposed);
    }

    [Fact]
    public async Task DisposeAsyncDisposesUnderlyingSessionCleanly()
    {
        var fake = new FakeBrowserPageSession();
        var worker = new TabWorker(fake, TabLifecycleState.Active);

        worker.Navigate("https://example.com/");
        await worker.FlushAsync();
        await worker.DisposeAsync();

        Assert.True(fake.Disposed);
    }

    [Fact]
    public async Task SlowMouseUpPublishesLoadingStateUntilNavigationCompletes()
    {
        var fake = new FakeBrowserPageSession();
        await using var worker = new TabWorker(
            fake,
            TabLifecycleState.Active,
            activeTickInterval: TimeSpan.FromMilliseconds(500),
            backgroundTickInterval: TimeSpan.FromMilliseconds(500),
            clickNavigationFeedbackDelay: TimeSpan.FromMilliseconds(15));

        worker.Navigate("https://example.com/");
        await worker.FlushAsync();
        int rendersBeforeClick = fake.RenderCount;

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fake.MouseUpGate = gate;
        fake.MouseUpNavigatesToUrl = "https://example.com/next";

        worker.MouseUp(120, 80, button: 0, shift: false, ctrl: false, alt: false);

        // Wait until the click-navigation delay publishes IsLoading = true.
        bool sawLoading = false;
        for (int attempt = 0; attempt < 40; attempt++)
        {
            if (worker.LatestSnapshot.IsLoading)
            {
                sawLoading = true;
                break;
            }
            await Task.Delay(10);
        }

        Assert.True(sawLoading, "Pending MouseUp navigation should publish IsLoading = true.");
        Assert.Equal("Navigating…", worker.LatestSnapshot.NavigationStatus);

        gate.SetResult();
        await worker.FlushAsync();

        TabRenderSnapshot completed = worker.LatestSnapshot;
        Assert.False(completed.IsLoading);
        Assert.Null(completed.NavigationStatus);
        Assert.Equal("https://example.com/next", completed.Url);
        Assert.True(fake.RenderCount > rendersBeforeClick, "URL change from MouseUp should force a fresh render.");
    }

    [Fact]
    public async Task FastMouseUpDoesNotFlashLoadingState()
    {
        var fake = new FakeBrowserPageSession();
        await using var worker = new TabWorker(
            fake,
            TabLifecycleState.Active,
            activeTickInterval: TimeSpan.FromMilliseconds(500),
            backgroundTickInterval: TimeSpan.FromMilliseconds(500),
            clickNavigationFeedbackDelay: TimeSpan.FromMilliseconds(200));

        worker.Navigate("https://example.com/");
        await worker.FlushAsync();

        worker.MouseUp(50, 50, button: 0, shift: false, ctrl: false, alt: false);
        await worker.FlushAsync();

        Assert.False(worker.LatestSnapshot.IsLoading);
        Assert.Null(worker.LatestSnapshot.NavigationStatus);
    }

    [Fact]
    public async Task MovePointerCoalescesRapidMovesSoClicksAreNotBacklogged()
    {
        var fake = new FakeBrowserPageSession();
        await using var worker = new TabWorker(
            fake,
            TabLifecycleState.Active,
            activeTickInterval: TimeSpan.FromMilliseconds(500),
            backgroundTickInterval: TimeSpan.FromMilliseconds(500));

        var navGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fake.NavigateGate = navGate;
        worker.Navigate("https://example.com/");

        // Enqueue 50 rapid moves while the worker is busy on Navigate.
        for (int i = 1; i <= 50; i++)
        {
            worker.MovePointer(i, i * 2);
        }

        navGate.SetResult();
        await worker.FlushAsync();

        int moveCount = fake.Operations.Count(op => op.StartsWith("Move:", StringComparison.Ordinal));
        Assert.Equal(1, moveCount);
        Assert.Contains("Move:50,100", fake.Operations);
    }

    [Fact]
    public async Task ResizeCoalescesRapidWindowResizesToLatestDimensions()
    {
        var fake = new FakeBrowserPageSession();
        int publishCount = 0;
        await using var worker = new TabWorker(
            fake,
            TabLifecycleState.Active,
            activeTickInterval: TimeSpan.FromMilliseconds(500),
            backgroundTickInterval: TimeSpan.FromMilliseconds(500),
            onSnapshotPublished: () => Interlocked.Increment(ref publishCount));

        var navGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fake.NavigateGate = navGate;
        worker.Navigate("https://example.com/");

        for (int i = 1; i <= 20; i++)
        {
            worker.Resize(800 + i * 10, 600 + i * 5);
        }

        navGate.SetResult();
        await worker.FlushAsync();

        int resizeCount = fake.Operations.Count(op => op.StartsWith("Resize:", StringComparison.Ordinal));
        Assert.Equal(1, resizeCount);
        Assert.Contains("Resize:1000x700", fake.Operations);
        Assert.True(Volatile.Read(ref publishCount) > 0);
    }
}

internal sealed class FakeBrowserPageSession : IBrowserPageSession
{
    private readonly List<string> history = [];
    private int historyIndex = -1;
    private int width = 2;
    private int height = 2;
    private double scrollX;
    private double scrollY;
    private string currentUrl = string.Empty;
    private string currentTitle = string.Empty;

    public bool Dirty { get; set; }
    public bool FailNextNavigation { get; set; }
    public TaskCompletionSource? NavigateGate { get; set; }
    public TaskCompletionSource? MouseUpGate { get; set; }
    public string? MouseUpNavigatesToUrl { get; set; }
    public bool Disposed { get; private set; }
    public int AdvanceCount => Volatile.Read(ref advanceCount);
    public int RenderCount => Volatile.Read(ref renderCount);
    public List<string> Operations { get; } = [];

    private int advanceCount;
    private int renderCount;

    public async Task<BrowserPageResult> NavigateAsync(string url, CancellationToken ct)
    {
        Operations.Add($"Navigate:{url}");
        if (NavigateGate is { } gate)
        {
            NavigateGate = null;
            await gate.Task.WaitAsync(ct).ConfigureAwait(false);
        }

        if (FailNextNavigation)
        {
            FailNextNavigation = false;
            return BrowserPageResult.Fail("Simulated network failure");
        }

        currentUrl = url;
        currentTitle = $"Page {url}";
        if (historyIndex < history.Count - 1)
        {
            history.RemoveRange(historyIndex + 1, history.Count - historyIndex - 1);
        }
        history.Add(url);
        historyIndex = history.Count - 1;
        scrollX = 0;
        scrollY = 0;
        Dirty = true;
        return BrowserPageResult.Ok(BuildState());
    }

    public Task<BrowserPageResult> BackAsync(CancellationToken ct)
    {
        Operations.Add("Back");
        if (historyIndex > 0)
        {
            historyIndex--;
            currentUrl = history[historyIndex];
            currentTitle = $"Page {currentUrl}";
            Dirty = true;
        }
        return Task.FromResult(BrowserPageResult.Ok(BuildState()));
    }

    public Task<BrowserPageResult> ForwardAsync(CancellationToken ct)
    {
        Operations.Add("Forward");
        if (historyIndex + 1 < history.Count)
        {
            historyIndex++;
            currentUrl = history[historyIndex];
            currentTitle = $"Page {currentUrl}";
            Dirty = true;
        }
        return Task.FromResult(BrowserPageResult.Ok(BuildState()));
    }

    public Task<BrowserPageResult> ReloadAsync(CancellationToken ct)
    {
        Operations.Add("Reload");
        Dirty = true;
        return Task.FromResult(BrowserPageResult.Ok(BuildState()));
    }

    public Task<BrowserPageState> ResizeAsync(int cssWidth, int cssHeight, CancellationToken ct)
    {
        Operations.Add($"Resize:{cssWidth}x{cssHeight}");
        width = Math.Max(1, cssWidth);
        height = Math.Max(1, cssHeight);
        Dirty = true;
        return Task.FromResult(BuildState());
    }

    public Task<BrowserPageState> SetDeviceScaleAsync(double scale, CancellationToken ct)
    {
        Operations.Add($"Scale:{scale:0.##}");
        Dirty = true;
        return Task.FromResult(BuildState());
    }

    public Task<BrowserPageState> ScrollToAsync(double x, double y, CancellationToken ct)
    {
        Operations.Add($"ScrollTo:{x:0.##},{y:0.##}");
        scrollX = x;
        scrollY = y;
        Dirty = true;
        return Task.FromResult(BuildState());
    }

    public Task<BrowserPageState> ScrollAsync(double x, double y, double deltaX, double deltaY, CancellationToken ct)
    {
        Operations.Add($"Scroll:{deltaX:0.##},{deltaY:0.##}");
        scrollX = Math.Max(0, scrollX + deltaX);
        scrollY = Math.Max(0, scrollY + deltaY);
        Dirty = true;
        return Task.FromResult(BuildState());
    }

    public Task<BrowserPageState> MoveAsync(double x, double y, CancellationToken ct)
    {
        Operations.Add($"Move:{x:0.##},{y:0.##}");
        return Task.FromResult(BuildState());
    }

    public Task<BrowserPageState> MouseDownAsync(double x, double y, int button, bool shift, bool ctrl, bool alt, CancellationToken ct)
    {
        Operations.Add($"MouseDown:{x:0.##},{y:0.##}:{button}");
        return Task.FromResult(BuildState());
    }

    public async Task<BrowserPageResult> MouseUpAsync(double x, double y, int button, bool shift, bool ctrl, bool alt, CancellationToken ct)
    {
        Operations.Add($"MouseUp:{x:0.##},{y:0.##}:{button}");
        if (MouseUpGate is { } gate)
        {
            MouseUpGate = null;
            await gate.Task.WaitAsync(ct).ConfigureAwait(false);
        }

        if (MouseUpNavigatesToUrl is { } nextUrl)
        {
            MouseUpNavigatesToUrl = null;
            currentUrl = nextUrl;
            currentTitle = $"Page {nextUrl}";
            if (historyIndex < history.Count - 1)
            {
                history.RemoveRange(historyIndex + 1, history.Count - historyIndex - 1);
            }
            history.Add(nextUrl);
            historyIndex = history.Count - 1;
            Dirty = true;
        }

        return BrowserPageResult.Ok(BuildState());
    }

    public Task<BrowserPageState> TypeTextAsync(string text, CancellationToken ct)
    {
        Operations.Add($"Type:{text}");
        Dirty = true;
        return Task.FromResult(BuildState());
    }

    public Task<BrowserPageState> PressKeyAsync(string key, bool shift, bool ctrl, bool alt, CancellationToken ct)
    {
        Operations.Add($"Key:{key}");
        return Task.FromResult(BuildState());
    }

    public Task<BrowserPageState> AdvanceAsync(long? elapsedMs, CancellationToken ct)
    {
        Interlocked.Increment(ref advanceCount);
        return Task.FromResult(BuildState());
    }

    public Task<bool> NeedsRenderAsync(CancellationToken ct)
    {
        return Task.FromResult(Dirty);
    }

    public Task<RgbaFrame> RenderAsync(CancellationToken ct)
    {
        Interlocked.Increment(ref renderCount);
        Dirty = false;
        int w = Math.Min(width, 4);
        int h = Math.Min(height, 4);
        byte[] rgba = new byte[w * h * 4];
        for (int i = 0; i < rgba.Length; i += 4)
        {
            rgba[i] = 32;
            rgba[i + 1] = 64;
            rgba[i + 2] = 128;
            rgba[i + 3] = 255;
        }
        return Task.FromResult(new RgbaFrame(w, h, rgba));
    }

    public Task<BrowserPageState> GetStateAsync(CancellationToken ct)
    {
        return Task.FromResult(BuildState());
    }

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        return ValueTask.CompletedTask;
    }

    private BrowserPageState BuildState() => new(
        Url: currentUrl,
        Title: currentTitle,
        ViewportWidth: width,
        ViewportHeight: height,
        ScrollX: scrollX,
        ScrollY: scrollY,
        History: history.ToArray(),
        HistoryIndex: historyIndex,
        CanGoBack: historyIndex > 0,
        CanGoForward: historyIndex >= 0 && historyIndex + 1 < history.Count);
}
