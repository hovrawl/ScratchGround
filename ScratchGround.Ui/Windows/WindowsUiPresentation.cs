namespace ScratchGround;

/// <summary>A native-free global hotkey chord registered by a managed Windows UI host.</summary>
public sealed record WindowsUiHotKey
{
    public WindowsUiHotKey(
        WindowsUiKey key,
        bool control = false,
        bool alt = false,
        bool shift = false,
        bool windows = false,
        bool noRepeat = true)
    {
        if (!Enum.IsDefined(key))
        {
            throw new ArgumentOutOfRangeException(nameof(key), key, "The hotkey key is not supported.");
        }

        if (!control && !alt && !shift && !windows)
        {
            throw new ArgumentException("A global hotkey must include at least one modifier.");
        }

        Key = key;
        Control = control;
        Alt = alt;
        Shift = shift;
        Windows = windows;
        NoRepeat = noRepeat;
    }

    public WindowsUiKey Key { get; }
    public bool Control { get; }
    public bool Alt { get; }
    public bool Shift { get; }
    public bool Windows { get; }
    public bool NoRepeat { get; }
}

/// <summary>
/// A transform applied to the host's retained composition surface, separate from element layout.
/// Offsets are DIPs; scale is about the surface center.
/// </summary>
public sealed record WindowsUiSurfacePresentation
{
    public WindowsUiSurfacePresentation(
        float offsetXDips,
        float offsetYDips,
        float scale,
        float opacity,
        bool isVisible,
        bool acceptsInput)
    {
        if (!float.IsFinite(offsetXDips))
        {
            throw new ArgumentOutOfRangeException(nameof(offsetXDips));
        }

        if (!float.IsFinite(offsetYDips))
        {
            throw new ArgumentOutOfRangeException(nameof(offsetYDips));
        }

        if (!float.IsFinite(scale) || scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "Surface scale must be finite and positive.");
        }

        if (!float.IsFinite(opacity) || opacity is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(opacity), "Surface opacity must be between zero and one.");
        }

        if (acceptsInput && !isVisible)
        {
            throw new ArgumentException("A hidden surface cannot accept input.", nameof(acceptsInput));
        }

        OffsetXDips = offsetXDips;
        OffsetYDips = offsetYDips;
        Scale = scale;
        Opacity = opacity;
        IsVisible = isVisible;
        AcceptsInput = acceptsInput;
    }

    public float OffsetXDips { get; }
    public float OffsetYDips { get; }
    public float Scale { get; }
    public float Opacity { get; }
    public bool IsVisible { get; }
    public bool AcceptsInput { get; }

    public static WindowsUiSurfacePresentation VisibleRest { get; } = new(0, 0, 1, 1, true, true);
}