namespace ScratchGround;

/// <summary>A point on the virtual desktop in signed physical pixels.</summary>
/// <param name="X">Horizontal position; negative on monitors left of the primary one.</param>
/// <param name="Y">Vertical position; negative on monitors above the primary one.</param>
public readonly record struct PixelPoint(int X, int Y);

/// <summary>A size in physical pixels.</summary>
/// <param name="Width">Width in physical pixels.</param>
/// <param name="Height">Height in physical pixels.</param>
public readonly record struct PixelSize(int Width, int Height);

/// <summary>A rectangle in signed virtual-desktop physical pixels.</summary>
/// <remarks>
/// The virtual desktop spans every monitor, with (0, 0) at the primary monitor's top-left corner, so X and Y can be
/// negative. Places that take a window rectangle (<see cref="WindowsUiHostOptions"/>,
/// <see cref="WindowsUiHost.SetBounds"/>) need a positive width and height whose edges fit in an <see cref="int"/>.
/// </remarks>
/// <param name="X">Left edge in physical pixels.</param>
/// <param name="Y">Top edge in physical pixels.</param>
/// <param name="Width">Width in physical pixels.</param>
/// <param name="Height">Height in physical pixels.</param>
public readonly record struct ScreenPixelRect(int X, int Y, int Width, int Height)
{
    /// <summary>The right edge (exclusive), <c>X + Width</c>.</summary>
    /// <exception cref="OverflowException">The sum does not fit in an <see cref="int"/>.</exception>
    public int Right => checked(X + Width);

    /// <summary>The bottom edge (exclusive), <c>Y + Height</c>.</summary>
    /// <exception cref="OverflowException">The sum does not fit in an <see cref="int"/>.</exception>
    public int Bottom => checked(Y + Height);
}

/// <summary>One monitor's geometry, from <see cref="WindowsUiHost.PrimaryMonitor"/>,
/// <see cref="WindowsUiHost.MonitorAt"/> or <see cref="WindowsUiHost.CursorMonitor"/>.</summary>
/// <param name="Bounds">The whole monitor in virtual-desktop physical pixels.</param>
/// <param name="WorkArea">The part not covered by the taskbar and docked app bars; place windows inside this.</param>
/// <param name="Dpi">The monitor's DPI (96 is 100% scaling). Use it to convert logical sizes with
/// <see cref="WindowsUiGeometry.ToPixels"/>.</param>
public readonly record struct WindowsMonitorInfo(ScreenPixelRect Bounds, ScreenPixelRect WorkArea, uint Dpi);

/// <summary>One monitor from <see cref="WindowsUiHost.AllMonitors"/>, with its Windows device name and whether it is
/// the primary monitor.</summary>
/// <param name="DeviceName">The Windows display device name, such as <c>\\.\DISPLAY1</c>. Stable while the display
/// setup is unchanged; useful for remembering which monitor a window was on.</param>
/// <param name="IsPrimary">Whether this is the primary monitor.</param>
/// <param name="Bounds">The whole monitor in virtual-desktop physical pixels.</param>
/// <param name="WorkArea">The part not covered by the taskbar and docked app bars.</param>
/// <param name="Dpi">The monitor's DPI (96 is 100% scaling).</param>
public sealed record WindowsMonitorDescriptor(
    string DeviceName,
    bool IsPrimary,
    ScreenPixelRect Bounds,
    ScreenPixelRect WorkArea,
    uint Dpi);

/// <summary>A file type choice in a file dialog (<see cref="WindowsUiHost.ShowOpenFileDialog"/>,
/// <see cref="WindowsUiHost.ShowSaveFileDialog"/>).</summary>
/// <param name="Name">What the dialog shows, such as "Images". Must not be empty or whitespace.</param>
/// <param name="Pattern">Semicolon-separated patterns, such as "*.png;*.jpg". Must not be empty or
/// whitespace.</param>
public sealed record WindowsUiFileDialogFilter(string Name, string Pattern);

/// <summary>A point in logical units (DIPs).</summary>
/// <param name="X">Horizontal position in logical units (DIPs).</param>
/// <param name="Y">Vertical position in logical units (DIPs).</param>
public readonly record struct LogicalPoint(float X, float Y);

