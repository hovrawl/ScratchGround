namespace ScratchGround.Style;

/// <summary>The components the painter has recipes for.</summary>
public enum StyleRecipeKind
{
    /// <summary>A glossy pill button.</summary>
    Button,
    /// <summary>A dark dotted panel with a light inner border.</summary>
    Panel,
    /// <summary>A chamfered tab.</summary>
    Tab,
    /// <summary>A round badge.</summary>
    RoundBadge,
    /// <summary>A diamond badge.</summary>
    DiamondBadge,
    /// <summary>A banner with pointed ends.</summary>
    Ribbon,
    /// <summary>The body of a slanted meter.</summary>
    BarBody,
}

/// <summary>A component's state, which changes its tones.</summary>
public enum StyleState
{
    /// <summary>At rest.</summary>
    Normal,
    /// <summary>Held down: darker body, shadow pulled in, gloss dimmed.</summary>
    Pressed,
    /// <summary>Chosen, as a selected tab: lighter body and a stronger rim.</summary>
    Selected,
    /// <summary>Unavailable: washed-out colours, no dots.</summary>
    Disabled,
}

/// <summary>How a painted frame is cut so it can be drawn at sizes other than the one it was painted at.</summary>
public enum StyleSlicing
{
    /// <summary>Not cut: the whole picture is stretched (round and diamond badges).</summary>
    Whole,
    /// <summary>
    /// Fixed height, any width: left and right ends kept, the middle repeated across (buttons, tabs, ribbons, bars).
    /// </summary>
    Horizontal,
    /// <summary>Any size: corners kept, edges repeated along their side and the centre repeated both ways (panels).</summary>
    Both,
}

/// <summary>One layer of a recipe, with its colours already chosen from the theme and state.</summary>
/// <remarks>Distances are logical units, multiplied by the density when painted.</remarks>
public abstract record StyleLayer;

/// <summary>A soft drop shadow under the shape.</summary>
/// <param name="OffsetX">How far right it falls.</param>
/// <param name="OffsetY">How far down it falls.</param>
/// <param name="Softness">How far either side of its edge it fades.</param>
/// <param name="Color">Its colour.</param>
public sealed record ShadowLayer(float OffsetX, float OffsetY, float Softness, DrawColor Color) : StyleLayer;

/// <summary>The shape filled in one colour, its edge moved in by <paramref name="Inset"/>.</summary>
/// <param name="Color">The colour.</param>
/// <param name="Inset">How far in from the shape's edge.</param>
public sealed record FillLayer(DrawColor Color, float Inset) : StyleLayer;

/// <summary>The shape filled with a top-to-bottom gradient.</summary>
/// <param name="Top">The colour at <paramref name="From"/>.</param>
/// <param name="Bottom">The colour at <paramref name="To"/> and below.</param>
/// <param name="Inset">How far in from the shape's edge.</param>
/// <param name="From">Where the gradient starts, measured down from the shape's top.</param>
/// <param name="To">Where it ends, measured down from the shape's top; null for the shape's bottom.</param>
public sealed record GradientLayer(DrawColor Top, DrawColor Bottom, float Inset, float From = 0, float? To = null)
    : StyleLayer;

/// <summary>A thin light band just inside an edge, strongest at the top.</summary>
/// <param name="Color">Its colour.</param>
/// <param name="Width">Its width.</param>
/// <param name="Inset">Where its outer side is, in from the shape's edge.</param>
/// <param name="UntilFraction">How far down the shape it reaches before it has faded, from 0 to 1; 1 or more for all
/// the way round (a light inner border).</param>
public sealed record RimLayer(DrawColor Color, float Width, float Inset, float UntilFraction) : StyleLayer;

/// <summary>A smaller pill of light over the top of the shape, kept inside it.</summary>
/// <param name="Color">Its colour.</param>
/// <param name="SideInset">How far in from the left and right of the shape's box it starts, as a fraction of the
/// shape's height.</param>
/// <param name="Top">How far down from the shape's top it starts.</param>
/// <param name="HeightFraction">Its height, as a fraction of the shape's.</param>
/// <param name="MaskInset">How far inside the shape's edge it is cut off.</param>
public sealed record GlossLayer(DrawColor Color, float SideInset, float Top, float HeightFraction, float MaskInset)
    : StyleLayer;

