namespace ScratchGround.Testing;

/// <summary>Which app a <see cref="BrowserApp"/> opens, and the screen it opens on.</summary>
/// <param name="Site">The app's published <c>wwwroot</c> folder, or the address of a running site. A folder needs no
/// server: the browser is handed its files directly.</param>
/// <param name="CanvasId">The id of the app's canvas on the page.</param>
public sealed record BrowserOptions(string Site, string CanvasId)
{
    /// <summary>The window's width in logical units (CSS pixels).</summary>
    public int Width { get; init; } = 1280;

    /// <summary>The window's height in logical units (CSS pixels).</summary>
    public int Height { get; init; } = 800;

    /// <summary>Physical pixels per logical unit: 1 on a standard screen, 2 or 3 on most phones.</summary>
    public float PixelRatio { get; init; } = 1;

    /// <summary>The system's light or dark choice, as the page sees it.</summary>
    public UiColorScheme ColorScheme { get; init; } = UiColorScheme.Light;

    /// <summary>Which browser. Fingers and pens need Chromium.</summary>
    public BrowserKind Browser { get; init; } = BrowserKind.Chromium;

    /// <summary>Whether the browser shows on the desktop, to watch.</summary>
    public bool Show { get; init; }

    /// <summary>The page to open within the site, with any query, such as <c>?mode=demo</c>.</summary>
    public string Page { get; init; } = "";

    /// <summary>How long the page may take to load and mount the app.</summary>
    public TimeSpan StartTimeout { get; init; } = TimeSpan.FromSeconds(60);
}

/// <summary>A browser Playwright can run.</summary>
public enum BrowserKind
{
    /// <summary>Chromium, as in Chrome and Edge.</summary>
    Chromium,

    /// <summary>Firefox.</summary>
    Firefox,

    /// <summary>WebKit, as in Safari.</summary>
    WebKit
}