/// <summary>Pixel-space presentation and surface geometry derived from logical bounds, animation padding, and shadow margin.</summary>
internal readonly record struct WindowsUiChromeGeometry(
    int PresentationPaddingPixels,
    int ShadowMarginPixels,
    ScreenPixelRect PresentationBounds,
    PixelSize SurfaceSize,
    bool NeedsPresentationWindow);

/// <summary>Helpers for placing windows on monitors and converting between physical pixels and logical units
/// (DIPs).</summary>
/// <remarks>One logical unit is one physical pixel at 96 DPI (100% scaling).</remarks>
public static class WindowsUiGeometry
{
    /// <summary>Returns a rectangle of the given size centred in an area, usually a monitor's work area.</summary>
    /// <param name="workArea">The area to centre in, in physical pixels.</param>
    /// <param name="size">The window size in physical pixels. It may be larger than the area; the result then
    /// overhangs it equally on both sides.</param>
    /// <returns>The centred rectangle in virtual-desktop physical pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="workArea"/> has a width or height of 0 or less,
    /// or edges that don't fit in an <see cref="int"/>; or <paramref name="size"/> has a width or height of 0 or
    /// less.</exception>
    public static ScreenPixelRect CenteredWithin(ScreenPixelRect workArea, PixelSize size)
    {
        ValidateRect(workArea, nameof(workArea));
        if (size.Width <= 0 || size.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(size), "Window dimensions must be positive.");
        }

