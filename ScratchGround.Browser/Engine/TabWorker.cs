using System.Threading.Channels;
using ScratchGround;
using ScratchGround.Browser.Tabs;

namespace ScratchGround.Browser.Engine;

public sealed record TabRenderSnapshot(
    long Generation,
    string Url,
    string Title,
    bool IsLoading,
    bool CanGoBack,
    bool CanGoForward,
    double ScrollX,
    double ScrollY,
    IReadOnlyList<string> History,
    int HistoryIndex,
    string? ErrorMessage,
    PixelImage? Frame,
    string? NavigationStatus = null)
{
    public static TabRenderSnapshot Empty { get; } = new(
        Generation: 0,
        Url: string.Empty,
        Title: "New Tab",
        IsLoading: false,
        CanGoBack: false,
        CanGoForward: false,
        ScrollX: 0,
        ScrollY: 0,
        History: [],
        HistoryIndex: -1,
        ErrorMessage: null,
        Frame: null,
        NavigationStatus: null);
}

public sealed class TabWorker : IAsyncDisposable
{
    public static readonly TimeSpan DefaultActiveTickInterval = TimeSpan.FromMilliseconds(33);
    public static readonly TimeSpan DefaultBackgroundTickInterval = TimeSpan.FromMilliseconds(300);
    public static readonly TimeSpan DefaultClickNavigationFeedbackDelay = TimeSpan.FromMilliseconds(60);

    private readonly IBrowserPageSession session;
    private readonly TimeSpan activeTickInterval;
    private readonly TimeSpan backgroundTickInterval;
    private readonly TimeSpan clickNavigationFeedbackDelay;
    private readonly Channel<Func<CancellationToken, Task>> commands = Channel.CreateUnbounded<Func<CancellationToken, Task>>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
    private readonly CancellationTokenSource workerCts = new();
    private readonly Task loopTask;
    private readonly object moveLock = new();

    private TabLifecycleState lifecycleState;
    private bool hasLoadedPage;
    private bool forceRenderOnVisible;
    private long generation;
    private TabRenderSnapshot latestSnapshot = TabRenderSnapshot.Empty;
    private double pendingMoveX;
    private double pendingMoveY;
    private bool moveQueued;
    private int disposed;

    public TabWorker(
        IBrowserPageSession session,
        TabLifecycleState initialState = TabLifecycleState.Active,
        TimeSpan? activeTickInterval = null,
        TimeSpan? backgroundTickInterval = null,
        TimeSpan? clickNavigationFeedbackDelay = null)
    {
        this.session = session ?? throw new ArgumentNullException(nameof(session));
        lifecycleState = initialState;
        this.activeTickInterval = activeTickInterval ?? DefaultActiveTickInterval;
        this.backgroundTickInterval = backgroundTickInterval ?? DefaultBackgroundTickInterval;
        this.clickNavigationFeedbackDelay = clickNavigationFeedbackDelay ?? DefaultClickNavigationFeedbackDelay;
        loopTask = Task.Run(RunLoopAsync);
    }

    public TabRenderSnapshot LatestSnapshot => Volatile.Read(ref latestSnapshot);

    public TabLifecycleState LifecycleState => (TabLifecycleState)Volatile.Read(ref UnsafeEnumAccess.AsInt(ref lifecycleState));

    public void SetLifecycleState(TabLifecycleState newState)
    {
        if (Volatile.Read(ref disposed) != 0)
        {
            return;
        }

        Enqueue(async ct =>
        {
            TabLifecycleState previous = lifecycleState;
            lifecycleState = newState;

            if (newState == TabLifecycleState.BackgroundLive)
            {
                forceRenderOnVisible = true;
            }
            else if (newState == TabLifecycleState.Active && previous != TabLifecycleState.Active && hasLoadedPage)
            {
                forceRenderOnVisible = true;
                await RenderIfVisibleAsync(force: true, ct).ConfigureAwait(false);
            }
        });
    }