/// <summary>Halftone dots inside the shape.</summary>
/// <param name="Color">Their colour.</param>
/// <param name="Period">How far the pattern repeats across and down. Painted at a whole number of pixels so the
/// repeated middle of a frame joins up.</param>
/// <param name="Radius">Their largest radius.</param>
/// <param name="FadeFrom">Where (as a fraction of the shape's height, from its top) they have no size.</param>
/// <param name="FadeTo">Where they reach <paramref name="Radius"/>. Equal to <paramref name="FadeFrom"/> for dots of one
/// size everywhere, which is what a frame repeated up and down needs.</param>
/// <param name="Inset">How far inside the shape's edge they are cut off.</param>
public sealed record DotsLayer(DrawColor Color, float Period, float Radius, float FadeFrom, float FadeTo, float Inset)
    : StyleLayer;

/// <summary>
/// A component made ready to paint: its shape, how it is cut, and its layers bottom first, with every colour already
/// chosen from a theme, a role and a state.
/// </summary>
/// <param name="Kind">The component.</param>
/// <param name="Shape">The shape; radius and chamfer in logical units.</param>
/// <param name="Slicing">How the painted picture is cut.</param>
/// <param name="Layers">The layers, bottom first.</param>
/// <param name="Square">Whether the shape is as wide as it is high (badges).</param>
public sealed record StyleRecipe(
    StyleRecipeKind Kind, StyleShape Shape, StyleSlicing Slicing, IReadOnlyList<StyleLayer> Layers, bool Square = false);

