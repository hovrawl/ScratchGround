using System.Diagnostics;
using System.Reflection;
using ScratchGround;
using ScratchGround.Browser.Diagnostics;
using Starling.Common;
using Starling.Common.Image;
using Starling.Css.Selectors;
using Starling.Dom;
using Starling.Engine;
using Starling.Layout;
using Starling.Layout.Tree;
using Starling.Paint.DisplayList;

namespace ScratchGround.Browser.Engine;

/// <summary>
/// Owns a live <see cref="LaidOutPage"/> directly via <see cref="BrowserSession"/>,
/// giving full control over navigation, scripting pump cadence, input/focus dispatch,
/// text selection, and rendering (both GPU display-list and CPU fallback).
/// </summary>
public sealed partial class StarlingPageHost : IBrowserPageSession
{
    private static readonly PropertyInfo? LaidOutPageImagesProperty =
        typeof(LaidOutPage).GetProperty("Images", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly BrowserSession _session;
    private readonly StarlingDisplayListTranslator _displayListTranslator = new();
    private readonly Stopwatch _clock = new();

    private RenderOptions _options;
    private LaidOutPage? _page;
    private long _frameTimeMs;
    private bool _disposed;

    // Layout & render dirtiness tracking
    private int _domMutationGeneration;
    private int _lastLayoutGeneration = -1;
    private int _hoverPaintVersion;
    private Element? _lastLayoutHovered;
    private Element? _lastLayoutFocused;
    private ViewportSize _lastLayoutViewport;
    private LaidOutPage? _lastPaintedPage;
    private int _lastPaintedDisplayListVersion = -1;
    private int _lastPaintedScrollVersion = -1;
    private int _lastPaintedHoverVersion = -1;
    private ViewportSize _lastPaintedViewport;
    private double _lastPaintedScale;

    public StarlingPageHost(int initialWidth = 1280, int initialHeight = 800, double deviceScale = 1.0)
    {
        _options = new RenderOptions(new ViewportSize(Math.Max(1, initialWidth), Math.Max(1, initialHeight)))
        {
            DeviceScaleFactor = Math.Max(0.25, deviceScale)
        };

        _session = new BrowserSession(BrowserDiagnostics.LoggerFactory);
    }

    public Task<BrowserPageResult> NavigateAsync(string url, CancellationToken ct)
        => RunAsync(() => LoadInteractiveAsync(
            $"navigate {url}",
            onFirstPaint => _session.NavigateInteractiveAsync(url, _options, ct, onFirstPaint),
            ct), ct);

    public Task<BrowserPageResult> BackAsync(CancellationToken ct)
        => RunAsync(() =>
        {
            if (!_session.History.CanGoBack)
            {
                return Task.FromResult(BrowserPageResult.Fail("No history entry in that direction."));
            }

            return LoadInteractiveAsync(
                "back",
                onFirstPaint => _session.BackInteractiveAsync(_options, ct, onFirstPaint),
                ct);
        }, ct);

    public Task<BrowserPageResult> ForwardAsync(CancellationToken ct)
        => RunAsync(() =>
        {
            if (!_session.History.CanGoForward)
            {
                return Task.FromResult(BrowserPageResult.Fail("No history entry in that direction."));
            }

            return LoadInteractiveAsync(
                "forward",
                onFirstPaint => _session.ForwardInteractiveAsync(_options, ct, onFirstPaint),
                ct);
        }, ct);

    public Task<BrowserPageResult> ReloadAsync(CancellationToken ct)
        => RunAsync(() =>
        {
            if (string.IsNullOrEmpty(_session.History.Current))
            {
                return Task.FromResult(BrowserPageResult.Fail("No page loaded to reload."));
            }

            return LoadInteractiveAsync(
                $"reload {_session.History.Current}",
                onFirstPaint => _session.ReloadInteractiveAsync(_options, ct, onFirstPaint),
                ct);
        }, ct);

    public Task<BrowserPageState> GetStateAsync(CancellationToken ct)
        => ReadAsync(BuildState, ct);

    public Task<BrowserPageState> ResizeAsync(int cssWidth, int cssHeight, CancellationToken ct)
        => StateAsync(() =>
        {
            var viewport = new ViewportSize(Math.Max(1, cssWidth), Math.Max(1, cssHeight));
            _options = _options with { Viewport = viewport };
            if (_page is null)
            {
                return BuildState();
            }

            Relayout();
            return BuildState();
        }, ct);

    public Task<BrowserPageState> SetDeviceScaleAsync(double scale, CancellationToken ct)
        => StateAsync(() =>
        {
            double clamped = Math.Max(0.25, scale);
            _options = _options with { DeviceScaleFactor = clamped };
            return BuildState();
        }, ct);

    public Task<BrowserPageState> AdvanceAsync(long? elapsedMs, CancellationToken ct)
        => StateAsync(() =>
        {
            if (_page is null)
            {
                return BuildState();
            }

            long time = elapsedMs ?? Math.Max(_frameTimeMs, _clock.ElapsedMilliseconds);
            if (time < _frameTimeMs)
            {
                time = _frameTimeMs;
            }

            long totalStart = Stopwatch.GetTimestamp();
            _frameTimeMs = time;
            LaidOutPage page = _page;

            long pumpStart = Stopwatch.GetTimestamp();
            page.Scripting?.PumpFrame(_frameTimeMs);
            var scrollState = page.ScrollState;
            var scroll = scrollState.Root;
            page.Scripting?.UpdateIntersectionObservations(
                scroll.OffsetX,
                scroll.OffsetY,
                page.Viewport.Width,
                page.Viewport.Height);
            long pumpMs = (long)Stopwatch.GetElapsedTime(pumpStart).TotalMilliseconds;

            long animStart = Stopwatch.GetTimestamp();
            _session.PrepareAnimationFrame(page, _frameTimeMs);
            if (_session.HasActiveAnimations(page))
            {
                _domMutationGeneration++;
            }
            long animMs = (long)Stopwatch.GetElapsedTime(animStart).TotalMilliseconds;

            long layoutStart = Stopwatch.GetTimestamp();
            RelayoutIfNeeded();

            if (_lastPointerHit is { } hit &&
                hit.ScrollVersion != scrollState.OffsetVersion &&
                UpdateHoverTarget(hit.X, hit.Y))
            {
                RelayoutIfNeeded();
            }
            long layoutMs = (long)Stopwatch.GetElapsedTime(layoutStart).TotalMilliseconds;
            long totalMs = (long)Stopwatch.GetElapsedTime(totalStart).TotalMilliseconds;

            if (totalMs >= 100)
            {
                BrowserDiagnostics.LogSlow(
                    "Browser.PageHost",
                    "AdvanceAsync",
                    totalMs,
                    $"url={_session.History.Current}, pump={pumpMs}ms, anim={animMs}ms, layout={layoutMs}ms, hasAnim={_session.HasActiveAnimations(_page)}");
            }

            return BuildState();
        }, ct);

    public Task<bool> NeedsRenderAsync(CancellationToken ct)
        => ReadAsync(NeedsRenderCore, ct);

    public Task<RgbaFrame> RenderAsync(CancellationToken ct)
        => ReadAsync(PaintCpuFrame, ct);

    public Task<IReadOnlyList<DrawCommand>?> BuildDisplayCommandsAsync(CancellationToken ct)
        => ReadAsync(BuildDisplayCommandsCore, ct);

    private bool NeedsRenderCore()
    {
        if (_page is null)
        {
            return false;
        }

        if (!ReferenceEquals(_page, _lastPaintedPage))
        {
            return true;
        }

        if (_page.DisplayListVersion != _lastPaintedDisplayListVersion ||
            _page.ScrollState.OffsetVersion != _lastPaintedScrollVersion ||
            _hoverPaintVersion != _lastPaintedHoverVersion ||
            _options.Viewport != _lastPaintedViewport ||
            Math.Abs(_options.DeviceScaleFactor - _lastPaintedScale) > 0.001)
        {
            return true;
        }

        return false;
    }

    private void MarkPainted(LaidOutPage page)
    {
        _lastPaintedPage = page;
        _lastPaintedDisplayListVersion = page.DisplayListVersion;
        _lastPaintedScrollVersion = page.ScrollState.OffsetVersion;
        _lastPaintedHoverVersion = _hoverPaintVersion;
        _lastPaintedViewport = _options.Viewport;
        _lastPaintedScale = _options.DeviceScaleFactor;
    }

    private RgbaFrame PaintCpuFrame()
    {
        LaidOutPage page = RequirePage();
        using RenderedBitmap bitmap = _session.RenderViewport(page, (float)_options.DeviceScaleFactor);
        MarkPainted(page);
        byte[] copy = new byte[bitmap.Rgba.Length];
        Buffer.BlockCopy(bitmap.Rgba, 0, copy, 0, bitmap.Rgba.Length);
        return new RgbaFrame(bitmap.Width, bitmap.Height, copy);
    }

    private IReadOnlyList<DrawCommand>? BuildDisplayCommandsCore()
    {
        if (_page is null)
        {
            return null;
        }

        LaidOutPage page = _page;
        var rootScroll = page.ScrollState.Root;
        var viewportRect = new Rect(
            rootScroll.OffsetX,
            rootScroll.OffsetY,
            _options.Viewport.Width,
            _options.Viewport.Height);

        IImageResolver? imageResolver = LaidOutPageImagesProperty?.GetValue(page) as IImageResolver;

        long buildStart = Stopwatch.GetTimestamp();
        DisplayList displayList = new DisplayListBuilder().Build(
            page.Root,
            viewportRect,
            HoverPaintStyle,
            imageResolver,
            page.ScrollOffsetLookup,
            viewportRect,
            page.StickyShiftLookup);
        long buildMs = (long)Stopwatch.GetElapsedTime(buildStart).TotalMilliseconds;

        MarkPainted(page);
        long translateStart = Stopwatch.GetTimestamp();
        IReadOnlyList<DrawCommand> translated = _displayListTranslator.Translate(
            displayList,
            _options.Viewport.Width,
            _options.Viewport.Height,
            rootScroll.OffsetX,
            rootScroll.OffsetY);
        long translateMs = (long)Stopwatch.GetElapsedTime(translateStart).TotalMilliseconds;
        long totalMs = buildMs + translateMs;

        if (totalMs >= 50)
        {
            BrowserDiagnostics.LogSlow(
                "Browser.PageHost",
                "BuildDisplayCommands",
                totalMs,
                $"url={_session.History.Current}, items={displayList.Items.Count}, cmds={translated.Count}, build={buildMs}ms, translate={translateMs}ms");
        }
        else if (translated.Count <= 1)
        {
            BrowserDiagnostics.LogWarning(
                "Browser.PageHost",
                $"Blank display list for {_session.History.Current}: items={displayList.Items.Count}, cmds={translated.Count}, docHeight={page.DocumentHeight:F0}");
        }

        return translated;
    }

    private async Task<BrowserPageResult> LoadInteractiveAsync(
        string operation,
        Func<Action<LaidOutPage>, Task<Result<LaidOutPage, RenderError>>> load,
        CancellationToken ct)
    {
        LaidOutPage? firstPaint = null;
        long navStart = Stopwatch.GetTimestamp();
        BrowserDiagnostics.LogInfo("Browser.Nav", $"Start {operation}");
        try
        {
            Result<LaidOutPage, RenderError> result = await load(page =>
            {
                firstPaint = page;
                long fpMs = (long)Stopwatch.GetElapsedTime(navStart).TotalMilliseconds;
                BrowserDiagnostics.LogInfo(
                    "Browser.Nav",
                    $"First paint for {operation} in {fpMs} ms (docHeight={page.DocumentHeight:F0}, hasScript={page.Scripting is not null})");
            }).ConfigureAwait(false);
            long elapsedMs = (long)Stopwatch.GetElapsedTime(navStart).TotalMilliseconds;

            if (result.IsErr)
            {
                if (firstPaint is not null && !ReferenceEquals(firstPaint, _page))
                {
                    firstPaint.Dispose();
                }

                BrowserDiagnostics.LogError(
                    "Browser.Nav",
                    $"Failed {operation} in {elapsedMs} ms: {result.Error.Message}");
                return BrowserPageResult.Fail(result.Error.Message);
            }

            LaidOutPage loaded = result.Value;
            ct.ThrowIfCancellationRequested();

            LaidOutPage? old = _page;
            _page = loaded;
            _clock.Restart();
            _frameTimeMs = 0;
            ResetInteractionStateForNewPage();

            _session.PrepareAnimationFrame(_page, 0);
            SyncLayoutTracking(_page);

            if (firstPaint is not null && !ReferenceEquals(firstPaint, _page))
            {
                firstPaint.Dispose();
            }

            if (old is not null && !ReferenceEquals(old, _page))
            {
                old.Dispose();
            }

            BrowserPageState state = BuildState();
            BrowserDiagnostics.LogInfo(
                "Browser.Nav",
                $"Loaded {operation} in {elapsedMs} ms -> url={state.Url}, title=\"{state.Title}\", docHeight={_page.DocumentHeight:F0}, hasScript={_page.Scripting is not null}, hasAnim={state.HasActiveAnimations}");
            return BrowserPageResult.Ok(state);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            long elapsedMs = (long)Stopwatch.GetElapsedTime(navStart).TotalMilliseconds;
            BrowserDiagnostics.LogInfo("Browser.Nav", $"Cancelled {operation} after {elapsedMs} ms");
            throw;
        }
        catch (Exception ex)
        {
            long elapsedMs = (long)Stopwatch.GetElapsedTime(navStart).TotalMilliseconds;
            BrowserDiagnostics.LogError("Browser.Nav", $"Exception during {operation} after {elapsedMs} ms", ex);
            return BrowserPageResult.Fail(ex.Message);
        }
    }

    private BrowserPageState BuildState()
    {
        var scroll = _page?.ScrollState.Root;
        string title = _page?.Document
            .DescendantElements()
            .FirstOrDefault(e => e.LocalName == "title")
            ?.TextContent ?? string.Empty;

        bool hasAnimations = _page is not null && _session.HasActiveAnimations(_page);

        return new BrowserPageState(
            Url: _session.History.Current ?? string.Empty,
            Title: title,
            ViewportWidth: _options.Viewport.Width,
            ViewportHeight: _options.Viewport.Height,
            ScrollX: scroll?.OffsetX ?? 0,
            ScrollY: scroll?.OffsetY ?? 0,
            History: _session.History.Entries.ToArray(),
            HistoryIndex: _session.History.Index,
            CanGoBack: _session.History.CanGoBack,
            CanGoForward: _session.History.CanGoForward,
            SelectionRects: _selectionRects,
            SelectedText: _selectedText,
            HasActiveAnimations: hasAnimations);
    }

    private LaidOutPage RequirePage() => _page ?? throw new NoPageLoadedException();

    private void SyncLayoutTracking(LaidOutPage page)
    {
        _lastLayoutGeneration = _domMutationGeneration;
        _lastLayoutHovered = _hoverStyleTarget;
        _lastLayoutFocused = page.Document.FocusedElement;
        _lastLayoutViewport = _options.Viewport;
    }

    private void RelayoutIfNeeded()
    {
        if (_page is null)
        {
            return;
        }

        LaidOutPage page = _page;
        Element? hovered = _hoverStyleTarget;
        Element? focused = page.Document.FocusedElement;

        bool sameGeneration = _lastLayoutGeneration == _domMutationGeneration;
        bool sameFocus = ReferenceEquals(_lastLayoutFocused, focused);
        bool sameViewport = _lastLayoutViewport == _options.Viewport;
        bool sameHover = ReferenceEquals(_lastLayoutHovered, hovered);

        if (sameGeneration && sameFocus && sameViewport && sameHover)
        {
            return;
        }

        if (sameGeneration && sameFocus && sameViewport && !sameHover &&
            TryRepaintHover(page, _lastLayoutHovered) &&
            TryRepaintHover(page, hovered))
        {
            _lastLayoutHovered = hovered;
            _hoverPaintVersion++;
            return;
        }

        Relayout();
    }

    private void Relayout()
    {
        long start = Stopwatch.GetTimestamp();
        LaidOutPage old = RequirePage();
        old.Style.InteractionContext = new SelectorMatchContext
        {
            HoveredElement = old.Style.InteractionContext?.HoveredElement,
            FocusedElement = old.Document.FocusedElement,
        };

        _session.PrepareAnimationFrame(old, _frameTimeMs);
        LaidOutPage relaid = _session.RelayoutCurrent(old, _options);
        _page = relaid;
        if (!ReferenceEquals(old, relaid))
        {
            old.Dispose();
        }

        _hoverPaintStyles.Clear();
        _hoverStyleTarget = _page.Style.HoverStyleTarget(_page.Style.InteractionContext?.HoveredElement);
        SyncLayoutTracking(_page);
        InvalidateFragmentCache();

        long elapsedMs = (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if (elapsedMs >= 100)
        {
            BrowserDiagnostics.LogSlow(
                "Browser.PageHost",
                "Relayout",
                elapsedMs,
                $"url={_session.History.Current}, viewport={_options.Viewport.Width:F0}x{_options.Viewport.Height:F0}");
        }
    }

    private Task<T> ReadAsync<T>(Func<T> work, CancellationToken ct)
        => RunAsync(() => Task.FromResult(work()), ct);

    private Task<BrowserPageState> StateAsync(Func<BrowserPageState> work, CancellationToken ct)
        => RunAsync(() => Task.FromResult(work()), ct);

    private async Task<T> RunAsync<T>(Func<Task<T>> work, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ct.ThrowIfCancellationRequested();
            return await work().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            try
            {
                _page?.Dispose();
            }
            finally
            {
                _page = null;
                _lastPaintedPage = null;
                InvalidateFragmentCache();
                _session.Dispose();
            }
        }
        finally
        {
            _gate.Release();
            _gate.Dispose();
        }
    }
}