    public void Navigate(string url, double? restoreScrollX = null, double? restoreScrollY = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        string normalizedUrl = BrowserLaunchOptions.NormalizeUrl(url);

        Enqueue(async ct =>
        {
            PublishLoading(normalizedUrl, $"Navigating to {normalizedUrl}…");
            BrowserPageResult result = await session.NavigateAsync(normalizedUrl, ct).ConfigureAwait(false);
            if (!result.IsOk || result.State is null)
            {
                PublishError(normalizedUrl, result.ErrorMessage ?? "Navigation failed.");
                return;
            }

            hasLoadedPage = true;
            BrowserPageState state = result.State;
            if (restoreScrollX.HasValue || restoreScrollY.HasValue)
            {
                double sx = restoreScrollX ?? 0;
                double sy = restoreScrollY ?? 0;
                if (sx != 0 || sy != 0)
                {
                    state = await session.ScrollToAsync(sx, sy, ct).ConfigureAwait(false);
                }
            }

            await PublishStateAndMaybeRenderAsync(state, forceRender: true, ct).ConfigureAwait(false);
        });
    }

    public void Back()
    {
        Enqueue(async ct =>
        {
            PublishLoading(LatestSnapshot.Url, "Going back…");
            BrowserPageResult result = await session.BackAsync(ct).ConfigureAwait(false);
            if (!result.IsOk || result.State is null)
            {
                PublishError(LatestSnapshot.Url, result.ErrorMessage ?? "Back navigation failed.");
                return;
            }

            hasLoadedPage = true;
            await PublishStateAndMaybeRenderAsync(result.State, forceRender: true, ct).ConfigureAwait(false);
        });
    }

    public void Forward()
    {
        Enqueue(async ct =>
        {
            PublishLoading(LatestSnapshot.Url, "Going forward…");
            BrowserPageResult result = await session.ForwardAsync(ct).ConfigureAwait(false);
            if (!result.IsOk || result.State is null)
            {
                PublishError(LatestSnapshot.Url, result.ErrorMessage ?? "Forward navigation failed.");
                return;
            }

            hasLoadedPage = true;
            await PublishStateAndMaybeRenderAsync(result.State, forceRender: true, ct).ConfigureAwait(false);
        });
    }

    public void Reload()
    {
        Enqueue(async ct =>
        {
            string currentUrl = LatestSnapshot.Url;
            PublishLoading(currentUrl, string.IsNullOrWhiteSpace(currentUrl) ? "Reloading…" : $"Reloading {currentUrl}…");
            BrowserPageResult result = await session.ReloadAsync(ct).ConfigureAwait(false);
            if (!result.IsOk || result.State is null)
            {
                PublishError(LatestSnapshot.Url, result.ErrorMessage ?? "Reload failed.");
                return;
            }

            hasLoadedPage = true;
            await PublishStateAndMaybeRenderAsync(result.State, forceRender: true, ct).ConfigureAwait(false);
        });
    }

    public void Resize(int cssWidth, int cssHeight)
    {
        if (cssWidth <= 0 || cssHeight <= 0)
        {
            return;
        }

        Enqueue(async ct =>
        {
            BrowserPageState state = await session.ResizeAsync(cssWidth, cssHeight, ct).ConfigureAwait(false);
            if (hasLoadedPage)
            {
                await PublishStateAndMaybeRenderAsync(state, forceRender: true, ct).ConfigureAwait(false);
            }
        });
    }

    public void SetDeviceScale(double scale)
    {
        if (!double.IsFinite(scale) || scale <= 0)
        {
            return;
        }

        Enqueue(async ct =>
        {
            BrowserPageState state = await session.SetDeviceScaleAsync(scale, ct).ConfigureAwait(false);
            if (hasLoadedPage)
            {
                await PublishStateAndMaybeRenderAsync(state, forceRender: true, ct).ConfigureAwait(false);
            }
        });
    }

    public void MovePointer(double x, double y)
    {
        bool shouldEnqueue;
        lock (moveLock)
        {
            pendingMoveX = x;
            pendingMoveY = y;
            shouldEnqueue = !moveQueued;
            moveQueued = true;
        }

        if (!shouldEnqueue)
        {
            return;
        }

        Enqueue(async ct =>
        {
            double targetX;
            double targetY;
            lock (moveLock)
            {
                targetX = pendingMoveX;
                targetY = pendingMoveY;
                moveQueued = false;
            }

            if (!hasLoadedPage) return;
            BrowserPageState state = await session.MoveAsync(targetX, targetY, ct).ConfigureAwait(false);
            await PublishStateAndMaybeRenderAsync(state, forceRender: false, ct).ConfigureAwait(false);
        });
    }

