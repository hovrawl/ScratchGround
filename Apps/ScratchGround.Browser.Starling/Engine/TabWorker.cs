using System.Diagnostics;
using System.Threading.Channels;
using ScratchGround.Browser.Starling.Diagnostics;
using ScratchGround.Browser.Starling.Tabs;

namespace ScratchGround.Browser.Starling.Engine;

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
    string? NavigationStatus = null,
    IReadOnlyList<BrowserSelectionRect>? SelectionRects = null,
    string? SelectedText = null,
    IReadOnlyList<DrawCommand>? DisplayCommands = null,
    long FrameGeneration = 0,
    int FrameWidth = 0,
    int FrameHeight = 0)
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
        NavigationStatus: null,
        SelectionRects: [],
        SelectedText: null,
        DisplayCommands: null,
        FrameGeneration: 0,
        FrameWidth: 0,
        FrameHeight: 0);
}

public sealed class TabWorker : IAsyncDisposable
{
    public static readonly TimeSpan DefaultActiveTickInterval = TimeSpan.FromMilliseconds(33);
    public static readonly TimeSpan DefaultActiveIdleTickInterval = TimeSpan.FromMilliseconds(1000);
    public static readonly TimeSpan DefaultBackgroundTickInterval = TimeSpan.FromMilliseconds(300);
    public static readonly TimeSpan DefaultClickNavigationFeedbackDelay = TimeSpan.FromMilliseconds(60);

    private readonly IBrowserPageSession session;
    private readonly TimeSpan activeTickInterval;
    private readonly TimeSpan activeIdleTickInterval;
    private readonly TimeSpan backgroundTickInterval;
    private readonly TimeSpan clickNavigationFeedbackDelay;
    private readonly Action? onSnapshotPublished;
    private readonly Channel<Func<CancellationToken, Task>> commands = Channel.CreateUnbounded<Func<CancellationToken, Task>>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
    private readonly CancellationTokenSource workerCts = new();
    private readonly Task loopTask;
    private readonly object coalesceLock = new();
    private readonly object frameLock = new();

    private byte[] stagingBgra = [];
    private byte[] publishedBgra = [];
    private int publishedFrameWidth;
    private int publishedFrameHeight;
    private int publishedFrameByteLength;
    private long publishedFrameGeneration;

    private TabLifecycleState lifecycleState;
    private bool hasLoadedPage;
    private bool forceRenderOnVisible;
    private bool lastHasActiveAnimations;
    private TimeSpan currentActiveTickInterval;
    private BrowserPageState? pendingRenderState;
    private bool pendingForceRender;
    private long generation;
    private TabRenderSnapshot latestSnapshot = TabRenderSnapshot.Empty;
    private double pendingMoveX;
    private double pendingMoveY;
    private bool moveQueued;
    private int pendingResizeWidth;
    private int pendingResizeHeight;
    private bool resizeQueued;
    private double pendingDeviceScale;
    private bool deviceScaleQueued;
    private int disposed;

    public TabWorker(
        IBrowserPageSession session,
        TabLifecycleState initialState = TabLifecycleState.Active,
        TimeSpan? activeTickInterval = null,
        TimeSpan? backgroundTickInterval = null,
        TimeSpan? clickNavigationFeedbackDelay = null,
        Action? onSnapshotPublished = null)
    {
        this.session = session ?? throw new ArgumentNullException(nameof(session));
        lifecycleState = initialState;
        this.activeTickInterval = activeTickInterval ?? DefaultActiveTickInterval;
        this.activeIdleTickInterval = activeTickInterval ?? DefaultActiveIdleTickInterval;
        this.currentActiveTickInterval = this.activeTickInterval;
        this.backgroundTickInterval = backgroundTickInterval ?? DefaultBackgroundTickInterval;
        this.clickNavigationFeedbackDelay = clickNavigationFeedbackDelay ?? DefaultClickNavigationFeedbackDelay;
        this.onSnapshotPublished = onSnapshotPublished;
        loopTask = Task.Run(RunLoopAsync);
    }

    public TabRenderSnapshot LatestSnapshot => Volatile.Read(ref latestSnapshot);

    public TabLifecycleState LifecycleState => (TabLifecycleState)Volatile.Read(ref UnsafeEnumAccess.AsInt(ref lifecycleState));

