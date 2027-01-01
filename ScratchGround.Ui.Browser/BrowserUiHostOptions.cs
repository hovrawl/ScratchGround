namespace ScratchGround;

/// <summary>One bundled font file to register with the browser's <c>FontFace</c> loader before the first frame.</summary>
/// <param name="Family">The font family name used in <see cref="TextStyle.Family"/>.</param>
/// <param name="Bytes">The raw <c>.ttf</c>, <c>.otf</c>, <c>.woff</c> or <c>.woff2</c> font bytes.</param>
/// <param name="Weight">Optional CSS weight descriptor (e.g. <c>"400"</c> or <c>"100 900"</c> for variable fonts).</param>
public readonly record struct BrowserFontFace(string Family, ReadOnlyMemory<byte> Bytes, string Weight = "100 900");

/// <summary>What draws a <see cref="BrowserUiHost"/>'s canvas.</summary>
public enum BrowserRenderer
{
    /// <summary>The canvas's 2D context: the default, in every browser.</summary>
    Canvas2D,

    /// <summary>
    /// WebGL 2: the whole scene on the GPU, flat UI included, through one pipeline that a later perspective transform
    /// can use. Text is rasterized once per string, font and scale into an atlas; paths rely on the canvas's
    /// multisampling for smooth edges. A browser without WebGL 2 falls back to <see cref="Canvas2D"/>; see
    /// <see cref="BrowserUiHost.ActiveRenderer"/>.
    /// </summary>
    WebGL
}

/// <summary>How a <see cref="BrowserUiHost"/> attaches to the page.</summary>
/// <param name="CanvasId">The id of the <c>&lt;canvas&gt;</c> element the app's page placed. The host draws into it
/// and listens to its input; the page's own CSS decides its size and position.</param>
public sealed record BrowserUiHostOptions(string CanvasId)
{
    /// <summary>The most elements a description may hold; unlimited by default.</summary>
    public LayoutCapacity LayoutCapacity { get; init; } = LayoutCapacity.Unlimited;

    /// <summary>A colour to fill the canvas with under every frame, or null (the default) to leave it transparent so
    /// the page shows through where the scene draws nothing.</summary>
    public DrawColor? ClearColor { get; init; }

    /// <summary>How often the caret blinks while a text editor has focus, in milliseconds.</summary>
    public int CaretBlinkMilliseconds { get; init; } = 530;

    /// <summary>Draws the canvas's elements' aspects, including the app's own <see cref="IElementPaintAspect"/> data;
    /// null (the default) draws only the built-in ones. Pass a subclass of <see cref="ElementAspectRenderer"/> to draw
    /// your own aspects in paint order and inside their ancestors' clips.</summary>
    public ElementAspectRenderer? AspectRenderer { get; init; }

    /// <summary>
    /// Font files bundled by the app and loaded into <c>document.fonts</c> on mount, matching
    /// <c>WindowsUiHostOptions.Fonts</c> so deployments don't need hand-written CSS <c>@font-face</c> rules.
    /// </summary>
    public IReadOnlyList<BrowserFontFace> Fonts { get; init; } = [];

    /// <summary>Sends every finger on a touch screen as its own pointer, each with its own
    /// <see cref="UiInputEvent.PointerId"/>, instead of turning a second finger into a <see cref="UiInputKind.Pinch"/>.
    /// Off by default. With it on, the app does its own two-finger gestures, and one hand can hold a drag while the
    /// other taps: the first finger down on an interactive element presses it as usual, and the other fingers send
    /// pointer events (with the element under them in <see cref="UiInputEvent.ElementPath"/>) but neither press nor
    /// activate anything until that press ends. A finger the browser cancels sends
    /// <see cref="UiInputKind.PointerCaptureLost"/> with its id. A lifted finger sends no
    /// <see cref="UiInputKind.PointerLeft"/>.</summary>
    public bool MultiTouch { get; init; }

    /// <summary>What draws the canvas: <see cref="BrowserRenderer.Canvas2D"/> (the default) or
    /// <see cref="BrowserRenderer.WebGL"/>. Chosen once, when the host mounts.</summary>
    public BrowserRenderer Renderer { get; init; } = BrowserRenderer.Canvas2D;
}