    public void MouseDown(double x, double y, int button, bool shift, bool ctrl, bool alt)
    {
        Enqueue(async ct =>
        {
            if (!hasLoadedPage) return;
            BrowserPageState state = await session.MouseDownAsync(x, y, button, shift, ctrl, alt, ct).ConfigureAwait(false);
            await PublishStateAndMaybeRenderAsync(state, forceRender: false, ct).ConfigureAwait(false);
        });
    }

    public void MouseUp(double x, double y, int button, bool shift, bool ctrl, bool alt)
    {
        Enqueue(async ct =>
        {
            if (!hasLoadedPage) return;

            string previousUrl = LatestSnapshot.Url;
            Task<BrowserPageResult> mouseUpTask = session.MouseUpAsync(x, y, button, shift, ctrl, alt, ct);

            if (!mouseUpTask.IsCompleted && clickNavigationFeedbackDelay >= TimeSpan.Zero)
            {
                if (clickNavigationFeedbackDelay == TimeSpan.Zero)
                {
                    PublishLoading(previousUrl, "Navigating…");
                }
                else
                {
                    using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    Task delayTask = Task.Delay(clickNavigationFeedbackDelay, delayCts.Token);
                    Task completed = await Task.WhenAny(mouseUpTask, delayTask).ConfigureAwait(false);
                    if (completed == delayTask && !mouseUpTask.IsCompleted)
                    {
                        PublishLoading(previousUrl, "Navigating…");
                    }
                    else
                    {
                        delayCts.Cancel();
                    }
                }
            }

            BrowserPageResult result = await mouseUpTask.ConfigureAwait(false);
            if (!result.IsOk || result.State is null)
            {
                PublishError(previousUrl, result.ErrorMessage ?? "Click navigation failed.");
                return;
            }

            bool urlChanged = !string.Equals(result.State.Url, previousUrl, StringComparison.Ordinal);
            await PublishStateAndMaybeRenderAsync(result.State, forceRender: urlChanged, ct).ConfigureAwait(false);
        });
    }

    public void Scroll(double x, double y, double deltaX, double deltaY)
    {
        Enqueue(async ct =>
        {
            if (!hasLoadedPage) return;
            BrowserPageState state = await session.ScrollAsync(x, y, deltaX, deltaY, ct).ConfigureAwait(false);
            await PublishStateAndMaybeRenderAsync(state, forceRender: false, ct).ConfigureAwait(false);
        });
    }

    public void TypeText(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        Enqueue(async ct =>
        {
            if (!hasLoadedPage) return;
            BrowserPageState state = await session.TypeTextAsync(text, ct).ConfigureAwait(false);
            await PublishStateAndMaybeRenderAsync(state, forceRender: false, ct).ConfigureAwait(false);
        });
    }

    public void PressKey(string key, bool shift, bool ctrl, bool alt)
    {
        if (string.IsNullOrEmpty(key))
        {
            return;
        }

        Enqueue(async ct =>
        {
            if (!hasLoadedPage) return;
            BrowserPageState state = await session.PressKeyAsync(key, shift, ctrl, alt, ct).ConfigureAwait(false);
            await PublishStateAndMaybeRenderAsync(state, forceRender: false, ct).ConfigureAwait(false);
        });
    }

    public Task<BrowserPageState> CaptureStateAsync(CancellationToken ct = default)
    {
        var tcs = new TaskCompletionSource<BrowserPageState>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (Volatile.Read(ref disposed) != 0)
        {
            tcs.TrySetResult(ToPageState(LatestSnapshot));
            return tcs.Task;
        }

        using CancellationTokenRegistration reg = ct.Register(() => tcs.TrySetCanceled(ct));
        bool queued = commands.Writer.TryWrite(async workerToken =>
        {
            try
            {
                BrowserPageState state = hasLoadedPage
                    ? await session.GetStateAsync(workerToken).ConfigureAwait(false)
                    : ToPageState(LatestSnapshot);
                tcs.TrySetResult(state);
            }
            catch (OperationCanceledException)
            {
                tcs.TrySetResult(ToPageState(LatestSnapshot));
            }
            catch (Exception)
            {
                tcs.TrySetResult(ToPageState(LatestSnapshot));
            }
        });

        if (!queued)
        {
            tcs.TrySetResult(ToPageState(LatestSnapshot));
        }

        return tcs.Task;
    }

