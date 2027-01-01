namespace ScratchGround.Kit;

/// <summary>
/// Ready-to-use live procedural <see cref="SurfaceStyle"/> presets for Crafted Utility cards, soft tactile buttons,
/// and responsive storybook-style painted UI without pre-baked bitmap atlases.
/// </summary>
public static class KitSurfaces
{
    /// <summary>
    /// An elevated Crafted Utility card with a subtle vertical surface gradient, directional top highlight rim,
    /// crisp outline, and soft drop shadow.
    /// </summary>
    /// <param name="theme">The active Kit theme.</param>
    /// <param name="radius">Optional corner radius override; defaults to <see cref="KitTheme.Radius"/>.</param>
    /// <returns>A live procedural <see cref="SurfaceStyle"/>.</returns>
    public static SurfaceStyle CraftedCard(KitTheme theme, float? radius = null)
    {
        ArgumentNullException.ThrowIfNull(theme);
        float r = radius ?? theme.Radius;
        DrawColor top = theme.IsDark
            ? KitColors.Mix(theme.Card, new DrawColor(1, 1, 1, 1), 0.03f)
            : theme.Card;
        DrawColor bottom = theme.IsDark
            ? theme.Card
            : KitColors.Mix(theme.Card, theme.Window, 0.25f);
        return new SurfaceStyle
        {
            Shape = SurfaceShapeKind.RoundedBox,
            Corners = CornerRadii.All(r),
            Fill = DrawBrush.Vertical(top, bottom),
            OutlineColor = theme.SubtleBorder,
            OutlineWidth = 1f,
            RimColor = theme.HighlightEdge,
            RimWidth = 1f,
            RimFadeFraction = 0.35f,
            ShadowOffsetY = 6f,
            ShadowBlur = 16f,
            ShadowColor = theme.IsDark ? new DrawColor(0, 0, 0, 0.38f) : new DrawColor(0.06f, 0.08f, 0.14f, 0.12f),
        };
    }

    /// <summary>
    /// A soft tactile raised button surface with gentle top bevel, vertical shading, and drop shadow that compresses
    /// cleanly when <paramref name="pressed"/> is true.
    /// </summary>
    /// <param name="theme">The active Kit theme.</param>
    /// <param name="accent">When true, uses the theme's accent palette instead of the neutral button palette.</param>
    /// <param name="pressed">When true, pulls the shadow in and deepens the fill.</param>
    /// <returns>A live procedural <see cref="SurfaceStyle"/>.</returns>
    public static SurfaceStyle SoftTactileButton(KitTheme theme, bool accent = false, bool pressed = false)
    {
        ArgumentNullException.ThrowIfNull(theme);
        DrawColor baseCol = accent ? theme.Accent : theme.Button;
        DrawColor top = pressed
            ? KitColors.Mix(baseCol, new DrawColor(0, 0, 0, 1), 0.10f)
            : KitColors.Mix(baseCol, new DrawColor(1, 1, 1, 1), theme.IsDark ? 0.08f : 0.14f);
        DrawColor bottom = pressed
            ? KitColors.Mix(baseCol, new DrawColor(0, 0, 0, 1), 0.18f)
            : KitColors.Mix(baseCol, new DrawColor(0, 0, 0, 1), theme.IsDark ? 0.12f : 0.06f);
        return new SurfaceStyle
        {
            Shape = SurfaceShapeKind.Pill,
            Fill = DrawBrush.Vertical(top, bottom),
            OutlineColor = accent ? KitColors.Mix(baseCol, new DrawColor(0, 0, 0, 1), 0.30f) : theme.ControlBorder,
            OutlineWidth = 1f,
            RimColor = new DrawColor(1, 1, 1, pressed ? 0.10f : (theme.IsDark ? 0.20f : 0.55f)),
            RimWidth = 1.25f,
            RimFadeFraction = 0.5f,
            ShadowOffsetY = pressed ? 1f : 3f,
            ShadowBlur = pressed ? 3f : 8f,
            ShadowColor = theme.IsDark ? new DrawColor(0, 0, 0, 0.32f) : new DrawColor(0.06f, 0.08f, 0.14f, 0.14f),
        };
    }

