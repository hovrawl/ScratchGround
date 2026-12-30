namespace ScratchGround.Style;

/// <summary>Four distances in whole pixels, one per side.</summary>
/// <param name="Left">Left.</param>
/// <param name="Top">Top.</param>
/// <param name="Right">Right.</param>
/// <param name="Bottom">Bottom.</param>
public readonly record struct PixelInsets(int Left, int Top, int Right, int Bottom);

/// <summary>Names one frame to paint: a component in a role and state, at a size class.</summary>
/// <param name="Recipe">The component.</param>
/// <param name="Role">Its colour role.</param>
/// <param name="State">Its state.</param>
/// <param name="Size">Its size class (its height; badges are as wide as they are high).</param>
public readonly record struct StyleFrameKey(StyleRecipeKind Recipe, StyleRole Role, StyleState State, StyleSizeClass Size)
{
    /// <summary>A readable id such as <c>button.accentGreen.normal.medium</c>.</summary>
    /// <returns>The id.</returns>
    public override string ToString() =>
        $"{Camel(Recipe.ToString())}.{Camel(Role.ToString())}.{Camel(State.ToString())}.{Camel(Size.ToString())}";

    private static string Camel(string name) => char.ToLowerInvariant(name[0]) + name[1..];
}

/// <summary>
/// A painted frame: the picture, and how to draw it at any size.
/// </summary>
/// <remarks>
/// <para>The picture is bigger than the component by <see cref="Outset"/>, which leaves room for the shadow. When
/// drawn, the element's bounds are grown by the outset (divided by <see cref="Scale"/>) and the picture fills them.</para>
/// <para><see cref="Slices"/> are the nine-slice insets: the corner sizes, in the picture's pixels. Corners are drawn
/// at their own size; with <see cref="TileX"/> the top, middle and bottom pieces between the corners are repeated
/// across at their own width (rather than stretched, which would smear the halftone), and with <see cref="TileY"/>
/// the left, middle and right pieces are repeated down. A piece that is not tiled is stretched.</para>
/// </remarks>
/// <param name="Key">What it is.</param>
/// <param name="Image">The painted picture.</param>
/// <param name="Scale">The pixel density it was painted for (device pixels per logical unit).</param>
/// <param name="Slicing">How it is cut.</param>
/// <param name="Slices">The nine-slice insets, in the picture's pixels; all 0 for <see cref="StyleSlicing.Whole"/>.</param>
/// <param name="Outset">How far the picture reaches past the component's bounds on each side, in the picture's pixels.</param>
/// <param name="ContentPadding">Where content (a label, an icon) belongs inside the component's bounds, in pixels.</param>
/// <param name="TileX">Repeat the middle columns across instead of stretching them.</param>
/// <param name="TileY">Repeat the middle rows down instead of stretching them.</param>
public sealed record PaintedFrame(
    StyleFrameKey Key,
    PixelImage Image,
    float Scale,
    StyleSlicing Slicing,
    PixelInsets Slices,
    PixelInsets Outset,
    PixelInsets ContentPadding,
    bool TileX,
    bool TileY);

/// <summary>Paints recipes into frames: works out the picture's size and slices, then paints each layer.</summary>
public static class StylePainter
{
    /// <summary>The smallest repeated middle, in pixels, before it is rounded up to whole dot periods.</summary>
    private const int MinimumMiddle = 12;

    /// <summary>Paints one frame.</summary>
    /// <param name="key">What to paint.</param>
    /// <param name="theme">The theme.</param>
    /// <param name="scale">The pixel density to paint for: 1 for 100%, 2 for 200%; above 0.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The scale is not above 0, or an enum value is not defined.</exception>
    public static PaintedFrame Paint(StyleFrameKey key, StyleTheme theme, float scale)
    {
        ArgumentNullException.ThrowIfNull(theme);
        if (!(scale > 0) || float.IsInfinity(scale))
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The scale must be above 0.");
        }

