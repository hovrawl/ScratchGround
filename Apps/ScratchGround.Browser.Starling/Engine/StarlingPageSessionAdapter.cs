using Starling.Common;
using Starling.Common.Image;
using Starling.Engine;

namespace ScratchGround.Browser.Starling.Engine;

public sealed class StarlingPageSessionAdapter : IBrowserPageSession
{
    private readonly PageSession session;
    private readonly ITextClipboard? clipboard;

    public StarlingPageSessionAdapter(
        int initialWidth = 1280,
        int initialHeight = 800,
        double deviceScale = 1.0,
        ITextClipboard? clipboard = null)
    {
        this.clipboard = clipboard;
        var options = new RenderOptions(new ViewportSize(Math.Max(1, initialWidth), Math.Max(1, initialHeight)))
        {
            DeviceScaleFactor = Math.Max(0.25, deviceScale)
        };
        session = new PageSession(options);
    }

    public async Task<BrowserPageResult> NavigateAsync(string url, CancellationToken ct)
    {
        Result<PageState, RenderError> result = await session.NavigateAsync(url, ct).ConfigureAwait(false);
        return MapResult(result);
    }

    public async Task<BrowserPageResult> BackAsync(CancellationToken ct)
    {
        Result<PageState, RenderError> result = await session.BackAsync(ct).ConfigureAwait(false);
        return MapResult(result);
    }

    public async Task<BrowserPageResult> ForwardAsync(CancellationToken ct)
    {
        Result<PageState, RenderError> result = await session.ForwardAsync(ct).ConfigureAwait(false);
        return MapResult(result);
    }

    public async Task<BrowserPageResult> ReloadAsync(CancellationToken ct)
    {
        Result<PageState, RenderError> result = await session.ReloadAsync(ct).ConfigureAwait(false);
        return MapResult(result);
    }

    public async Task<BrowserPageState> ResizeAsync(int cssWidth, int cssHeight, CancellationToken ct)
    {
        PageState state = await session.ResizeAsync(
            new ViewportSize(Math.Max(1, cssWidth), Math.Max(1, cssHeight)),
            ct).ConfigureAwait(false);
        return MapState(state);
    }

    public async Task<BrowserPageState> SetDeviceScaleAsync(double scale, CancellationToken ct)
    {
        PageState state = await session.SetDeviceScaleAsync(Math.Max(0.25, scale), ct).ConfigureAwait(false);
        return MapState(state);
    }

    public async Task<BrowserPageState> ScrollToAsync(double x, double y, CancellationToken ct)
    {
        try
        {
            PageState state = await session.ScrollToAsync(x, y, ct).ConfigureAwait(false);
            return MapState(state);
        }
        catch (NoPageLoadedException)
        {
            return BrowserPageState.Empty;
        }
    }

    public async Task<BrowserPageState> ScrollAsync(double x, double y, double deltaX, double deltaY, CancellationToken ct)
    {
        try
        {
            PageState state = await session.ScrollAsync(x, y, deltaX, deltaY, ct).ConfigureAwait(false);
            return MapState(state);
        }
        catch (NoPageLoadedException)
        {
            return BrowserPageState.Empty;
        }
    }

    public async Task<BrowserPageState> MoveAsync(double x, double y, CancellationToken ct)
    {
        try
        {
            PageState state = await session.MoveAsync(x, y, ct).ConfigureAwait(false);
            return MapState(state);
        }
        catch (NoPageLoadedException)
        {
            return BrowserPageState.Empty;
        }
    }

    public async Task<BrowserPageState> MouseDownAsync(
        double x,
        double y,
        int button,
        bool shift,
        bool ctrl,
        bool alt,
        CancellationToken ct)
    {
        try
        {
            PageState state = await session.MouseDownAsync(
                x, y, MapMouseButton(button), shift, ctrl, alt, meta: false, ct).ConfigureAwait(false);
            return MapState(state);
        }
        catch (NoPageLoadedException)
        {
            return BrowserPageState.Empty;
        }
    }

