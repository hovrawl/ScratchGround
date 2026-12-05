using ScratchGround.Browser.Engine;
using ScratchGround.Browser.Tabs;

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
        Assert.NotNull(snapshot.Frame);
        Assert.Equal(2, snapshot.Frame!.Width);
        Assert.Equal(2, snapshot.Frame.Height);
        Assert.Equal(1, fake.RenderCount);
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
    public bool Disposed { get; private set; }
    public int AdvanceCount => Volatile.Read(ref advanceCount);
    public int RenderCount => Volatile.Read(ref renderCount);
    public List<string> Operations { get; } = [];

    private int advanceCount;
    private int renderCount;

    public Task<BrowserPageResult> NavigateAsync(string url, CancellationToken ct)
    {
        Operations.Add($"Navigate:{url}");
        if (FailNextNavigation)
        {
            FailNextNavigation = false;
            return Task.FromResult(BrowserPageResult.Fail("Simulated network failure"));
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
        return Task.FromResult(BrowserPageResult.Ok(BuildState()));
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

    public Task<BrowserPageResult> MouseUpAsync(double x, double y, int button, bool shift, bool ctrl, bool alt, CancellationToken ct)
    {
        Operations.Add($"MouseUp:{x:0.##},{y:0.##}:{button}");
        return Task.FromResult(BrowserPageResult.Ok(BuildState()));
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
