using ScratchGround;
using ScratchGround.Browser.Engine;

namespace ScratchGround.Browser.Tabs;

public sealed class TabModel : IAsyncDisposable
{
    private readonly Func<int, int, double, IBrowserPageSession> sessionFactory;
    private readonly TimeSpan? activeTickInterval;
    private readonly TimeSpan? backgroundTickInterval;
    private readonly Action? onSnapshotPublished;

    private TabWorker? worker;
    private long lastObservedGeneration;
    private long lastFrameGeneration;
    private readonly PixelSurface frameSurface = new();
    private PixelImage? currentFrame;
    private TabRenderSnapshot currentSnapshot = TabRenderSnapshot.Empty;
    private int lastViewportWidth = 1280;
    private int lastViewportHeight = 800;
    private double lastDeviceScale = 1.0;

    public TabModel(
        int id,
        Func<int, int, double, IBrowserPageSession> sessionFactory,
        TabLifecycleState initialState = TabLifecycleState.Active,
        TimeSpan? activeTickInterval = null,
        TimeSpan? backgroundTickInterval = null,
        Action? onSnapshotPublished = null)
    {
        Id = id;
        this.sessionFactory = sessionFactory ?? throw new ArgumentNullException(nameof(sessionFactory));
        this.activeTickInterval = activeTickInterval;
        this.backgroundTickInterval = backgroundTickInterval;
        this.onSnapshotPublished = onSnapshotPublished;
        LifecycleState = initialState;

        if (initialState != TabLifecycleState.Hibernated)
        {
            CreateWorker(initialState);
        }
    }

    public int Id { get; }

    public TabLifecycleState LifecycleState { get; private set; }

    public TabHibernationSnapshot? HibernationSnapshot { get; private set; }

    public TabWorker? Worker => worker;

    public TabRenderSnapshot Snapshot => currentSnapshot;

    public string Url => HibernationSnapshot?.Url is { Length: > 0 } hUrl
        ? hUrl
        : currentSnapshot.Url;

    public string Title => HibernationSnapshot?.Title is { Length: > 0 } hTitle
        ? hTitle
        : string.IsNullOrWhiteSpace(currentSnapshot.Title)
            ? "New Tab"
            : currentSnapshot.Title;

    public bool IsLoading => LifecycleState != TabLifecycleState.Hibernated && currentSnapshot.IsLoading;

    public string? NavigationStatus => LifecycleState == TabLifecycleState.Hibernated ? null : currentSnapshot.NavigationStatus;

    public bool CanGoBack => LifecycleState != TabLifecycleState.Hibernated && currentSnapshot.CanGoBack;

    public bool CanGoForward => LifecycleState != TabLifecycleState.Hibernated && currentSnapshot.CanGoForward;

    public string? ErrorMessage => LifecycleState == TabLifecycleState.Hibernated ? null : currentSnapshot.ErrorMessage;

    public PixelImage? DisplayFrame => LifecycleState == TabLifecycleState.Hibernated
        ? HibernationSnapshot?.LastPreviewFrame
        : currentFrame ?? currentSnapshot.Frame;

    public IReadOnlyList<DrawCommand>? DisplayCommands => LifecycleState == TabLifecycleState.Hibernated
        ? null
        : currentSnapshot.DisplayCommands;

    public IReadOnlyList<BrowserSelectionRect> SelectionRects => LifecycleState == TabLifecycleState.Hibernated
        ? []
        : currentSnapshot.SelectionRects ?? [];

    public string? SelectedText => LifecycleState == TabLifecycleState.Hibernated
        ? null
        : currentSnapshot.SelectedText;

    public bool NeedsPolling => IsLoading;

    public string Monogram
    {
        get
        {
            string source = Title;
            if (!string.IsNullOrWhiteSpace(Url) && Uri.TryCreate(Url, UriKind.Absolute, out Uri? uri) &&
                !string.IsNullOrWhiteSpace(uri.Host))
            {
                string host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
                    ? uri.Host[4..]
                    : uri.Host;
                if (host.Length > 0)
                {
                    source = host;
                }
            }

            foreach (char ch in source)
            {
                if (char.IsLetterOrDigit(ch))
                {
                    return char.ToUpperInvariant(ch).ToString();
                }
            }

            return "•";
        }
    }

    public bool PollSnapshot()
    {
        if (worker is null)
        {
            return false;
        }

        TabRenderSnapshot latest = worker.LatestSnapshot;
        if (latest.Generation == lastObservedGeneration)
        {
            return false;
        }

        lastObservedGeneration = latest.Generation;
        currentSnapshot = latest;
        if (worker.TryUpdateFrame(frameSurface, ref lastFrameGeneration, out PixelImage? updatedFrame))
        {
            currentFrame = updatedFrame;
        }

        return true;
    }

    public void Navigate(string url)
    {
        if (LifecycleState == TabLifecycleState.Hibernated)
        {
            Wake(overrideUrl: url);
            return;
        }

        EnsureWorker();
        worker!.Navigate(url);
    }

    public void Back() => worker?.Back();

    public void Forward() => worker?.Forward();

    public void Reload()
    {
        if (LifecycleState == TabLifecycleState.Hibernated)
        {
            Wake();
            return;
        }

        worker?.Reload();
    }