    /// <summary>
    /// Copies the latest premultiplied BGRA frame into a UI-thread <see cref="PixelSurface"/>
    /// when a newer frame generation has been published. Returns <c>true</c> if the surface was updated.
    /// </summary>
    public bool TryUpdateFrame(PixelSurface surface, ref long lastFrameGeneration, out PixelImage? frame)
    {
        ArgumentNullException.ThrowIfNull(surface);

        lock (frameLock)
        {
            if (publishedFrameGeneration == 0 ||
                publishedFrameGeneration == lastFrameGeneration ||
                publishedFrameWidth <= 0 ||
                publishedFrameHeight <= 0 ||
                publishedFrameByteLength <= 0)
            {
                frame = null;
                return false;
            }

            Span<byte> dest = surface.BeginWrite(publishedFrameWidth, publishedFrameHeight);
            publishedBgra.AsSpan(0, publishedFrameByteLength).CopyTo(dest);
            frame = surface.Commit();
            lastFrameGeneration = publishedFrameGeneration;
            return true;
        }
    }

    /// <summary>Creates an immutable <see cref="PixelImage"/> snapshot of the latest frame (e.g., for tab hibernation).</summary>
    public PixelImage? CopyLatestFrameSnapshot()
    {
        lock (frameLock)
        {
            if (publishedFrameGeneration == 0 ||
                publishedFrameWidth <= 0 ||
                publishedFrameHeight <= 0 ||
                publishedFrameByteLength <= 0)
            {
                return null;
            }

            return new PixelImage(
                publishedFrameWidth,
                publishedFrameHeight,
                publishedBgra.AsSpan(0, publishedFrameByteLength));
        }
    }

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

        bool shouldEnqueue;
        lock (coalesceLock)
        {
            pendingResizeWidth = cssWidth;
            pendingResizeHeight = cssHeight;
            shouldEnqueue = !resizeQueued;
            resizeQueued = true;
        }

        if (!shouldEnqueue)
        {
            return;
        }

