namespace ScratchGround;

/// <summary>How a <see cref="BrowserUiHost"/> attaches to the page.</summary>
/// <param name="CanvasId">The id of the <c>&lt;canvas&gt;</c> element the app's page placed. The host draws into it
/// and listens to its input; the page's own CSS decides its size and position.</param>
public sealed record BrowserUiHostOptions(string CanvasId)
{
    /// <summary>The most elements a description may hold; unlimited by default.</summary>
    public LayoutCapacity LayoutCapacity { get; init; } = LayoutCapacity.Unlimited;

    /// <summary>
    /// Where to load scratchground.js from. The default is where the .NET WebAssembly build puts this package's
    /// static file, relative to the runtime's <c>_framework</c> folder. Change it only if the app serves the file
    /// somewhere else, and only on .NET's own runtime: NetWasm binds modules at build time from their constant URL.
    /// </summary>
    public string ModuleUrl { get; init; } = BrowserInterop.DefaultModuleUrl;

    /// <summary>A colour to fill the canvas with under every frame, or null (the default) to leave it transparent so
    /// the page shows through where the scene draws nothing.</summary>
    public DrawColor? ClearColor { get; init; }

    /// <summary>How often the caret blinks while a text editor has focus, in milliseconds.</summary>
    public int CaretBlinkMilliseconds { get; init; } = 530;
}
