namespace ScratchGround.Style;

/// <summary>The colour roles a theme names. A recipe is painted in one role.</summary>
public enum StyleRole
{
    /// <summary>Dark neutral panels and secondary controls.</summary>
    NeutralDark,
    /// <summary>The "yes" colour: primary buttons, confirmations.</summary>
    AccentGreen,
    /// <summary>Fire: danger, attack, an orange-red element colour.</summary>
    Fire,
    /// <summary>Water: a blue element colour.</summary>
    Water,
    /// <summary>Wind: a green-teal element colour.</summary>
    Wind,
    /// <summary>Light: a warm gold element colour.</summary>
    Light,
    /// <summary>Shadow: a purple element colour.</summary>
    Shadow,
}

/// <summary>The three tones of one role: the top of a gradient, the body colour and a deep shade.</summary>
/// <param name="Light">The lightest tone, at the top of a body gradient.</param>
/// <param name="Base">The body colour.</param>
/// <param name="Dark">A deeper shade, for pressed bodies and dots.</param>
public sealed record StyleRoleColors(DrawColor Light, DrawColor Base, DrawColor Dark);

/// <summary>Every role's colours.</summary>
/// <param name="NeutralDark">Dark neutral.</param>
/// <param name="AccentGreen">The "yes" green.</param>
/// <param name="Fire">Fire.</param>
/// <param name="Water">Water.</param>
/// <param name="Wind">Wind.</param>
/// <param name="Light">Light.</param>
/// <param name="Shadow">Shadow.</param>
public sealed record StylePalette(
    StyleRoleColors NeutralDark,
    StyleRoleColors AccentGreen,
    StyleRoleColors Fire,
    StyleRoleColors Water,
    StyleRoleColors Wind,
    StyleRoleColors Light,
    StyleRoleColors Shadow)
{
    /// <summary>The colours of one role.</summary>
    /// <param name="role">The role.</param>
    /// <returns>Its three tones.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The role is not one of <see cref="StyleRole"/>.</exception>
    public StyleRoleColors this[StyleRole role] => role switch
    {
        StyleRole.NeutralDark => NeutralDark,
        StyleRole.AccentGreen => AccentGreen,
        StyleRole.Fire => Fire,
        StyleRole.Water => Water,
        StyleRole.Wind => Wind,
        StyleRole.Light => Light,
        StyleRole.Shadow => Shadow,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown role."),
    };
}

/// <summary>The drop shadow under raised frames.</summary>
/// <param name="OffsetX">How far right it falls, in logical units.</param>
/// <param name="OffsetY">How far down it falls.</param>
/// <param name="Softness">How far either side of its edge it fades.</param>
/// <param name="Opacity">Its darkness, from 0 to 1.</param>
public sealed record StyleShadow(float OffsetX, float OffsetY, float Softness, float Opacity);

/// <summary>The halftone dot texture.</summary>
/// <param name="Period">How far the dot pattern repeats across and down, in logical units. The dots sit on a grid
/// turned 45 degrees, so neighbouring dots are <c>Period / sqrt(2)</c> apart.</param>
/// <param name="DotRadius">The dots' largest radius, in logical units.</param>
/// <param name="Strength">How dark the dots are, from 0 to 1.</param>
public sealed record StyleHalftone(float Period, float DotRadius, float Strength);

/// <summary>Named heights for frames, so a recipe can be baked at a few sizes and chosen by name.</summary>
public enum StyleSizeClass
{
    /// <summary>Compact controls.</summary>
    Small,
    /// <summary>The usual size.</summary>
    Medium,
    /// <summary>Large controls and headings.</summary>
    Large,
}

/// <summary>The height of each size class, in logical units.</summary>
/// <param name="Small">Small.</param>
/// <param name="Medium">Medium.</param>
/// <param name="Large">Large.</param>
public sealed record StyleSizes(float Small, float Medium, float Large)
{
    /// <summary>The height of one size class.</summary>
    /// <param name="size">The size class.</param>
    /// <returns>Its height in logical units.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The size class is not one of <see cref="StyleSizeClass"/>.</exception>
    public float this[StyleSizeClass size] => size switch
    {
        StyleSizeClass.Small => Small,
        StyleSizeClass.Medium => Medium,
        StyleSizeClass.Large => Large,
        _ => throw new ArgumentOutOfRangeException(nameof(size), size, "Unknown size class."),
    };
}

/// <summary>
/// The numbers and colours every recipe is painted from. Change the theme and every frame changes with it.
/// </summary>
/// <remarks>Sizes are logical units; the painter multiplies them by the pixel density it bakes for.</remarks>
/// <param name="Palette">Colours per role.</param>
/// <param name="Outline">The outline colour every raised frame shares.</param>
/// <param name="OutlineWidth">The outline's width.</param>
/// <param name="CornerRadius">Panel corner radius.</param>
/// <param name="Chamfer">How far the corners of chamfered shapes (tabs) are cut.</param>
/// <param name="SlantDegrees">The lean of slanted shapes (bars), from upright.</param>
/// <param name="Bevel">The inner rim's strength, from 0 to 1.</param>
/// <param name="Gloss">The gloss's strength, from 0 to 1.</param>
/// <param name="Halftone">The dot texture.</param>
/// <param name="Shadow">The drop shadow.</param>
/// <param name="Sizes">Height per size class.</param>
/// <param name="FontFamily">The display font (used by glyph baking later); null for none chosen.</param>
public sealed record StyleTheme(
    StylePalette Palette,
    DrawColor Outline,
    float OutlineWidth,
    float CornerRadius,
    float Chamfer,
    float SlantDegrees,
    float Bevel,
    float Gloss,
    StyleHalftone Halftone,
    StyleShadow Shadow,
    StyleSizes Sizes,
    string? FontFamily = null)
{
    /// <summary>The storybook look: navy outlines, glossy greens, warm element colours.</summary>
    public static StyleTheme Storybook { get; } = new(
        new StylePalette(
            NeutralDark: Tones(0x4A4F6E, 0x2E3250, 0x1C1F36),
            AccentGreen: Tones(0x9BE36A, 0x3FA34D, 0x2A7436),
            Fire: Tones(0xFFB36B, 0xE5532F, 0xA8301F),
            Water: Tones(0x8FD3FF, 0x2F86E5, 0x1D57A8),
            Wind: Tones(0x9AF0C8, 0x2DB38A, 0x1C7A5E),
            Light: Tones(0xFFF0A0, 0xF2B530, 0xB57D14),
            Shadow: Tones(0xC9A2FF, 0x7E4BD6, 0x52309A)),
        Outline: Hex(0x161A30),
        OutlineWidth: 2.5f,
        CornerRadius: 10,
        Chamfer: 8,
        SlantDegrees: 14,
        Bevel: 0.5f,
        Gloss: 0.22f,
        Halftone: new StyleHalftone(Period: 6, DotRadius: 1.25f, Strength: 0.2f),
        Shadow: new StyleShadow(OffsetX: 0, OffsetY: 3, Softness: 2.5f, Opacity: 0.38f),
        Sizes: new StyleSizes(Small: 32, Medium: 44, Large: 56));

    private static StyleRoleColors Tones(int light, int @base, int dark) => new(Hex(light), Hex(@base), Hex(dark));

    private static DrawColor Hex(int rgb) =>
        new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);
}