        int x = checked(workArea.X + (workArea.Width - size.Width) / 2);
        int y = checked(workArea.Y + (workArea.Height - size.Height) / 2);
        return new ScreenPixelRect(x, y, size.Width, size.Height);
    }

    /// <summary>Converts a size in logical units (DIPs) to physical pixels at a DPI, rounding up.</summary>
    /// <param name="widthDips">Width in logical units (DIPs); finite and above 0.</param>
    /// <param name="heightDips">Height in logical units (DIPs); finite and above 0.</param>
    /// <param name="dpi">The target monitor's DPI, such as <see cref="WindowsMonitorInfo.Dpi"/>.</param>
    /// <returns>The size in physical pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A size is not finite, is 0 or less, or is larger than
    /// <see cref="int.MaxValue"/>; or <paramref name="dpi"/> is 0.</exception>
    /// <exception cref="OverflowException">The pixel size does not fit in an <see cref="int"/>.</exception>
    public static PixelSize ToPixels(float widthDips, float heightDips, uint dpi)
    {
        Positive(widthDips, nameof(widthDips));
        Positive(heightDips, nameof(heightDips));
        if (dpi == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dpi), "DPI must be greater than zero.");
        }

        return new PixelSize(
            checked((int)MathF.Ceiling(widthDips * dpi / 96f)),
            checked((int)MathF.Ceiling(heightDips * dpi / 96f)));
    }

    /// <summary>Grows window bounds by a padding on every side, the way the host sizes its presentation window when
    /// <see cref="WindowsUiHostOptions.PresentationPaddingDips"/> is above 0.</summary>
    /// <param name="contentBounds">The window bounds in physical pixels.</param>
    /// <param name="paddingDips">Padding in logical units (DIPs); finite and 0 or more. Rounded up to whole
    /// pixels.</param>
    /// <param name="dpi">The window's DPI.</param>
    /// <returns>The padded bounds in physical pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="contentBounds"/> or the result is not a valid
    /// rectangle (width or height 0 or less, or edges that don't fit in an <see cref="int"/>), the padding is negative
    /// or not finite, or <paramref name="dpi"/> is 0.</exception>
    public static ScreenPixelRect InflateForPresentation(
        ScreenPixelRect contentBounds,
        float paddingDips,
        uint dpi)
    {
        ValidateRect(contentBounds, nameof(contentBounds));
        int paddingPixels = PaddingToPixels(paddingDips, dpi);
        var result = new ScreenPixelRect(
            checked(contentBounds.X - paddingPixels),
            checked(contentBounds.Y - paddingPixels),
            checked(contentBounds.Width + 2 * paddingPixels),
            checked(contentBounds.Height + 2 * paddingPixels));
        ValidateRect(result, nameof(contentBounds));
        return result;
    }

    internal static WindowsUiChromeGeometry ComputeChromeGeometry(
        ScreenPixelRect contentBounds,
        float presentationPaddingDips,
        float shadowMarginDips,
        uint dpi)
    {
        ValidateRect(contentBounds, nameof(contentBounds));
        int presentationPaddingPixels = PaddingToPixels(presentationPaddingDips, dpi);
        int shadowMarginPixels = PaddingToPixels(shadowMarginDips, dpi);
        int totalPaddingPixels = checked(presentationPaddingPixels + shadowMarginPixels);
        bool needsPresentationWindow = presentationPaddingPixels > 0 || shadowMarginPixels > 0;

        var presentationBounds = new ScreenPixelRect(
            checked(contentBounds.X - totalPaddingPixels),
            checked(contentBounds.Y - totalPaddingPixels),
            checked(contentBounds.Width + 2 * totalPaddingPixels),
            checked(contentBounds.Height + 2 * totalPaddingPixels));
        ValidateRect(presentationBounds, nameof(contentBounds));

        var surfaceSize = new PixelSize(
            checked(contentBounds.Width + 2 * shadowMarginPixels),
            checked(contentBounds.Height + 2 * shadowMarginPixels));

        return new WindowsUiChromeGeometry(
            presentationPaddingPixels,
            shadowMarginPixels,
            presentationBounds,
            surfaceSize,
            needsPresentationWindow);
    }

    /// <summary>Converts a client position in physical pixels, such as <see cref="WindowsUiInputEvent.ClientX"/> and
    /// <see cref="WindowsUiInputEvent.ClientY"/>, to logical units (DIPs) without rounding.</summary>
    /// <param name="x">Client x in physical pixels.</param>
    /// <param name="y">Client y in physical pixels.</param>
    /// <param name="dpi">The window's DPI, such as <see cref="WindowsUiInputEvent.Dpi"/>.</param>
    /// <returns>The position in logical units (DIPs), the same space as element bounds in an
    /// <see cref="ElementFrame"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dpi"/> is 0.</exception>
    public static LogicalPoint ClientPixelsToDips(int x, int y, uint dpi)
    {
        if (dpi == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dpi), "DPI must be greater than zero.");
        }

        float scale = 96f / dpi;
        return new LogicalPoint(x * scale, y * scale);
    }

    internal static void ValidateRect(ScreenPixelRect rect, string name)
    {
        if (rect.Width <= 0 || rect.Height <= 0 ||
            (long)rect.X + rect.Width is > int.MaxValue or < int.MinValue ||
            (long)rect.Y + rect.Height is > int.MaxValue or < int.MinValue)
        {
            throw new ArgumentOutOfRangeException(name,
                "Rectangle dimensions must be positive and its edges must fit in signed pixels.");
        }
    }

    internal static int PaddingToPixels(float paddingDips, uint dpi)
    {
        ValidatePadding(paddingDips, nameof(paddingDips));
        if (dpi == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dpi), "DPI must be greater than zero.");
        }

        return checked((int)MathF.Ceiling(paddingDips * dpi / 96f));
    }

    private static void Positive(float value, string name)
    {
        if (!float.IsFinite(value) || value <= 0 || value > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(name, "Expected a finite positive logical size.");
        }
    }

    private static void ValidatePadding(float value, string name)
    {
        if (!float.IsFinite(value) || value < 0 || value > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(name, "Expected a finite non-negative logical padding.");
        }
    }
}

