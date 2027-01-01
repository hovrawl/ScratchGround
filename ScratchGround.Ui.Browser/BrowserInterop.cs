using System.Runtime.InteropServices.JavaScript;

namespace ScratchGround;

/// <summary>
/// The calls between the C# host and wwwroot/scratchground.js. Every call goes from C# into JavaScript; JavaScript
/// reaches C# only through the two callbacks <see cref="Mount"/> hands it, one for frames and one for input and
/// resizes.
/// </summary>
/// <remarks>
/// There are deliberately no <c>[JSExport]</c> methods. A module can only find exports through
/// <c>getAssemblyExports</c> on .NET's own WebAssembly runtime; NetWasm has no such call, and it gives exports only to
/// the page through the object its loader returns. Callbacks passed in at mount work the same on both runtimes. .NET
/// passes delegates of up to three arguments, so an event's numbers travel separately: JavaScript keeps them in a
/// small buffer and C# copies them out with <see cref="ReadEvent"/> while handling the event.
/// </remarks>
internal static partial class BrowserInterop
{
    internal const string ModuleName = "ScratchGround.Ui.Browser";

    /// <summary>Where the build puts scratchground.js, relative to .NET's <c>_framework</c> folder. A constant,
    /// because NetWasm binds imported modules at build time and needs their URL as one; NetWasm bundles the file
    /// from this package's static web assets.</summary>
    internal const string ModuleUrl = "../_content/ScratchGround.Ui.Browser/scratchground.js";

    /// <summary>Mounts the host; resolves to the renderer used, "webgl" or "canvas".</summary>
    [JSImport("mount", ModuleName)]
    internal static partial Task<string> Mount(int hostId, string canvasId,
        [JSMarshalAs<JSType.Function<JSType.Number, JSType.String, JSType.Boolean>>] Func<int, string?, bool> onEvent,
        [JSMarshalAs<JSType.Function<JSType.Number>>] Action<double> onFrame,
        string renderer);

    [JSImport("drawStats", ModuleName)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static partial double[] DrawStats(int hostId);

    /// <summary>Copies the numbers of the event being handled into <paramref name="into"/>.</summary>
    [JSImport("readEvent", ModuleName)]
    internal static partial void ReadEvent([JSMarshalAs<JSType.MemoryView>] Span<double> into);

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

    [JSImport("setMultiTouch", ModuleName)]
    internal static partial void SetMultiTouch(int hostId, bool on);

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

    [JSImport("loadFont", ModuleName)]
    internal static partial Task LoadFont(string family, string weight, byte[] bytes);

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
}
