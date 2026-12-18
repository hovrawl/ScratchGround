namespace ScratchGround;

/// <summary>A point on the virtual desktop in signed physical pixels.</summary>
public readonly record struct PixelPoint(int X, int Y);

/// <summary>A size in physical pixels.</summary>
public readonly record struct PixelSize(int Width, int Height);

/// <summary>A rectangle in signed virtual-desktop physical pixels.</summary>
public readonly record struct ScreenPixelRect(int X, int Y, int Width, int Height)
{
    public int Right => checked(X + Width);
    public int Bottom => checked(Y + Height);
}

/// <summary>Monitor geometry returned by the Windows host without exposing generated Win32 types.</summary>
public readonly record struct WindowsMonitorInfo(ScreenPixelRect Bounds, ScreenPixelRect WorkArea, uint Dpi);

/// <summary>Full monitor descriptor including Win32 device name and primary flag.</summary>
public sealed record WindowsMonitorDescriptor(
    string DeviceName,
    bool IsPrimary,
    ScreenPixelRect Bounds,
    ScreenPixelRect WorkArea,
    uint Dpi);

/// <summary>A native file-picker filter with a display name and semicolon-separated patterns.</summary>
public sealed record WindowsUiFileDialogFilter(string Name, string Pattern);

/// <summary>A point in logical units (DIPs).</summary>
public readonly record struct LogicalPoint(float X, float Y);

/// <summary>Pure helpers for signed monitor geometry and client-pixel conversion.</summary>
public static class WindowsUiGeometry
{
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

/// <summary>Configuration for one borderless, library-managed Windows UI window.</summary>
public sealed record WindowsUiHostOptions
{
    public WindowsUiHostOptions(
        string title,
        ScreenPixelRect bounds,
        bool topmost = true,
        WindowsUiHotKey? hotKey = null,
        float presentationPaddingDips = 0,
        bool showInTaskbar = true,
        bool noActivate = false,
        bool acceptsFileDrops = false)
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

        Title = title;
        Bounds = bounds;
        Topmost = topmost;
        HotKey = hotKey;
        PresentationPaddingDips = presentationPaddingDips;
        ShowInTaskbar = showInTaskbar;
        NoActivate = noActivate;
        AcceptsFileDrops = acceptsFileDrops;
    }

    public string Title { get; }
    public ScreenPixelRect Bounds { get; }
    public bool Topmost { get; }
    public WindowsUiHotKey? HotKey { get; }
    public float PresentationPaddingDips { get; }
    public bool ShowInTaskbar { get; }
    public bool NoActivate { get; }

    /// <summary>When true, files and folders dropped on the window arrive as
    /// <see cref="WindowsUiInputKind.FilesDropped"/>. Off by default, so windows that don't want drops show the
    /// no-drop cursor.</summary>
    public bool AcceptsFileDrops { get; }

    /// <summary>
    /// How many elements one description may hold before layout throws (<see cref="LayoutCapacity.Standard"/>,
    /// 511, by default). Raise it for windows with long unvirtualized lists or dense documents.
    /// </summary>
    public LayoutCapacity LayoutCapacity { get; init; } = LayoutCapacity.Standard;
}