        Enqueue(async ct =>
        {
            int targetWidth;
            int targetHeight;
            lock (coalesceLock)
            {
                targetWidth = pendingResizeWidth;
                targetHeight = pendingResizeHeight;
                resizeQueued = false;
            }

            BrowserPageState state = await session.ResizeAsync(targetWidth, targetHeight, ct).ConfigureAwait(false);
            if (hasLoadedPage)
            {
                DeferRender(state, forceRender: true);
            }
        });
    }

    public void SetDeviceScale(double scale)
    {
        if (!double.IsFinite(scale) || scale <= 0)
        {
            return;
        }

        bool shouldEnqueue;
        lock (coalesceLock)
        {
            pendingDeviceScale = scale;
            shouldEnqueue = !deviceScaleQueued;
            deviceScaleQueued = true;
        }

        if (!shouldEnqueue)
        {
            return;
        }

        Enqueue(async ct =>
        {
            double targetScale;
            lock (coalesceLock)
            {
                targetScale = pendingDeviceScale;
                deviceScaleQueued = false;
            }

            BrowserPageState state = await session.SetDeviceScaleAsync(targetScale, ct).ConfigureAwait(false);
            if (hasLoadedPage)
            {
                DeferRender(state, forceRender: true);
            }
        });
    }

    public void MovePointer(double x, double y)
    {
        bool shouldEnqueue;
        lock (coalesceLock)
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
            lock (coalesceLock)
            {
                targetX = pendingMoveX;
                targetY = pendingMoveY;
                moveQueued = false;
            }

            if (!hasLoadedPage) return;
            BrowserPageState state = await session.MoveAsync(targetX, targetY, ct).ConfigureAwait(false);
            DeferRender(state, forceRender: false);
        });
    }

    public void MouseDown(double x, double y, int button, bool shift, bool ctrl, bool alt)
    {
        Enqueue(async ct =>
        {
            if (!hasLoadedPage) return;
            BrowserPageState state = await session.MouseDownAsync(x, y, button, shift, ctrl, alt, ct).ConfigureAwait(false);
            DeferRender(state, forceRender: false);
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
            DeferRender(result.State, forceRender: urlChanged);
        });
    }

    public void Scroll(double x, double y, double deltaX, double deltaY)
    {
        Enqueue(async ct =>
        {
            if (!hasLoadedPage) return;
            BrowserPageState state = await session.ScrollAsync(x, y, deltaX, deltaY, ct).ConfigureAwait(false);
            DeferRender(state, forceRender: false);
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
            DeferRender(state, forceRender: false);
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
            DeferRender(state, forceRender: false);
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
            catch (Exception ex)
            {
                BrowserDiagnostics.LogError("Browser.Worker", $"CaptureStateAsync failed for {LatestSnapshot.Url}", ex);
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
        bool queued = commands.Writer.TryWrite(async workerToken =>
        {
            await FlushPendingRenderAsync(workerToken).ConfigureAwait(false);
            tcs.TrySetResult();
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
                currentActiveTickInterval = activeTickInterval;
                long cmdStart = Stopwatch.GetTimestamp();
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
                    BrowserDiagnostics.LogError("Browser.Worker", $"Unhandled worker command exception ({LatestSnapshot.Url})", ex);
                    PublishError(LatestSnapshot.Url, ex.Message);
                }
                finally
                {
                    long cmdMs = (long)Stopwatch.GetElapsedTime(cmdStart).TotalMilliseconds;
                    if (cmdMs >= 250)
                    {
                        BrowserDiagnostics.LogSlow("Browser.Worker", "WorkerCommand", cmdMs, $"url={LatestSnapshot.Url}");
                    }
                }
            }

            if (pendingRenderState is not null && !ct.IsCancellationRequested)
            {
                try
                {
                    await FlushPendingRenderAsync(ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    BrowserDiagnostics.LogError("Browser.Worker", $"Unhandled render flush exception ({LatestSnapshot.Url})", ex);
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
                ? (lastHasActiveAnimations ? activeTickInterval : currentActiveTickInterval)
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
                    BrowserDiagnostics.LogError("Browser.Worker", $"Unhandled tick exception ({LatestSnapshot.Url})", ex);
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
            bool rendered = await PublishStateAndMaybeRenderAsync(state, forceRender: forceRenderOnVisible, ct).ConfigureAwait(false);
            if (rendered || state.HasActiveAnimations)
            {
                currentActiveTickInterval = activeTickInterval;
            }
            else if (currentActiveTickInterval < activeIdleTickInterval)
            {
                double nextMs = Math.Min(activeIdleTickInterval.TotalMilliseconds, currentActiveTickInterval.TotalMilliseconds * 2.0);
                currentActiveTickInterval = TimeSpan.FromMilliseconds(nextMs);
            }
        }
        else
        {
            // BackgroundLive: keep web app ticking via AdvanceAsync, skip RenderAsync and pixel conversion.
            forceRenderOnVisible = true;
            PublishMetadataOnly(state, isLoading: false, errorMessage: null);
        }
    }

    private void DeferRender(BrowserPageState state, bool forceRender)
    {
        pendingRenderState = state;
        pendingForceRender |= forceRender;
        lastHasActiveAnimations = state.HasActiveAnimations;
    }

    private async Task FlushPendingRenderAsync(CancellationToken ct)
    {
        if (pendingRenderState is not { } state)
        {
            return;
        }

        bool force = pendingForceRender;
        pendingRenderState = null;
        pendingForceRender = false;
        await PublishStateAndMaybeRenderAsync(state, forceRender: force, ct).ConfigureAwait(false);
    }

    private async Task<bool> PublishStateAndMaybeRenderAsync(BrowserPageState state, bool forceRender, CancellationToken ct)
    {
        lastHasActiveAnimations = state.HasActiveAnimations;

        if (lifecycleState != TabLifecycleState.Active)
        {
            forceRenderOnVisible = true;
            PublishMetadataOnly(state, isLoading: false, errorMessage: null);
            return false;
        }

        bool needsRender = forceRender || forceRenderOnVisible || await session.NeedsRenderAsync(ct).ConfigureAwait(false);
        if (!needsRender)
        {
            PublishMetadataOnly(state, isLoading: false, errorMessage: null);
            return false;
        }

        IReadOnlyList<DrawCommand>? displayCommands = await session.BuildDisplayCommandsAsync(ct).ConfigureAwait(false);
        if (displayCommands is not null)
        {
            forceRenderOnVisible = false;
            Publish(state, isLoading: false, errorMessage: null, frame: null, displayCommands: displayCommands);
            return true;
        }

        RgbaFrame frame = await session.RenderAsync(ct).ConfigureAwait(false);
        long nextFrameGen = StoreConvertedFrame(frame);
        forceRenderOnVisible = false;

        Publish(
            state,
            isLoading: false,
            errorMessage: null,
            frame: null,
            displayCommands: null,
            frameGeneration: nextFrameGen,
            frameWidth: frame.Width,
            frameHeight: frame.Height);
        return true;
    }

    private long StoreConvertedFrame(RgbaFrame frame)
    {
        int requiredBytes = checked(frame.Width * frame.Height * 4);
        if (stagingBgra.Length < requiredBytes)
        {
            stagingBgra = new byte[requiredBytes];
        }

        PixelFrameConverter.WritePremultipliedBgra(
            frame.Width,
            frame.Height,
            frame.Rgba,
            stagingBgra.AsSpan(0, requiredBytes));

        lock (frameLock)
        {
            (publishedBgra, stagingBgra) = (stagingBgra, publishedBgra);
            publishedFrameWidth = frame.Width;
            publishedFrameHeight = frame.Height;
            publishedFrameByteLength = requiredBytes;
            publishedFrameGeneration++;
            return publishedFrameGeneration;
        }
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
        onSnapshotPublished?.Invoke();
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
        onSnapshotPublished?.Invoke();
    }

    private void PublishMetadataOnly(BrowserPageState state, bool isLoading, string? errorMessage)
    {
        TabRenderSnapshot current = LatestSnapshot;
        IReadOnlyList<BrowserSelectionRect> nextSelection = state.SelectionRects ?? [];
        IReadOnlyList<BrowserSelectionRect> prevSelection = current.SelectionRects ?? [];
        bool sameSelection = string.Equals(current.SelectedText, state.SelectedText, StringComparison.Ordinal) &&
                             SelectionRectsEqual(prevSelection, nextSelection);

        if (!isLoading &&
            errorMessage is null &&
            current.IsLoading == false &&
            current.ErrorMessage is null &&
            current.Url == state.Url &&
            current.Title == ResolveTitle(state) &&
            current.CanGoBack == state.CanGoBack &&
            current.CanGoForward == state.CanGoForward &&
            Math.Abs(current.ScrollX - state.ScrollX) < 0.01 &&
            Math.Abs(current.ScrollY - state.ScrollY) < 0.01 &&
            sameSelection)
        {
            return;
        }

        Publish(
            state,
            isLoading,
            errorMessage,
            current.Frame,
            current.DisplayCommands,
            current.FrameGeneration,
            current.FrameWidth,
            current.FrameHeight);
    }

    private static bool SelectionRectsEqual(
        IReadOnlyList<BrowserSelectionRect> a,
        IReadOnlyList<BrowserSelectionRect> b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }

        return true;
    }

    private void Publish(
        BrowserPageState state,
        bool isLoading,
        string? errorMessage,
        PixelImage? frame,
        IReadOnlyList<DrawCommand>? displayCommands = null,
        long? frameGeneration = null,
        int? frameWidth = null,
        int? frameHeight = null)
    {
        TabRenderSnapshot current = LatestSnapshot;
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
            NavigationStatus: isLoading ? current.NavigationStatus : null,
            SelectionRects: state.SelectionRects ?? [],
            SelectedText: state.SelectedText,
            DisplayCommands: displayCommands,
            FrameGeneration: frameGeneration ?? current.FrameGeneration,
            FrameWidth: frameWidth ?? current.FrameWidth,
            FrameHeight: frameHeight ?? current.FrameHeight);
        Volatile.Write(ref latestSnapshot, next);
        onSnapshotPublished?.Invoke();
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
            ViewportWidth: snapshot.FrameWidth > 0 ? snapshot.FrameWidth : (snapshot.Frame?.Width ?? 0),
            ViewportHeight: snapshot.FrameHeight > 0 ? snapshot.FrameHeight : (snapshot.Frame?.Height ?? 0),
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
