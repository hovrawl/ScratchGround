namespace ScratchGround.Style;

/// <summary>
/// Converts <see cref="StyleRecipe"/> / <see cref="StyleTheme"/> definitions into live, non-baked procedural
/// <see cref="SurfaceStyle"/>s so styled apps can render responsive storybook surfaces natively without bitmap baking.
/// </summary>
public static class StyleSurfaces
{
    /// <summary>
    /// Creates a live procedural <see cref="SurfaceStyle"/> for one component, role, and state from a
    /// <see cref="StyleTheme"/>.
    /// </summary>
    /// <param name="kind">The component recipe.</param>
    /// <param name="role">Its colour role.</param>
    /// <param name="state">Its interaction state.</param>
    /// <param name="theme">The style theme.</param>
    /// <returns>A live <see cref="SurfaceStyle"/> ready for <see cref="SurfaceAspect"/> or <see cref="SurfaceCommand"/>.</returns>
    public static SurfaceStyle Create(StyleRecipeKind kind, StyleRole role, StyleState state, StyleTheme theme) =>
        FromRecipe(StyleRecipes.Create(kind, role, state, theme));

    /// <summary>
    /// Translates a <see cref="StyleRecipe"/>'s shape and paint layers into a live procedural
    /// <see cref="SurfaceStyle"/>.
    /// </summary>
    /// <param name="recipe">The style recipe.</param>
    /// <returns>A live <see cref="SurfaceStyle"/> matching the recipe's geometry and layers.</returns>
    public static SurfaceStyle FromRecipe(StyleRecipe recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        SurfaceShapeKind shape = recipe.Shape.Kind switch
        {
            StyleShapeKind.Pill or StyleShapeKind.Circle => SurfaceShapeKind.Pill,
            StyleShapeKind.ChamferedBox or StyleShapeKind.Diamond => SurfaceShapeKind.ChamferedBox,
            StyleShapeKind.SlantedBox => SurfaceShapeKind.SlantedBox,
            _ => SurfaceShapeKind.RoundedBox,
        };

        float chamfer = recipe.Shape.Kind == StyleShapeKind.Diamond ? 1000f : recipe.Shape.Chamfer;
        var style = new SurfaceStyle
        {
            Shape = shape,
            Corners = CornerRadii.All(recipe.Shape.Radius),
            Chamfer = chamfer,
            SlantDegrees = recipe.Shape.SlantDegrees,
        };

        foreach (StyleLayer layer in recipe.Layers)
        {
            switch (layer)
            {
                case ShadowLayer sh:
                    style = style with
                    {
                        ShadowOffsetX = sh.OffsetX,
                        ShadowOffsetY = sh.OffsetY,
                        ShadowBlur = sh.Softness,
                        ShadowColor = sh.Color,
                    };
                    break;

                case FillLayer fill when fill.Inset <= 0.001f:
                    // Outer inset-0 fill represents the crisp outer outline shell beneath the body gradient.
                    style = style with { OutlineColor = fill.Color };
                    break;

                case FillLayer innerFill:
                    style = style with
                    {
                        Fill = DrawBrush.Solid(innerFill.Color),
                        OutlineWidth = MathF.Max(style.OutlineWidth, innerFill.Inset),
                    };
                    break;

                case GradientLayer grad:
                    style = style with
                    {
                        Fill = DrawBrush.Vertical(grad.Top, grad.Bottom),
                        OutlineWidth = MathF.Max(style.OutlineWidth, grad.Inset),
                    };
                    break;

                case RimLayer rim:
                    style = style with
                    {
                        RimColor = rim.Color,
                        RimWidth = rim.Width,
                        RimFadeFraction = Math.Clamp(rim.UntilFraction, 0.05f, 1f),
                    };
                    break;

                case GlossLayer gloss:
                    style = style with
                    {
                        GlossColor = gloss.Color,
                        GlossHeightFraction = gloss.HeightFraction,
                        GlossSideInset = gloss.SideInset,
                    };
                    break;

                case DotsLayer dots:
                    style = style with
                    {
                        Pattern = SurfacePatternKind.HalftoneDots,
                        PatternColor = dots.Color,
                        PatternSpacing = dots.Period,
                        PatternRadius = dots.Radius,
                        PatternFadeFrom = dots.FadeFrom,
                        PatternFadeTo = dots.FadeTo,
                    };
                    break;
            }
        }

        return style;
    }
}