    public void Resize(int cssWidth, int cssHeight)
    {
        lastViewportWidth = Math.Max(1, cssWidth);
        lastViewportHeight = Math.Max(1, cssHeight);
        worker?.Resize(lastViewportWidth, lastViewportHeight);
    }

    public void SetDeviceScale(double scale)
    {
        lastDeviceScale = Math.Max(0.25, scale);
        worker?.SetDeviceScale(lastDeviceScale);
    }

    public void Activate()
    {
        if (LifecycleState == TabLifecycleState.Hibernated)
        {
            Wake();
            return;
        }

        if (LifecycleState == TabLifecycleState.Paused)
        {
            // Keep paused state if user explicitly paused this tab; user can resume via command palette.
            return;
        }

        LifecycleState = TabLifecycleState.Active;
        worker?.SetLifecycleState(TabLifecycleState.Active);
    }

    public void MoveToBackground()
    {
        if (LifecycleState != TabLifecycleState.Active)
        {
            return;
        }

        LifecycleState = TabLifecycleState.BackgroundLive;
        worker?.SetLifecycleState(TabLifecycleState.BackgroundLive);
    }

    public bool Pause()
    {
        if (LifecycleState is TabLifecycleState.Hibernated or TabLifecycleState.Paused)
        {
            return false;
        }

        LifecycleState = TabLifecycleState.Paused;
        worker?.SetLifecycleState(TabLifecycleState.Paused);
        return true;
    }

    public bool Resume(bool isSelectedTab)
    {
        if (LifecycleState != TabLifecycleState.Paused)
        {
            return false;
        }

        TabLifecycleState next = isSelectedTab ? TabLifecycleState.Active : TabLifecycleState.BackgroundLive;
        LifecycleState = next;
        worker?.SetLifecycleState(next);
        return true;
    }

    public async Task<TabHibernationSnapshot> HibernateAsync(CancellationToken ct = default)
    {
        if (LifecycleState == TabLifecycleState.Hibernated && HibernationSnapshot is not null)
        {
            return HibernationSnapshot;
        }

        TabWorker? existingWorker = worker;
        BrowserPageState capturedState = BrowserPageState.Empty;
        PixelImage? previewFrame = currentFrame is not null
            ? new PixelImage(currentFrame.Width, currentFrame.Height, currentFrame.Pixels)
            : currentSnapshot.Frame;

        if (existingWorker is not null)
        {
            TabRenderSnapshot snap = existingWorker.LatestSnapshot;
            previewFrame = existingWorker.CopyLatestFrameSnapshot() ?? snap.Frame ?? previewFrame;
            capturedState = await existingWorker.CaptureStateAsync(ct).ConfigureAwait(false);
            worker = null;
            await existingWorker.DisposeAsync().ConfigureAwait(false);
        }

        currentFrame = null;
        lastFrameGeneration = 0;

        string url = !string.IsNullOrWhiteSpace(capturedState.Url) ? capturedState.Url : currentSnapshot.Url;
        string title = !string.IsNullOrWhiteSpace(capturedState.Title) ? capturedState.Title : Title;

        var snapshot = new TabHibernationSnapshot(
            Url: url,
            Title: title,
            ScrollX: capturedState.ScrollX,
            ScrollY: capturedState.ScrollY,
            History: capturedState.History,
            HistoryIndex: capturedState.HistoryIndex,
            LastPreviewFrame: previewFrame);

        HibernationSnapshot = snapshot;
        LifecycleState = TabLifecycleState.Hibernated;
        return snapshot;
    }

    public void Wake(string? overrideUrl = null)
    {
        if (LifecycleState != TabLifecycleState.Hibernated)
        {
            return;
        }

        TabHibernationSnapshot? saved = HibernationSnapshot;
        HibernationSnapshot = null;
        LifecycleState = TabLifecycleState.Active;
        CreateWorker(TabLifecycleState.Active);

        string? targetUrl = !string.IsNullOrWhiteSpace(overrideUrl) ? overrideUrl : saved?.Url;
        if (!string.IsNullOrWhiteSpace(targetUrl))
        {
            double? scrollX = overrideUrl is null ? saved?.ScrollX : null;
            double? scrollY = overrideUrl is null ? saved?.ScrollY : null;
            worker!.Navigate(targetUrl, scrollX, scrollY);
        }
    }

    public async ValueTask DisposeAsync()
    {
        TabWorker? existing = worker;
        worker = null;
        if (existing is not null)
        {
            await existing.DisposeAsync().ConfigureAwait(false);
        }
    }

    private void EnsureWorker()
    {
        if (worker is null)
        {
            CreateWorker(LifecycleState == TabLifecycleState.Hibernated ? TabLifecycleState.Active : LifecycleState);
        }
    }

    private void CreateWorker(TabLifecycleState state)
    {
        IBrowserPageSession session = sessionFactory(lastViewportWidth, lastViewportHeight, lastDeviceScale);
        worker = new TabWorker(session, state, activeTickInterval, backgroundTickInterval, onSnapshotPublished: onSnapshotPublished);
        lastObservedGeneration = 0;
        lastFrameGeneration = 0;
    }
}
