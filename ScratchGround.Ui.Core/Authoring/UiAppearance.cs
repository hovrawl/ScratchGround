namespace ScratchGround;

/// <summary>Whether the user's system asks apps for light or dark colours.</summary>
public enum UiColorScheme
{
    /// <summary>The host can't tell, or no host has set it (a test, a builder that was never described by a host).</summary>
    Unknown,

    /// <summary>The system asks for light colours.</summary>
    Light,

    /// <summary>The system asks for dark colours.</summary>
    Dark
}

/// <summary>
/// What the user's system says about how apps should look. Read it in <c>Describe</c> from
/// <see cref="UiBuilder.Appearance"/> to follow the system's light or dark choice; which colours that means stays with
/// the app.
/// </summary>
/// <remarks>
/// Every host sets it before each <c>Describe</c>: the Windows host from the per-user <c>AppsUseLightTheme</c>
/// setting, the browser host from the <c>prefers-color-scheme</c> media query. Each host describes again when it
/// changes, so an app that reads it in <c>Describe</c> follows the system without listening for anything. In tests,
/// set <see cref="UiBuilder.Appearance"/> before describing.
/// </remarks>
/// <param name="ColorScheme">Light, dark, or not known.</param>
public readonly record struct UiAppearance(UiColorScheme ColorScheme)
{
    /// <summary>An appearance that asks for light colours.</summary>
    public static UiAppearance Light => new(UiColorScheme.Light);

    /// <summary>An appearance that asks for dark colours.</summary>
    public static UiAppearance Dark => new(UiColorScheme.Dark);

    /// <summary>Whether a host, the Designer or a test has said which scheme the system uses.</summary>
    public bool IsKnown => ColorScheme != UiColorScheme.Unknown;

    /// <summary>Whether the system asks for dark colours. False when it asks for light ones or isn't known.</summary>
    public bool IsDark => ColorScheme == UiColorScheme.Dark;

    /// <summary>Whether the system asks for light colours. False when it asks for dark ones or isn't known.</summary>
    public bool IsLight => ColorScheme == UiColorScheme.Light;

    internal static void Validate(UiAppearance appearance, string name)
    {
        if (!Enum.IsDefined(appearance.ColorScheme))
        {
            throw new ArgumentOutOfRangeException(name, "A colour scheme must be Unknown, Light or Dark.");
        }
    }
}
