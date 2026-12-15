using ScratchGround;

namespace ScratchGround.Browser.Engine;

public readonly record struct BrowserSelectionRect(float X, float Y, float Width, float Height);

public sealed record BrowserPageState(
    string Url,
    string Title,
    int ViewportWidth,
    int ViewportHeight,
    double ScrollX,
    double ScrollY,
    IReadOnlyList<string> History,
    int HistoryIndex,
    bool CanGoBack,
    bool CanGoForward,
    IReadOnlyList<BrowserSelectionRect>? SelectionRects = null,
    string? SelectedText = null,
    bool HasActiveAnimations = false)
{
    public static BrowserPageState Empty { get; } = new(
        Url: string.Empty,
        Title: string.Empty,
        ViewportWidth: 0,
        ViewportHeight: 0,
        ScrollX: 0,
        ScrollY: 0,
        History: [],
        HistoryIndex: -1,
        CanGoBack: false,
        CanGoForward: false,
        SelectionRects: [],
        SelectedText: null,
        HasActiveAnimations: false);
}

public sealed record BrowserPageResult(BrowserPageState? State, string? ErrorMessage)
{
    public bool IsOk => ErrorMessage is null && State is not null;

    public static BrowserPageResult Ok(BrowserPageState state) => new(state, null);

    public static BrowserPageResult Fail(string errorMessage) => new(null, errorMessage);
}

public interface IBrowserPageSession : IAsyncDisposable
{
    Task<BrowserPageResult> NavigateAsync(string url, CancellationToken ct);
    Task<BrowserPageResult> BackAsync(CancellationToken ct);
    Task<BrowserPageResult> ForwardAsync(CancellationToken ct);
    Task<BrowserPageResult> ReloadAsync(CancellationToken ct);
    Task<BrowserPageState> ResizeAsync(int cssWidth, int cssHeight, CancellationToken ct);
    Task<BrowserPageState> SetDeviceScaleAsync(double scale, CancellationToken ct);
    Task<BrowserPageState> ScrollToAsync(double x, double y, CancellationToken ct);
    Task<BrowserPageState> ScrollAsync(double x, double y, double deltaX, double deltaY, CancellationToken ct);
    Task<BrowserPageState> MoveAsync(double x, double y, CancellationToken ct);
    Task<BrowserPageState> MouseDownAsync(double x, double y, int button, bool shift, bool ctrl, bool alt, CancellationToken ct);
    Task<BrowserPageResult> MouseUpAsync(double x, double y, int button, bool shift, bool ctrl, bool alt, CancellationToken ct);
    Task<BrowserPageState> TypeTextAsync(string text, CancellationToken ct);
    Task<BrowserPageState> PressKeyAsync(string key, bool shift, bool ctrl, bool alt, CancellationToken ct);
    Task<BrowserPageState> AdvanceAsync(long? elapsedMs, CancellationToken ct);
    Task<bool> NeedsRenderAsync(CancellationToken ct);
    Task<RgbaFrame> RenderAsync(CancellationToken ct);
    Task<IReadOnlyList<DrawCommand>?> BuildDisplayCommandsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<DrawCommand>?>(null);
    Task<BrowserPageState> GetStateAsync(CancellationToken ct);
}