/// <summary>Settings for one borderless window, passed to <see cref="WindowsUiHost"/> or the
/// <see cref="WindowsUiWindow"/> constructor.</summary>
/// <remarks>
/// <see cref="Bounds"/> is in physical pixels, so compute it for the monitor the window will open on, for example
/// with <see cref="WindowsUiGeometry.ToPixels"/> and <see cref="WindowsUiGeometry.CenteredWithin"/> on
/// <see cref="WindowsUiHost.CursorMonitor"/>. The app needs a PerMonitorV2 DPI-awareness manifest; without one
/// Windows reports 96 DPI and stretches the window, which looks blurry on scaled displays.
/// </remarks>
public sealed record WindowsUiHostOptions
{
    /// <summary>Creates window settings and checks them.</summary>
    /// <param name="title">The window title shown in the taskbar, Alt+Tab and Task Manager. Required.</param>
    /// <param name="bounds">The window's initial position and size in virtual-desktop physical pixels.</param>
    /// <param name="topmost">Whether the window stays above normal windows. On by default.</param>
    /// <param name="hotKey">A system-wide hotkey to register when <see cref="WindowsUiHost.Run"/> starts, or
    /// null.</param>
    /// <param name="presentationPaddingDips">Extra room in logical units (DIPs) around the window for surface
    /// animations to draw into; 0 (the default) for none.</param>
    /// <param name="showInTaskbar">Whether the window has a taskbar button and appears in Alt+Tab. On by
    /// default.</param>
    /// <param name="noActivate">Whether the window stays out of the foreground when shown or clicked, like a
    /// toolbar or on-screen keyboard. Off by default.</param>
    /// <param name="acceptsFileDrops">Whether files dropped from Explorer arrive as
    /// <see cref="WindowsUiInputKind.FilesDropped"/>. Off by default.</param>
    /// <param name="chrome">Initial host-owned window chrome (drop shadow and border), or null for
    /// <see cref="WindowsUiWindowChrome.None"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="title"/> is null, empty or whitespace.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bounds"/> has a width or height of 0 or less or
    /// edges that don't fit in an <see cref="int"/>, or <paramref name="presentationPaddingDips"/> is negative or not
    /// finite.</exception>
    public WindowsUiHostOptions(
        string title,
        ScreenPixelRect bounds,
        bool topmost = true,
        WindowsUiHotKey? hotKey = null,
        float presentationPaddingDips = 0,
        bool showInTaskbar = true,
        bool noActivate = false,
        bool acceptsFileDrops = false,
        WindowsUiWindowChrome? chrome = null)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ArgumentException("A window title is required.", nameof(title));
        }

        WindowsUiGeometry.ValidateRect(bounds, nameof(bounds));
        if (!float.IsFinite(presentationPaddingDips) || presentationPaddingDips < 0 ||
            presentationPaddingDips > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(presentationPaddingDips),
                "Presentation padding must be finite and non-negative.");
        }

        WindowsUiWindowChrome resolvedChrome = chrome ?? WindowsUiWindowChrome.None;
        resolvedChrome.Validate(nameof(chrome));

        Title = title;
        Bounds = bounds;
        Topmost = topmost;
        HotKey = hotKey;
        PresentationPaddingDips = presentationPaddingDips;
        ShowInTaskbar = showInTaskbar;
        NoActivate = noActivate;
        AcceptsFileDrops = acceptsFileDrops;
        Chrome = resolvedChrome;
    }

    /// <summary>The window title shown in the taskbar, Alt+Tab and Task Manager. The window has no title bar, so it
    /// is not drawn; draw your own if you want one.</summary>
    public string Title { get; }

    /// <summary>The window's initial position and size in virtual-desktop physical pixels.</summary>
    /// <remarks>The window is borderless: it has no frame, title bar or resize edges, and the user can't move or
    /// resize it unless the app calls <see cref="WindowsUiHost.SetBounds"/> (for example from a drag on a
    /// title-bar element).</remarks>
    public ScreenPixelRect Bounds { get; }

    /// <summary>Whether the window stays above normal windows. Use <see cref="WindowsUiHost.EnsureTopmost"/> to
    /// restore the order if another topmost window covers it.</summary>
    public bool Topmost { get; }

    /// <summary>A system-wide hotkey registered when <see cref="WindowsUiHost.Run"/> starts, or null for
    /// none.</summary>
    /// <remarks>Presses arrive through <see cref="WindowsUiHostCallbacks.GlobalHotKeyPressed"/>
    /// (<see cref="WindowsUiWindow.OnGlobalHotKeyPressed"/>), also while the window is hidden. If another program
    /// already owns the chord, <see cref="WindowsUiHost.Run"/> throws a
    /// <see cref="System.ComponentModel.Win32Exception"/> before the window shows.</remarks>
    public WindowsUiHotKey? HotKey { get; }

    /// <summary>Extra room in logical units (DIPs) around the window that surface animations can draw into; 0 for
    /// none.</summary>
    /// <remarks>When above 0, the host draws into a second, click-through window that is larger by this much on
    /// every side, so a <see cref="WindowsUiSurfaceAnimation"/> that slides or scales the surface isn't clipped at the
    /// window's edge. Input still only lands inside <see cref="Bounds"/>.</remarks>
    public float PresentationPaddingDips { get; }

    /// <summary>Whether the window has a taskbar button and appears in Alt+Tab. When false it is a tool window
    /// with neither.</summary>
    public bool ShowInTaskbar { get; }

    /// <summary>Whether the window stays out of the foreground when it is shown or clicked, so the app the user was
    /// typing in keeps keyboard focus. Such a window gets no key or character input unless
    /// <see cref="WindowsUiHost.Activate"/> brings it forward.</summary>
    public bool NoActivate { get; }

    /// <summary>When true, files and folders dropped on the window arrive as
    /// <see cref="WindowsUiInputKind.FilesDropped"/>. Off by default, so windows that don't want drops show the
    /// no-drop cursor.</summary>
    public bool AcceptsFileDrops { get; }

    /// <summary>Initial host-owned window chrome (drop shadow and border). Defaults to
    /// <see cref="WindowsUiWindowChrome.None"/>.</summary>
    public WindowsUiWindowChrome Chrome { get; }

    /// <summary>
    /// An optional limit on how many elements one description may hold; <see cref="LayoutCapacity.Unlimited"/> (no
    /// limit) by default.
    /// </summary>
    /// <remarks>
    /// With a tier set, a description with more elements makes layout throw an <see cref="ArgumentException"/>, which
    /// ends <see cref="WindowsUiHost.Run"/>. Set one only to catch a runaway description early, with an object
    /// initializer: <c>new WindowsUiHostOptions("App", bounds) { LayoutCapacity = LayoutCapacity.Large }</c>.
    /// </remarks>
    public LayoutCapacity LayoutCapacity { get; init; } = LayoutCapacity.Unlimited;

    /// <summary>
    /// Who breaks wrapped text into rows: DirectWrite (<see cref="TextLineBreaking.Native"/>, the default) or
    /// ScratchGround (<see cref="TextLineBreaking.ScratchGround"/>), which breaks at the same places as the browser
    /// host.
    /// </summary>
    /// <remarks>
    /// With <see cref="TextLineBreaking.ScratchGround"/>, ScratchGround picks the breaks after spaces and DirectWrite
    /// still shapes, draws, hit-tests and breaks a word that is wider than its row. It costs extra measuring the
    /// first time each wrapped text is laid out at a width; single-line text is unaffected. Set it with an object
    /// initializer: <c>new WindowsUiHostOptions("App", bounds) { LineBreaking = TextLineBreaking.ScratchGround }</c>.
    /// </remarks>
    public TextLineBreaking LineBreaking { get; init; } = TextLineBreaking.Native;

    /// <summary>
    /// Fonts the app ships, each the bytes of one .ttf or .otf file; empty (the default) for the system's fonts only.
    /// </summary>
    /// <remarks>
    /// Name a font's family in <see cref="TextStyle.Family"/> as usual: a family found here wins over an installed one
    /// of the same name, and any other family still comes from the system. Files of one family add up, so ship one per
    /// weight (or a variable font) and pick with <see cref="TextStyle.Weight"/>. Nothing is installed on the user's
    /// computer. The bytes are copied when <see cref="WindowsUiHost.Run"/> starts, which throws an
    /// <see cref="ArgumentException"/> naming the font if one can't be read, or a
    /// <see cref="PlatformNotSupportedException"/> before Windows 10 version 1703. Set it with an object initializer:
    /// <c>new WindowsUiHostOptions("App", bounds) { Fonts = [File.ReadAllBytes("Fredoka.ttf")] }</c>.
    /// </remarks>
    public IReadOnlyList<ReadOnlyMemory<byte>> Fonts { get; init; } = [];

    /// <summary>
    /// Draws the window's elements' aspects, including the app's own <see cref="IElementPaintAspect"/> data; null (the
    /// default) draws only the built-in ones.
    /// </summary>
    /// <remarks>
    /// Pass a subclass of <see cref="ElementAspectRenderer"/> to draw your own aspects, such as icons, in paint order
    /// and inside their ancestors' clips, instead of adding commands after layout. The host calls it on the UI thread
    /// during every layout pass. Set it with an object initializer: <c>new WindowsUiHostOptions("App", bounds) {
    /// AspectRenderer = new MyAspects() }</c>.
    /// </remarks>
    public ElementAspectRenderer? AspectRenderer { get; init; }
}