    /// <summary>
    /// A live, responsive glossy storybook button surface (pill silhouette, crisp dark outline, specular gloss cap,
    /// bottom halftone dots, top bevel rim, and soft shadow) that adapts cleanly to any size without bitmap baking.
    /// </summary>
    /// <param name="light">Upper gradient colour.</param>
    /// <param name="baseColor">Lower gradient colour (or upper colour when pressed).</param>
    /// <param name="outline">Crisp outer outline colour.</param>
    /// <param name="pressed">When true, shifts tones darker, dims gloss, and tightens shadow.</param>
    /// <returns>A live procedural <see cref="SurfaceStyle"/>.</returns>
    public static SurfaceStyle StorybookButton(DrawColor light, DrawColor baseColor, DrawColor outline, bool pressed = false)
    {
        DrawColor dark = KitColors.Mix(baseColor, outline, 0.35f);
        return new SurfaceStyle
        {
            Shape = SurfaceShapeKind.Pill,
            Fill = pressed ? DrawBrush.Vertical(baseColor, dark) : DrawBrush.Vertical(light, baseColor),
            OutlineColor = outline,
            OutlineWidth = 2f,
            RimColor = new DrawColor(1, 1, 1, pressed ? 0.22f : 0.45f),
            RimWidth = 1.25f,
            RimFadeFraction = 0.55f,
            GlossColor = new DrawColor(1, 1, 1, pressed ? 0.18f : 0.36f),
            GlossHeightFraction = 0.36f,
            GlossSideInset = 0.28f,
            Pattern = SurfacePatternKind.HalftoneDots,
            PatternColor = dark with { A = 0.22f },
            PatternSpacing = 8f,
            PatternRadius = 1.6f,
            PatternFadeFrom = 0.4f,
            PatternFadeTo = 1f,
            ShadowOffsetY = pressed ? 1.5f : 4f,
            ShadowBlur = pressed ? 3f : 7f,
            ShadowColor = new DrawColor(0, 0, 0, 0.35f),
        };
    }

    /// <summary>
    /// A live, responsive dotted storybook panel surface (rounded corners, crisp outline, uniform inner bevel rim,
    /// subtle halftone dot pattern, and soft drop shadow) with zero 9-slice bitmap baking.
    /// </summary>
    /// <param name="light">Top gradient highlight colour.</param>
    /// <param name="baseColor">Primary panel body colour.</param>
    /// <param name="outline">Crisp outer outline colour.</param>
    /// <param name="cornerRadius">Panel corner radius in DIPs.</param>
    /// <returns>A live procedural <see cref="SurfaceStyle"/>.</returns>
    public static SurfaceStyle StorybookPanel(DrawColor light, DrawColor baseColor, DrawColor outline, float cornerRadius = 14f) =>
        new()
        {
            Shape = SurfaceShapeKind.RoundedBox,
            Corners = CornerRadii.All(cornerRadius),
            Fill = DrawBrush.Vertical(light, baseColor),
            OutlineColor = outline,
            OutlineWidth = 2.5f,
            RimColor = new DrawColor(1, 1, 1, 0.38f),
            RimWidth = 1.5f,
            RimFadeFraction = 1f,
            Pattern = SurfacePatternKind.HalftoneDots,
            PatternColor = light with { A = 0.16f },
            PatternSpacing = 9f,
            PatternRadius = 1.5f,
            PatternFadeFrom = 0f,
            PatternFadeTo = 0f,
            ShadowOffsetY = 6f,
            ShadowBlur = 12f,
            ShadowColor = new DrawColor(0, 0, 0, 0.38f),
        };
}