/// <summary>Builds the recipe for each component from a theme, a role and a state.</summary>
/// <remarks>
/// The recipes are code, not data: the style file names a recipe and the theme's numbers decide how it looks, so a
/// screen asks for "a primary button" and never for layers.
/// </remarks>
public static class StyleRecipes
{
    /// <summary>The recipe for one component in one role and state.</summary>
    /// <param name="kind">The component.</param>
    /// <param name="role">Its colour role.</param>
    /// <param name="state">Its state.</param>
    /// <param name="theme">The theme to take numbers and colours from.</param>
    /// <returns>The recipe.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An enum value is not defined.</exception>
    public static StyleRecipe Create(StyleRecipeKind kind, StyleRole role, StyleState state, StyleTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        StyleRoleColors colors = Adjust(theme.Palette[role], state);
        float outline = theme.OutlineWidth;
        bool disabled = state == StyleState.Disabled;
        bool pressed = state == StyleState.Pressed;
        float bevel = theme.Bevel * (pressed || disabled ? 0.5f : state == StyleState.Selected ? 1.3f : 1);
        float gloss = theme.Gloss * (pressed || disabled ? 0.5f : 1);
        DrawColor outlineColor = disabled ? Mix(theme.Outline, Grey, 0.35f) : theme.Outline;
        DrawColor white = new(1, 1, 1, 1);
        var layers = new List<StyleLayer>();

        void Shadow(float strength = 1)
        {
            StyleShadow s = theme.Shadow;
            float offset = pressed ? 1f / 3 : 1;
            layers.Add(new ShadowLayer(s.OffsetX * offset, s.OffsetY * offset, s.Softness,
                new DrawColor(0, 0, 0, s.Opacity * strength * (disabled ? 0.5f : 1))));
        }

        void Dots(float from, float to, float strength = 1, bool light = false)
        {
            if (!disabled && theme.Halftone.Strength > 0)
            {
                DrawColor tone = light ? colors.Light : colors.Dark;
                layers.Add(new DotsLayer(tone with { A = theme.Halftone.Strength * strength },
                    theme.Halftone.Period, theme.Halftone.DotRadius, from, to, outline));
            }
        }

        void Rim(float until) => layers.Add(new RimLayer(white with { A = Math.Clamp(bevel, 0, 1) }, 1.25f, outline, until));

        switch (kind)
        {
            case StyleRecipeKind.Button:
                Shadow();
                layers.Add(new FillLayer(outlineColor, 0));
                layers.Add(pressed
                    ? new GradientLayer(colors.Base, colors.Dark, outline)
                    : new GradientLayer(colors.Light, colors.Base, outline));
                Rim(0.55f);
                layers.Add(new GlossLayer(white with { A = gloss }, 0.3f, outline + 1.5f, 0.36f, outline));
                Dots(0.4f, 1);
                return new StyleRecipe(kind, new StyleShape(StyleShapeKind.Pill), StyleSlicing.Horizontal, layers);

            case StyleRecipeKind.Panel:
                Shadow();
                layers.Add(new FillLayer(outlineColor, 0));
                // A lighter band at the top that settles into the body colour within the corner, so the middle of
                // the panel is one colour and repeats cleanly.
                layers.Add(new GradientLayer(colors.Light, colors.Base, outline, outline, theme.CornerRadius + outline));
                Rim(2); // all the way round: the light inner border
                Dots(0, 0, 0.6f, light: true); // light dots read better on a dark body
                return new StyleRecipe(kind, new StyleShape(StyleShapeKind.RoundedBox, theme.CornerRadius),
                    StyleSlicing.Both, layers);

            case StyleRecipeKind.Tab:
                Shadow(0.7f);
                layers.Add(new FillLayer(outlineColor, 0));
                layers.Add(state == StyleState.Selected
                    ? new GradientLayer(colors.Light, colors.Base, outline)
                    : new GradientLayer(colors.Base, colors.Dark, outline));
                Rim(0.5f);
                Dots(0.5f, 1, 0.8f);
                return new StyleRecipe(kind, new StyleShape(StyleShapeKind.ChamferedBox, Chamfer: theme.Chamfer),
                    StyleSlicing.Horizontal, layers);

            case StyleRecipeKind.RoundBadge:
            case StyleRecipeKind.DiamondBadge:
                Shadow();
                layers.Add(new FillLayer(outlineColor, 0));
                layers.Add(new GradientLayer(colors.Light, colors.Base, outline));
                Rim(0.6f);
                layers.Add(new GlossLayer(white with { A = gloss * 1.2f }, 0.22f, outline + 1, 0.34f, outline));
                StyleShape shape = kind == StyleRecipeKind.RoundBadge
                    ? new StyleShape(StyleShapeKind.Circle)
                    : new StyleShape(StyleShapeKind.Diamond, Radius: 1.5f);
                return new StyleRecipe(kind, shape, StyleSlicing.Whole, layers, Square: true);

            case StyleRecipeKind.Ribbon:
                Shadow();
                layers.Add(new FillLayer(outlineColor, 0));
                layers.Add(new GradientLayer(colors.Light, colors.Base, outline));
                Rim(0.5f);
                Dots(0.45f, 1);
                // A chamfer of half the height makes pointed ends; Chamfer is clamped to that.
                return new StyleRecipe(kind, new StyleShape(StyleShapeKind.ChamferedBox, Radius: 1, Chamfer: 1000),
                    StyleSlicing.Horizontal, layers);

            case StyleRecipeKind.BarBody:
                Shadow(0.8f);
                layers.Add(new FillLayer(outlineColor, 0));
                layers.Add(new GradientLayer(colors.Light, colors.Base, outline));
                Rim(0.5f);
                layers.Add(new GlossLayer(white with { A = gloss }, 0.15f, outline + 1, 0.32f, outline));
                return new StyleRecipe(kind, new StyleShape(StyleShapeKind.SlantedBox, Radius: 1,
                    SlantDegrees: theme.SlantDegrees), StyleSlicing.Horizontal, layers);

            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown recipe.");
        }
    }

    private static readonly DrawColor Grey = new(0.55f, 0.56f, 0.6f);

    private static StyleRoleColors Adjust(StyleRoleColors colors, StyleState state) => state switch
    {
        StyleState.Normal or StyleState.Pressed or StyleState.Selected => colors,
        StyleState.Disabled => new StyleRoleColors(
            Mix(colors.Light, Grey, 0.75f), Mix(colors.Base, Grey, 0.75f), Mix(colors.Dark, Grey, 0.75f)),
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown state."),
    };

    private static DrawColor Mix(DrawColor a, DrawColor b, float t) => PaintLayers.Lerp(a, b, t);
}
