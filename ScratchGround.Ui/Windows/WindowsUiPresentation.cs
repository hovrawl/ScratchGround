namespace ScratchGround;

/// <summary>A system-wide hotkey chord, such as Ctrl+Alt+Space, that reaches the window even when another app has
/// focus or the window is hidden.</summary>
/// <remarks>
/// Set it as <see cref="WindowsUiHostOptions.HotKey"/> or register it with
/// <see cref="WindowsUiHost.RegisterGlobalHotKey"/>; presses arrive through
/// <see cref="WindowsUiWindow.OnGlobalHotKeyPressed"/>. Registration fails with a
/// <see cref="System.ComponentModel.Win32Exception"/> when another program already owns the chord, so prefer chords
/// unlikely to clash and avoid ones Windows reserves (many Windows-key chords).
/// </remarks>
public sealed record WindowsUiHotKey
{
    /// <summary>Creates a hotkey chord.</summary>
    /// <param name="key">The key pressed with the modifiers.</param>
    /// <param name="control">Whether Ctrl is part of the chord.</param>
    /// <param name="alt">Whether Alt is part of the chord.</param>
    /// <param name="shift">Whether Shift is part of the chord.</param>
    /// <param name="windows">Whether the Windows key is part of the chord.</param>
    /// <param name="noRepeat">When true (the default), holding the chord fires once rather than repeating.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="key"/> is not a defined
    /// <see cref="WindowsUiKey"/> value.</exception>
    /// <exception cref="ArgumentException">No modifier is set; a global hotkey needs at least one of Ctrl, Alt, Shift
    /// or Windows.</exception>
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

    /// <summary>The key pressed with the modifiers.</summary>
    public WindowsUiKey Key { get; }

    /// <summary>Whether Ctrl is part of the chord.</summary>
    public bool Control { get; }

    /// <summary>Whether Alt is part of the chord.</summary>
    public bool Alt { get; }

    /// <summary>Whether Shift is part of the chord.</summary>
    public bool Shift { get; }

    /// <summary>Whether the Windows key is part of the chord.</summary>
    public bool Windows { get; }

    /// <summary>Whether holding the chord fires once rather than repeating.</summary>
    public bool NoRepeat { get; }
}

/// <summary>
/// How the whole window surface is shown: an offset, scale and opacity applied by the compositor on top of the drawn
/// frame, plus whether the window is visible and takes input.
/// </summary>
/// <remarks>
/// Return one from <see cref="WindowsUiWindow.PresentSurface"/> (with
/// <see cref="WindowsUiWindow.HasSurfacePresentation"/> overridden to true) to hide, show, fade or shift the window
/// without redrawing or re-laying out. Offsets are in logical units (DIPs); scale is about the surface centre. It does
/// not move the window itself, so anything shifted or scaled past the window's edge is clipped unless
/// <see cref="WindowsUiHostOptions.PresentationPaddingDips"/> leaves room. Input still hit-tests against the unshifted
/// layout, so set <see cref="AcceptsInput"/> to false whenever the surface is away from rest.
/// </remarks>
public sealed record WindowsUiSurfacePresentation
{
    /// <summary>Creates a presentation with the same scale on both axes.</summary>
    /// <param name="offsetXDips">Horizontal offset in logical units (DIPs); must be finite.</param>
    /// <param name="offsetYDips">Vertical offset in logical units (DIPs); must be finite.</param>
    /// <param name="scale">Scale about the surface centre on both axes; finite and above 0 (1 is normal size).</param>
    /// <param name="opacity">Opacity from 0 (transparent) to 1 (opaque).</param>
    /// <param name="isVisible">Whether the window is shown. False hides the window entirely.</param>
    /// <param name="acceptsInput">Whether the window takes pointer and key input. Must be false when
    /// <paramref name="isVisible"/> is false.</param>
    /// <exception cref="ArgumentOutOfRangeException">An offset is not finite, <paramref name="scale"/> is not finite
    /// or is 0 or less, or <paramref name="opacity"/> is outside 0 to 1.</exception>
    /// <exception cref="ArgumentException"><paramref name="acceptsInput"/> is true while
    /// <paramref name="isVisible"/> is false.</exception>
    public WindowsUiSurfacePresentation(
        float offsetXDips,
        float offsetYDips,
        float scale,
        float opacity,
        bool isVisible,
        bool acceptsInput)
        : this(offsetXDips, offsetYDips, scale, scale, opacity, isVisible, acceptsInput)
    {
    }

    /// <summary>Creates a presentation with separate horizontal and vertical scale.</summary>
    /// <param name="offsetXDips">Horizontal offset in logical units (DIPs); must be finite.</param>
    /// <param name="offsetYDips">Vertical offset in logical units (DIPs); must be finite.</param>
    /// <param name="scaleX">Horizontal scale about the surface centre; finite and above 0 (1 is normal size).</param>
    /// <param name="scaleY">Vertical scale about the surface centre; finite and above 0 (1 is normal size).</param>
    /// <param name="opacity">Opacity from 0 (transparent) to 1 (opaque).</param>
    /// <param name="isVisible">Whether the window is shown. False hides the window entirely.</param>
    /// <param name="acceptsInput">Whether the window takes pointer and key input. Must be false when
    /// <paramref name="isVisible"/> is false.</param>
    /// <exception cref="ArgumentOutOfRangeException">An offset is not finite, a scale is not finite or is 0 or less,
    /// or <paramref name="opacity"/> is outside 0 to 1.</exception>
    /// <exception cref="ArgumentException"><paramref name="acceptsInput"/> is true while
    /// <paramref name="isVisible"/> is false.</exception>
    public WindowsUiSurfacePresentation(
        float offsetXDips,
        float offsetYDips,
        float scaleX,
        float scaleY,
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

        if (!float.IsFinite(scaleX) || scaleX <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scaleX), "Surface scale must be finite and positive.");
        }

        if (!float.IsFinite(scaleY) || scaleY <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scaleY), "Surface scale must be finite and positive.");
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
        ScaleX = scaleX;
        ScaleY = scaleY;
        Opacity = opacity;
        IsVisible = isVisible;
        AcceptsInput = acceptsInput;
    }

    /// <summary>Horizontal offset in logical units (DIPs).</summary>
    public float OffsetXDips { get; }

    /// <summary>Vertical offset in logical units (DIPs).</summary>
    public float OffsetYDips { get; }

    /// <summary>The horizontal scale, the same as <see cref="ScaleX"/>. Kept for code written against the
    /// uniform-scale constructor; read <see cref="ScaleX"/> and <see cref="ScaleY"/> when they can differ.</summary>
    public float Scale => ScaleX;

    /// <summary>Horizontal scale about the surface centre (1 is normal size).</summary>
    public float ScaleX { get; }

    /// <summary>Vertical scale about the surface centre (1 is normal size).</summary>
    public float ScaleY { get; }

    /// <summary>Opacity from 0 (transparent) to 1 (opaque).</summary>
    public float Opacity { get; }

    /// <summary>Whether the window is shown.</summary>
    public bool IsVisible { get; }

    /// <summary>Whether the window takes pointer and key input. Never true while <see cref="IsVisible"/> is
    /// false.</summary>
    public bool AcceptsInput { get; }

    /// <summary>The normal state: no offset, scale 1, fully opaque, visible and taking input.</summary>
    public static WindowsUiSurfacePresentation VisibleRest { get; } = new(0, 0, 1, 1, true, true);
}