    public async Task<BrowserPageResult> MouseUpAsync(
        double x,
        double y,
        int button,
        bool shift,
        bool ctrl,
        bool alt,
        CancellationToken ct)
    {
        try
        {
            Result<PageState, RenderError> result = await session.MouseUpAsync(
                x, y, MapMouseButton(button), shift, ctrl, alt, meta: false, ct).ConfigureAwait(false);
            return MapResult(result);
        }
        catch (NoPageLoadedException)
        {
            return BrowserPageResult.Ok(BrowserPageState.Empty);
        }
    }

    public async Task<BrowserPageState> TypeTextAsync(string text, CancellationToken ct)
    {
        try
        {
            PageState state = await session.TypeTextAsync(text, ct).ConfigureAwait(false);
            return MapState(state);
        }
        catch (NoTextControlFocusedException)
        {
            return await GetStateAsync(ct).ConfigureAwait(false);
        }
        catch (NoPageLoadedException)
        {
            return BrowserPageState.Empty;
        }
    }

    public async Task<BrowserPageState> PressKeyAsync(string key, bool shift, bool ctrl, bool alt, CancellationToken ct)
    {
        try
        {
            if (clipboard is not null && ctrl && !alt && !shift && key is "v" or "V")
            {
                if (clipboard.ReadText() is { } osText)
                {
                    session.Clipboard.WriteText(osText);
                }
            }

            long clipboardChangeBefore = session.Clipboard.ChangeCount;
            PageState state = await session.PressKeyAsync(key, shift, ctrl, alt, meta: false, ct).ConfigureAwait(false);

            if (clipboard is not null && session.Clipboard.ChangeCount != clipboardChangeBefore)
            {
                if (session.Clipboard.ReadText() is { } copiedText)
                {
                    clipboard.TryWriteText(copiedText);
                }
            }

            return MapState(state);
        }
        catch (NoPageLoadedException)
        {
            return BrowserPageState.Empty;
        }
    }

    public async Task<BrowserPageState> AdvanceAsync(long? elapsedMs, CancellationToken ct)
    {
        try
        {
            PageState state = await session.AdvanceAsync(ct).ConfigureAwait(false);
            return MapState(state);
        }
        catch (NoPageLoadedException)
        {
            return BrowserPageState.Empty;
        }
    }

    public Task<bool> NeedsRenderAsync(CancellationToken ct)
    {
        return session.BitmapOutput.NeedsRenderAsync(ct);
    }

    public async Task<RgbaFrame> RenderAsync(CancellationToken ct)
    {
        using var lease = await session.BitmapOutput.AcquireAsync(ct).ConfigureAwait(false);
        if (BitmapFrames.TryTake(lease, out var taken))
        {
            using (taken)
            {
                return new RgbaFrame(taken.Width, taken.Height, taken.Rgba);
            }
        }

        BitmapView view = lease.View;
        return new RgbaFrame(view.Width, view.Height, view.Rgba.ToArray());
    }

    public async Task<BrowserPageState> GetStateAsync(CancellationToken ct)
    {
        PageState state = await session.GetStateAsync(ct).ConfigureAwait(false);
        return MapState(state);
    }

    public ValueTask DisposeAsync()
    {
        return session.DisposeAsync();
    }

    private static MouseButton MapMouseButton(int button) => button switch
    {
        1 => MouseButton.Auxiliary,
        2 => MouseButton.Secondary,
        _ => MouseButton.Primary
    };

    private static BrowserPageResult MapResult(Result<PageState, RenderError> result)
    {
        return result.IsOk
            ? BrowserPageResult.Ok(MapState(result.Value))
            : BrowserPageResult.Fail(result.Error.Message);
    }

    private static BrowserPageState MapState(PageState state)
    {
        return new BrowserPageState(
            Url: state.Url ?? string.Empty,
            Title: state.Title ?? string.Empty,
            ViewportWidth: state.Viewport.Width,
            ViewportHeight: state.Viewport.Height,
            ScrollX: state.ScrollX,
            ScrollY: state.ScrollY,
            History: state.History,
            HistoryIndex: state.HistoryIndex,
            CanGoBack: state.CanGoBack,
            CanGoForward: state.CanGoForward);
    }
}
