using System.Runtime.InteropServices.JavaScript;

namespace ScratchGround;

/// <summary>
/// The calls between the C# host and wwwroot/scratchground.js. Imports run JavaScript synchronously on the browser's
/// main thread; exports are what the module calls for input, resizes and frames. Every export catches its host's
/// failures, so no managed exception crosses into the page.
/// </summary>
internal static partial class BrowserInterop
{
    internal const string ModuleName = "ScratchGround.Ui.Browser";

    [JSImport("mount", ModuleName)]
    internal static partial Task Mount(int hostId, string canvasId);

    [JSImport("unmount", ModuleName)]
    internal static partial void Unmount(int hostId);

    [JSImport("requestFrame", ModuleName)]
    internal static partial void RequestFrame(int hostId);

    [JSImport("now", ModuleName)]
    internal static partial double Now();

    [JSImport("setCaretTimer", ModuleName)]
    internal static partial void SetCaretTimer(int hostId, int intervalMilliseconds);

    [JSImport("setCursor", ModuleName)]
    internal static partial void SetCursor(int hostId, string cursor);

    [JSImport("setPointerCapture", ModuleName)]
    internal static partial void SetPointerCapture(int hostId, int pointerId, bool capture);

    [JSImport("setTextInput", ModuleName)]
    internal static partial void SetTextInput(int hostId, bool active);

    [JSImport("focus", ModuleName)]
    internal static partial void Focus(int hostId);

    [JSImport("writeClipboard", ModuleName)]
    internal static partial bool WriteClipboard(string text);

    [JSImport("measureText", ModuleName)]
    internal static partial double MeasureText(string font, string text);

    [JSImport("fontMetrics", ModuleName)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static partial double[] FontMetrics(string font);

    [JSImport("uploadImage", ModuleName)]
    internal static partial void UploadImage(int hostId, int imageId, int width, int height,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> rgbaPixels);

    [JSImport("releaseImage", ModuleName)]
    internal static partial void ReleaseImage(int hostId, int imageId);

    [JSImport("draw", ModuleName)]
    internal static partial void Draw(int hostId,
        [JSMarshalAs<JSType.MemoryView>] Span<double> ops,
        [JSMarshalAs<JSType.Array<JSType.String>>] string[] strings,
        bool full, double dirtyX, double dirtyY, double dirtyWidth, double dirtyHeight,
        [JSMarshalAs<JSType.Array<JSType.Number>>] double[]? clearColor);

    [JSExport]
    internal static void OnResize(int hostId, double cssWidth, double cssHeight, double devicePixelRatio) =>
        BrowserUiHost.Find(hostId)?.HandleResize(cssWidth, cssHeight, devicePixelRatio);

    [JSExport]
    internal static void OnFrame(int hostId, double timeMilliseconds) =>
        BrowserUiHost.Find(hostId)?.HandleFrame(timeMilliseconds);

    [JSExport]
    internal static void OnPointer(int hostId, int action, double x, double y, int button, int pointerKind,
        int pointerId, int modifiers) =>
        BrowserUiHost.Find(hostId)?.HandlePointer(action, (float)x, (float)y, button, pointerKind, pointerId,
            modifiers);

    [JSExport]
    internal static void OnLostPointerCapture(int hostId, int pointerId) =>
        BrowserUiHost.Find(hostId)?.HandleLostPointerCapture(pointerId);

    [JSExport]
    internal static bool OnWheel(int hostId, double x, double y, double deltaX, double deltaY, int deltaMode,
        int modifiers) =>
        BrowserUiHost.Find(hostId)?.HandleWheel((float)x, (float)y, deltaX, deltaY, deltaMode, modifiers) ?? false;

    [JSExport]
    internal static bool OnKey(int hostId, bool down, string code, bool repeat, int modifiers) =>
        BrowserUiHost.Find(hostId)?.HandleKey(down, code, repeat, modifiers) ?? false;

    [JSExport]
    internal static bool OnText(int hostId, string text) =>
        BrowserUiHost.Find(hostId)?.HandleText(text) ?? false;

    [JSExport]
    internal static void OnFocus(int hostId, bool focused) =>
        BrowserUiHost.Find(hostId)?.HandleFocus(focused);

    [JSExport]
    internal static void OnCaretTick(int hostId) =>
        BrowserUiHost.Find(hostId)?.HandleCaretTick();
}