    public Task FlushAsync(CancellationToken ct = default)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (Volatile.Read(ref disposed) != 0)
        {
            tcs.TrySetResult();
            return tcs.Task;
        }

        using CancellationTokenRegistration reg = ct.Register(() => tcs.TrySetCanceled(ct));
        bool queued = commands.Writer.TryWrite(_ =>
        {
            tcs.TrySetResult();
            return Task.CompletedTask;
        });

        if (!queued)
        {
            tcs.TrySetResult();
        }

        return tcs.Task;
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
        {
            return;
        }

        commands.Writer.TryComplete();
        await workerCts.CancelAsync().ConfigureAwait(false);

        try
        {
            await loopTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Expected on shutdown.
        }
        finally
        {
            workerCts.Dispose();
        }

        await session.DisposeAsync().ConfigureAwait(false);
    }

    private void Enqueue(Func<CancellationToken, Task> action)
    {
        if (Volatile.Read(ref disposed) != 0)
        {
            return;
        }

        commands.Writer.TryWrite(action);
    }

    private async Task RunLoopAsync()
    {
        CancellationToken ct = workerCts.Token;

        while (!ct.IsCancellationRequested)
        {
            while (commands.Reader.TryRead(out Func<CancellationToken, Task>? command))
            {
                try
                {
                    await command(ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    PublishError(LatestSnapshot.Url, ex.Message);
                }
            }

            if (ct.IsCancellationRequested)
            {
                return;
            }

            TabLifecycleState currentState = lifecycleState;
            bool shouldTick = hasLoadedPage &&
                              currentState is TabLifecycleState.Active or TabLifecycleState.BackgroundLive;

            if (!shouldTick)
            {
                try
                {
                    if (!await commands.Reader.WaitToReadAsync(ct).ConfigureAwait(false))
                    {
                        return;
                    }
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                continue;
            }

            TimeSpan interval = currentState == TabLifecycleState.Active
                ? activeTickInterval
                : backgroundTickInterval;

            bool hasCommand;
            using (var delayCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                delayCts.CancelAfter(interval);
                try
                {
                    hasCommand = await commands.Reader.WaitToReadAsync(delayCts.Token).ConfigureAwait(false);
                    if (!hasCommand)
                    {
                        return;
                    }
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    hasCommand = false;
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }

            if (!hasCommand && !ct.IsCancellationRequested)
            {
                try
                {
                    await TickAsync(ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    PublishError(LatestSnapshot.Url, ex.Message);
                }
            }
        }
    }

    private async Task TickAsync(CancellationToken ct)
    {
        if (!hasLoadedPage || lifecycleState is TabLifecycleState.Paused or TabLifecycleState.Hibernated)
        {
            return;
        }

        BrowserPageState state = await session.AdvanceAsync(elapsedMs: null, ct).ConfigureAwait(false);
        if (lifecycleState == TabLifecycleState.Active)
        {
            await PublishStateAndMaybeRenderAsync(state, forceRender: forceRenderOnVisible, ct).ConfigureAwait(false);
        }
        else
        {
            // BackgroundLive: keep web app ticking via AdvanceAsync, skip RenderAsync and pixel conversion.
            forceRenderOnVisible = true;
            PublishMetadataOnly(state, isLoading: false, errorMessage: null);
        }
    }

    private async Task PublishStateAndMaybeRenderAsync(BrowserPageState state, bool forceRender, CancellationToken ct)
    {
        if (lifecycleState != TabLifecycleState.Active)
        {
            forceRenderOnVisible = true;
            PublishMetadataOnly(state, isLoading: false, errorMessage: null);
            return;
        }

        bool needsRender = forceRender || forceRenderOnVisible || await session.NeedsRenderAsync(ct).ConfigureAwait(false);
        if (!needsRender)
        {
            PublishMetadataOnly(state, isLoading: false, errorMessage: null);
            return;
        }

        RgbaFrame frame = await session.RenderAsync(ct).ConfigureAwait(false);
        PixelImage image = PixelFrameConverter.ToPremultipliedBgra(frame);
        forceRenderOnVisible = false;

        Publish(state, isLoading: false, errorMessage: null, frame: image);
    }

    private async Task RenderIfVisibleAsync(bool force, CancellationToken ct)
    {
        if (!hasLoadedPage || lifecycleState != TabLifecycleState.Active)
        {
            return;
        }

        BrowserPageState state = await session.GetStateAsync(ct).ConfigureAwait(false);
        await PublishStateAndMaybeRenderAsync(state, forceRender: force, ct).ConfigureAwait(false);
    }

    private void PublishLoading(string url, string? navigationStatus = null)
    {
        TabRenderSnapshot current = LatestSnapshot;
        var next = current with
        {
            Generation = Interlocked.Increment(ref generation),
            Url = url,
            IsLoading = true,
            ErrorMessage = null,
            NavigationStatus = navigationStatus ?? (string.IsNullOrWhiteSpace(url) ? "Navigating…" : $"Navigating to {url}…")
        };
        Volatile.Write(ref latestSnapshot, next);
    }

    private void PublishError(string url, string message)
    {
        TabRenderSnapshot current = LatestSnapshot;
        var next = current with
        {
            Generation = Interlocked.Increment(ref generation),
            Url = string.IsNullOrEmpty(url) ? current.Url : url,
            IsLoading = false,
            ErrorMessage = message,
            NavigationStatus = null
        };
        Volatile.Write(ref latestSnapshot, next);
    }

    private void PublishMetadataOnly(BrowserPageState state, bool isLoading, string? errorMessage)
    {
        TabRenderSnapshot current = LatestSnapshot;
        if (!isLoading &&
            errorMessage is null &&
            current.IsLoading == false &&
            current.ErrorMessage is null &&
            current.Url == state.Url &&
            current.Title == ResolveTitle(state) &&
            current.CanGoBack == state.CanGoBack &&
            current.CanGoForward == state.CanGoForward &&
            Math.Abs(current.ScrollX - state.ScrollX) < 0.01 &&
            Math.Abs(current.ScrollY - state.ScrollY) < 0.01)
        {
            return;
        }

        Publish(state, isLoading, errorMessage, current.Frame);
    }

    private void Publish(BrowserPageState state, bool isLoading, string? errorMessage, PixelImage? frame)
    {
        var next = new TabRenderSnapshot(
            Generation: Interlocked.Increment(ref generation),
            Url: state.Url,
            Title: ResolveTitle(state),
            IsLoading: isLoading,
            CanGoBack: state.CanGoBack,
            CanGoForward: state.CanGoForward,
            ScrollX: state.ScrollX,
            ScrollY: state.ScrollY,
            History: state.History,
            HistoryIndex: state.HistoryIndex,
            ErrorMessage: errorMessage,
            Frame: frame,
            NavigationStatus: isLoading ? LatestSnapshot.NavigationStatus : null);
        Volatile.Write(ref latestSnapshot, next);
    }

    private static string ResolveTitle(BrowserPageState state)
    {
        if (!string.IsNullOrWhiteSpace(state.Title))
        {
            return state.Title;
        }

        if (!string.IsNullOrWhiteSpace(state.Url))
        {
            return state.Url;
        }

        return "New Tab";
    }

    private static BrowserPageState ToPageState(TabRenderSnapshot snapshot)
    {
        return new BrowserPageState(
            Url: snapshot.Url,
            Title: snapshot.Title,
            ViewportWidth: snapshot.Frame?.Width ?? 0,
            ViewportHeight: snapshot.Frame?.Height ?? 0,
            ScrollX: snapshot.ScrollX,
            ScrollY: snapshot.ScrollY,
            History: snapshot.History,
            HistoryIndex: snapshot.HistoryIndex,
            CanGoBack: snapshot.CanGoBack,
            CanGoForward: snapshot.CanGoForward);
    }

    private static class UnsafeEnumAccess
    {
        public static ref int AsInt(ref TabLifecycleState state)
        {
            return ref System.Runtime.CompilerServices.Unsafe.As<TabLifecycleState, int>(ref state);
        }
    }
}
