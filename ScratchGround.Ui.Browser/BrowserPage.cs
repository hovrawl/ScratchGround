namespace ScratchGround;

/// <summary>
/// The page as the host sees it: everything <see cref="BrowserUiHost"/> asks of the browser. The host talks to the
/// real page through <see cref="JsBrowserPage"/>; ScratchGround.Testing gives it one with no browser behind it, so
/// tests run the host's own input, capture, caret and frame logic instead of a copy of it.
/// </summary>
/// <remarks>The members match scratchground.js's exports, one for one. The page reports back through the two callbacks
/// passed to <see cref="Mount"/>, as the module does.</remarks>
internal abstract class BrowserPage
{
    /// <summary>Loads what the page needs before the first <see cref="Mount"/>.</summary>
    internal abstract Task Load();

    internal virtual Task LoadFont(string family, string weight, byte[] bytes) => Task.CompletedTask;

    internal abstract Task<string> Mount(int hostId, string canvasId, Func<int, string?, bool> onEvent, Action<double> onFrame, string renderer);
    internal abstract void ReadEvent(Span<double> into);
    internal abstract void Unmount(int hostId);
    internal abstract void RequestFrame(int hostId);

    /// <summary>The page's clock, in milliseconds.</summary>
    internal abstract double Now();

    internal abstract void SetCaretTimer(int hostId, int intervalMilliseconds);
    internal abstract void SetCursor(int hostId, UiCursor cursor);
    internal abstract void SetPointerCapture(int hostId, int pointerId, bool capture);
    internal abstract void SetMultiTouch(int hostId, bool on);
    internal abstract void SetTextInput(int hostId, bool active);
    internal abstract void Focus(int hostId);
    internal abstract bool WriteClipboard(string text);

    /// <summary>The width of one run of text on one line, in logical units.</summary>
    internal abstract double MeasureText(TextStyle style, string text);

    /// <summary>A style's line metrics, in logical units.</summary>
    internal abstract (float Ascent, float Descent) FontMetrics(TextStyle style);

    internal abstract void UploadImage(int hostId, int imageId, int width, int height, Span<byte> rgbaPixels);
    internal abstract void ReleaseImage(int hostId, int imageId);

    internal abstract void Draw(int hostId, Span<double> ops, string[] strings, bool full, double dirtyX, double dirtyY,
        double dirtyWidth, double dirtyHeight, double[]? clearColor);
}

/// <summary>The real page, through scratchground.js.</summary>
internal sealed class JsBrowserPage : BrowserPage
{
    private static Task? moduleLoad;

    private readonly BrowserFonts fonts = new();

    /// <summary>One for every host: the module keeps each host's state by its id.</summary>
    internal static JsBrowserPage Instance { get; } = new();

    internal override Task Load()
    {
        // NetWasm binds imported modules at build time and needs the name and URL as constants, so there is one URL:
        // the package's static web asset.
        if (moduleLoad is null || moduleLoad.IsFaulted)
        {
            moduleLoad = System.Runtime.InteropServices.JavaScript.JSHost.ImportAsync(BrowserInterop.ModuleName,
                BrowserInterop.ModuleUrl);
        }

        return moduleLoad;
    }

    internal override Task LoadFont(string family, string weight, byte[] bytes) =>
        BrowserInterop.LoadFont(family, weight, bytes);

    internal override Task<string> Mount(int hostId, string canvasId, Func<int, string?, bool> onEvent,
        Action<double> onFrame, string renderer) => BrowserInterop.Mount(hostId, canvasId, onEvent, onFrame, renderer);

    internal override void ReadEvent(Span<double> into) => BrowserInterop.ReadEvent(into);
    internal override void Unmount(int hostId) => BrowserInterop.Unmount(hostId);
    internal override void RequestFrame(int hostId) => BrowserInterop.RequestFrame(hostId);
    internal override double Now() => BrowserInterop.Now();

    internal override void SetCaretTimer(int hostId, int intervalMilliseconds) =>
        BrowserInterop.SetCaretTimer(hostId, intervalMilliseconds);

    internal override void SetCursor(int hostId, UiCursor cursor) =>
        BrowserInterop.SetCursor(hostId, BrowserUiHost.CssCursor(cursor));

    internal override void SetPointerCapture(int hostId, int pointerId, bool capture) =>
        BrowserInterop.SetPointerCapture(hostId, pointerId, capture);

    internal override void SetMultiTouch(int hostId, bool on) => BrowserInterop.SetMultiTouch(hostId, on);
    internal override void SetTextInput(int hostId, bool active) => BrowserInterop.SetTextInput(hostId, active);
    internal override void Focus(int hostId) => BrowserInterop.Focus(hostId);
    internal override bool WriteClipboard(string text) => BrowserInterop.WriteClipboard(text);

    internal override double MeasureText(TextStyle style, string text) =>
        BrowserInterop.MeasureText(fonts.Font(style), text);

    internal override (float Ascent, float Descent) FontMetrics(TextStyle style)
    {
        double[] measured = BrowserInterop.FontMetrics(fonts.Font(style));
        return ((float)measured[0], (float)measured[1]);
    }

    internal override void UploadImage(int hostId, int imageId, int width, int height, Span<byte> rgbaPixels) =>
        BrowserInterop.UploadImage(hostId, imageId, width, height, rgbaPixels);

    internal override void ReleaseImage(int hostId, int imageId) => BrowserInterop.ReleaseImage(hostId, imageId);

    internal override void Draw(int hostId, Span<double> ops, string[] strings, bool full, double dirtyX, double dirtyY,
        double dirtyWidth, double dirtyHeight, double[]? clearColor) =>
        BrowserInterop.Draw(hostId, ops, strings, full, dirtyX, dirtyY, dirtyWidth, dirtyHeight, clearColor);
}