        StyleRecipe recipe = StyleRecipes.Create(key.Recipe, key.Role, key.State, theme);
        FrameGeometry g = Measure(recipe, theme, theme.Sizes[key.Size], scale);
        var buffer = new PaintBuffer(g.ImageWidth, g.ImageHeight);
        StyleShape shape = Scaled(recipe.Shape, scale);
        // Most layers ask for the same distances at the same pixels, so measure each once.
        var field = new PixelCentreField(new ShapeField(shape, g.Box.X, g.Box.Y, g.Box.Width, g.Box.Height), buffer.Width, buffer.Height);
        foreach (StyleLayer layer in recipe.Layers)
        {
            PaintLayer(buffer, layer, field, g, scale);
        }

        return new PaintedFrame(key, buffer.ToPixelImage(), scale, recipe.Slicing, g.Slices, g.Outset, g.Content,
            g.TileX, g.TileY);
    }

    /// <summary>The picture's size, the shape's box in it, and its slices, without painting.</summary>
    internal static FrameGeometry Measure(StyleRecipe recipe, StyleTheme theme, float height, float scale)
    {
        float outline = theme.OutlineWidth * scale;
        int boxHeight = Math.Max(4, (int)MathF.Round(height * scale));
        int outset = 1;
        if (recipe.Layers.OfType<ShadowLayer>().FirstOrDefault() is { } shadow)
        {
            float reach = shadow.Softness + MathF.Max(MathF.Abs(shadow.OffsetX), MathF.Abs(shadow.OffsetY));
            outset = (int)MathF.Ceiling(reach * scale) + 1;
        }

        int period = DotPeriod(theme.Halftone.Period, scale);
        int middle = period * (int)MathF.Ceiling(MinimumMiddle / (float)period);
        int edgeRoom = (int)MathF.Ceiling(outline + 2 * scale);
        var o = new PixelInsets(outset, outset, outset, outset);

        if (recipe.Slicing == StyleSlicing.Whole)
        {
            int side = boxHeight + 2 * outset;
            int pad = (int)MathF.Ceiling(boxHeight * 0.22f);
            return new FrameGeometry(side, side, new DrawRect(outset, outset, boxHeight, boxHeight), default, o,
                new PixelInsets(pad, pad, pad, pad), false, false);
        }

        if (recipe.Slicing == StyleSlicing.Both)
        {
            int corner = (int)MathF.Ceiling(recipe.Shape.Radius * scale) + edgeRoom;
            int box = 2 * corner + middle;
            int side = box + 2 * outset;
            int edge = outset + corner;
            int pad = (int)MathF.Ceiling(outline + (recipe.Shape.Radius * 0.5f + 4) * scale);
            return new FrameGeometry(side, side, new DrawRect(outset, outset, box, box),
                new PixelInsets(edge, edge, edge, edge), o, new PixelInsets(pad, pad, pad, pad), true, true);
        }

        // Horizontal: the ends must hold the whole rounded, cut or slanted part of the shape.
        float endWidth = recipe.Shape.Kind switch
        {
            StyleShapeKind.Pill => boxHeight / 2f,
            StyleShapeKind.ChamferedBox => MathF.Min(recipe.Shape.Chamfer * scale, boxHeight / 2f),
            StyleShapeKind.SlantedBox => 2 * MathF.Abs(MathF.Tan(recipe.Shape.SlantDegrees * MathF.PI / 180)) *
                                         boxHeight / 2 + recipe.Shape.Radius * scale,
            _ => recipe.Shape.Radius * scale,
        };
        int end = (int)MathF.Ceiling(endWidth) + edgeRoom;
        int boxWidth = 2 * end + middle;
        int top = outset + boxHeight / 2;
        int imageHeight = boxHeight + 2 * outset;
        int vertical = (int)MathF.Ceiling(outline + 3 * scale);
        int sides = (int)MathF.Ceiling(MathF.Max(endWidth, 6 * scale));
        return new FrameGeometry(boxWidth + 2 * outset, imageHeight,
            new DrawRect(outset, outset, boxWidth, boxHeight),
            new PixelInsets(outset + end, top, outset + end, imageHeight - top - 1), o,
            new PixelInsets(sides, vertical, sides, vertical), true, false);
    }

    /// <summary>The dot pattern's period in whole pixels, so a repeated middle joins up.</summary>
    internal static int DotPeriod(float period, float scale) => Math.Max(2, (int)MathF.Round(period * scale));

    private static void PaintLayer(PaintBuffer buffer, StyleLayer layer, DistanceField field, FrameGeometry g, float k)
    {
        DrawRect box = g.Box;
        switch (layer)
        {
            case ShadowLayer s:
                PaintLayers.Shadow(buffer, field, s.OffsetX * k, s.OffsetY * k, s.Softness * k, s.Color);
                break;
            case FillLayer f:
                PaintLayers.Fill(buffer, field, f.Color, f.Inset * k);
                break;
            case GradientLayer gradient:
                PaintLayers.VerticalGradient(buffer, field, gradient.Top, gradient.Bottom, box.Y + gradient.From * k,
                    gradient.To is { } to ? box.Y + to * k : box.Bottom - gradient.Inset * k, gradient.Inset * k);
                break;
            case RimLayer rim:
                PaintLayers.InnerRim(buffer, field, rim.Width * k, rim.Color,
                    rim.UntilFraction >= 1 ? buffer.Height + 10 : box.Y + box.Height * rim.UntilFraction,
                    box.Height * 0.25f, rim.Inset * k);
                break;
            case GlossLayer gloss:
            {
                float side = box.Height * gloss.SideInset;
                var shape = new ShapeField(new StyleShape(StyleShapeKind.Pill), box.X + side, box.Y + gloss.Top * k,
                    MathF.Max(box.Width - 2 * side, 1), MathF.Max(box.Height * gloss.HeightFraction, 1));
                PaintLayers.Gloss(buffer, shape, field, gloss.Color, gloss.MaskInset * k);
                break;
            }

            case DotsLayer dots:
            {
                // A 45 degree grid with spacing period / sqrt(2) repeats every period pixels across and down. Its
                // origin is the first repeated pixel, so the repeated middle of the frame starts on a whole period.
                int period = DotPeriod(dots.Period, k);
                var grid = new DotGrid(period / MathF.Sqrt(2), dots.Radius * k, 45,
                    box.Y + box.Height * dots.FadeFrom, box.Y + box.Height * dots.FadeTo, g.Slices.Left, g.Slices.Top);
                PaintLayers.Dots(buffer, field, grid, dots.Color, dots.Inset * k);
                break;
            }

            default:
                throw new NotSupportedException($"The painter has no rule for {layer.GetType().Name}.");
        }
    }

    private static StyleShape Scaled(StyleShape shape, float scale) => shape with
    {
        Radius = shape.Radius * scale,
        Chamfer = shape.Chamfer * scale,
    };
}

/// <summary>A shape's distances at every pixel's centre, measured once; anywhere else it asks the shape.</summary>
internal sealed class PixelCentreField : DistanceField
{
    private readonly DistanceField shape;
    private readonly float[] distances;
    private readonly int width, height;

    internal PixelCentreField(DistanceField shape, int width, int height)
    {
        (this.shape, this.width, this.height) = (shape, width, height);
        distances = new float[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                distances[y * width + x] = shape.Distance(x + 0.5f, y + 0.5f);
            }
        }
    }

    /// <inheritdoc/>
    public override float Distance(float x, float y)
    {
        int column = (int)x, row = (int)y;
        return x == column + 0.5f && y == row + 0.5f && (uint)column < (uint)width && (uint)row < (uint)height
            ? distances[row * width + column]
            : shape.Distance(x, y);
    }
}

/// <summary>A frame's measurements in pixels: picture size, shape box, slices, outset and content padding.</summary>
internal readonly record struct FrameGeometry(
    int ImageWidth,
    int ImageHeight,
    DrawRect Box,
    PixelInsets Slices,
    PixelInsets Outset,
    PixelInsets Content,
    bool TileX,
    bool TileY);
