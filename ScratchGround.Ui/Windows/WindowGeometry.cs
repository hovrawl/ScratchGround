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

    private static void Positive(float value, string name)
    {
        if (!float.IsFinite(value) || value <= 0 || value > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(name, "Expected a finite positive logical size.");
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
        WindowsUiHotKey? hotKey = null)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ArgumentException("A window title is required.", nameof(title));
        }

        WindowsUiGeometry.ValidateRect(bounds, nameof(bounds));
        Title = title;
        Bounds = bounds;
        Topmost = topmost;
        HotKey = hotKey;
    }

    public string Title { get; }
    public ScreenPixelRect Bounds { get; }
    public bool Topmost { get; }
    public WindowsUiHotKey? HotKey { get; }
}