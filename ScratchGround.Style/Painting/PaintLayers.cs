namespace ScratchGround.Style;

/// <summary>How much of a pixel a shape covers, from its signed distance.</summary>
public static class Coverage
{
    /// <summary>How far either side of the edge the softening reaches, in pixels.</summary>
    /// <remarks>
    /// 0.7 either side gives a soft step about one pixel wide: enough to hide the pixel grid, not enough to look
    /// blurry. The step is centred on the edge, so a pixel whose centre lies exactly on it is half covered.
    /// </remarks>
    public const float EdgeSoftness = 0.7f;

    /// <summary>A crisp, antialiased edge: 1 well inside, 0 well outside, a smooth step about a pixel wide between.</summary>
    /// <param name="distance">The signed distance at the pixel's centre.</param>
    /// <returns><c>1 - smoothstep(-0.7, 0.7, distance)</c>.</returns>
    public static float Edge(float distance) => 1 - SmoothStep(-EdgeSoftness, EdgeSoftness, distance);

    /// <summary>A soft edge whose fade reaches <paramref name="softness"/> pixels either side, as for a shadow.</summary>
    /// <param name="distance">The signed distance.</param>
    /// <param name="softness">Half the width of the fade; values below <see cref="EdgeSoftness"/> act as a crisp edge.</param>
    /// <returns>From 1 inside to 0 outside.</returns>
    public static float SoftEdge(float distance, float softness)
    {
        float s = MathF.Max(softness, EdgeSoftness);
        return 1 - SmoothStep(-s, s, distance);
    }

    /// <summary>The band between two distances, as for an outline between the edge (0) and the edge moved in by its width.</summary>
    /// <param name="distance">The signed distance.</param>
    /// <param name="outer">The band's outer side, for example 0.</param>
    /// <param name="inner">The band's inner side, for example -3 for a 3 pixel outline; below <paramref name="outer"/>.</param>
    /// <returns>1 inside the band, 0 outside it, with antialiased sides.</returns>
    public static float Band(float distance, float outer, float inner) =>
        MathF.Max(0, Edge(distance - outer) - Edge(distance - inner));

    /// <summary>Hermite smooth step from 0 at <paramref name="edge0"/> to 1 at <paramref name="edge1"/>.</summary>
    /// <param name="edge0">Where the step starts.</param>
    /// <param name="edge1">Where it ends; above <paramref name="edge0"/>.</param>
    /// <param name="x">The value.</param>
    /// <returns><c>t * t * (3 - 2t)</c> with <c>t</c> clamped to 0 and 1.</returns>
    public static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0, 1);
        return t * t * (3 - 2 * t);
    }
}

/// <summary>The settings of a halftone dot grid.</summary>
/// <param name="Spacing">Distance between dot centres, in pixels; above 0.</param>
/// <param name="MaxRadius">Dot radius where the dots are largest, in pixels.</param>
/// <param name="AngleDegrees">How far the grid is turned; 45 gives the classic print look.</param>
/// <param name="FadeFromY">The row where dots have no size.</param>
/// <param name="FadeToY">The row where dots reach <paramref name="MaxRadius"/>; may be above or below
/// <paramref name="FadeFromY"/>. Equal to it for dots of one size everywhere.</param>
/// <param name="OriginX">A point the grid passes through (a dot centre), in pixels.</param>
/// <param name="OriginY">The same point's y.</param>
public readonly record struct DotGrid(
    float Spacing, float MaxRadius, float AngleDegrees, float FadeFromY, float FadeToY, float OriginX = 0, float OriginY = 0);

/// <summary>
/// The painter's layers. Each is one rule on a <see cref="DistanceField"/>'s number, painted over what is already in
/// a <see cref="PaintBuffer"/>.
/// </summary>
/// <remarks>
/// <para>Paint them bottom first: shadow, outline, body, rim, gloss, dots. A typical button is the shape's field
/// painted as a shadow (moved down and softened), then filled in the outline colour, then filled again moved inwards
/// by the outline width with a gradient, then a thin rim and a gloss on top.</para>
/// <para>"Inset" moves a layer's edge inwards: a layer with an inset of 3 behaves as if the shape were 3 pixels
/// smaller all round, which is how the body sits inside the outline.</para>
/// <para>Every pixel is sampled at its centre (x + 0.5, y + 0.5).</para>
/// </remarks>
public static class PaintLayers
{
    /// <summary>Fills the shape in one colour, with an antialiased edge.</summary>
    /// <param name="buffer">The picture.</param>
    /// <param name="field">The shape.</param>
    /// <param name="color">The colour.</param>
    /// <param name="inset">How far in from the shape's edge the fill stops, in pixels.</param>
    public static void Fill(PaintBuffer buffer, DistanceField field, DrawColor color, float inset = 0)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(field);
        for (int y = 0; y < buffer.Height; y++)
        {
            for (int x = 0; x < buffer.Width; x++)
            {
                buffer.Blend(x, y, color, Coverage.Edge(field.Distance(x + 0.5f, y + 0.5f) + inset));
            }
        }
    }

    /// <summary>An outline: the band between the edge (moved in by <paramref name="inset"/>) and <paramref name="width"/> pixels further in.</summary>
    /// <param name="buffer">The picture.</param>
    /// <param name="field">The shape.</param>
    /// <param name="width">The outline's width, in pixels.</param>
    /// <param name="color">The colour.</param>
    /// <param name="inset">How far in from the shape's edge the outline's outer side is.</param>
    public static void Outline(PaintBuffer buffer, DistanceField field, float width, DrawColor color, float inset = 0)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(field);
        for (int y = 0; y < buffer.Height; y++)
        {
            for (int x = 0; x < buffer.Width; x++)
            {
                float d = field.Distance(x + 0.5f, y + 0.5f);
                buffer.Blend(x, y, color, Coverage.Band(d, -inset, -inset - width));
            }
        }
    }

    /// <summary>Fills the shape with a colour that changes from top to bottom.</summary>
    /// <param name="buffer">The picture.</param>
    /// <param name="field">The shape.</param>
    /// <param name="top">The colour at <paramref name="fromY"/> and above.</param>
    /// <param name="bottom">The colour at <paramref name="toY"/> and below.</param>
    /// <param name="fromY">Where the gradient starts, in pixels from the picture's top.</param>
    /// <param name="toY">Where it ends.</param>
    /// <param name="inset">How far in from the shape's edge the fill stops.</param>
    public static void VerticalGradient(PaintBuffer buffer, DistanceField field, DrawColor top, DrawColor bottom,
        float fromY, float toY, float inset = 0)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(field);
        float span = toY - fromY;
        for (int y = 0; y < buffer.Height; y++)
        {
            float t = span == 0 ? (y + 0.5f >= toY ? 1 : 0) : Math.Clamp((y + 0.5f - fromY) / span, 0, 1);
            DrawColor color = Lerp(top, bottom, t);
            for (int x = 0; x < buffer.Width; x++)
            {
                buffer.Blend(x, y, color, Coverage.Edge(field.Distance(x + 0.5f, y + 0.5f) + inset));
            }
        }
    }

    /// <summary>
    /// An inner rim: a thin light band just inside an edge, on the upper part of the shape only, fading out towards
    /// <paramref name="untilY"/>. It reads as light catching a bevel.
    /// </summary>
    /// <param name="buffer">The picture.</param>
    /// <param name="field">The shape.</param>
    /// <param name="width">The rim's width, in pixels.</param>
    /// <param name="color">The colour (usually white at low alpha).</param>
    /// <param name="untilY">The row the rim has faded out by; above it, it is full strength.</param>
    /// <param name="fadeHeight">Over how many rows above <paramref name="untilY"/> it fades.</param>
    /// <param name="inset">Where the rim's outer side is, in from the shape's edge (usually the outline's width).</param>
    public static void InnerRim(PaintBuffer buffer, DistanceField field, float width, DrawColor color, float untilY,
        float fadeHeight, float inset = 0)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(field);
        float fade = MathF.Max(fadeHeight, 1);
        for (int y = 0; y < buffer.Height; y++)
        {
            float strength = 1 - Coverage.SmoothStep(untilY - fade, untilY, y + 0.5f);
            if (strength <= 0)
            {
                continue;
            }

            for (int x = 0; x < buffer.Width; x++)
            {
                float d = field.Distance(x + 0.5f, y + 0.5f);
                buffer.Blend(x, y, color, strength * Coverage.Band(d, -inset, -inset - width));
            }
        }
    }

    /// <summary>
    /// A gloss: a second, usually smaller shape laid over the top, kept inside the first, at low alpha.
    /// </summary>
    /// <param name="buffer">The picture.</param>
    /// <param name="gloss">The gloss's own shape.</param>
    /// <param name="mask">The shape the gloss must stay inside.</param>
    /// <param name="color">The colour (usually white at about 20%).</param>
    /// <param name="maskInset">How far inside <paramref name="mask"/>'s edge the gloss is cut off.</param>
    public static void Gloss(PaintBuffer buffer, DistanceField gloss, DistanceField mask, DrawColor color,
        float maskInset = 0)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(gloss);
        ArgumentNullException.ThrowIfNull(mask);
        for (int y = 0; y < buffer.Height; y++)
        {
            for (int x = 0; x < buffer.Width; x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                float coverage = Coverage.Edge(gloss.Distance(px, py)) * Coverage.Edge(mask.Distance(px, py) + maskInset);
                buffer.Blend(x, y, color, coverage);
            }
        }
    }

    /// <summary>
    /// Halftone dots: a turned grid of round dots whose size grows from nothing to <see cref="DotGrid.MaxRadius"/>
    /// between two rows, kept inside the shape.
    /// </summary>
    /// <param name="buffer">The picture.</param>
    /// <param name="field">The shape the dots stay inside.</param>
    /// <param name="grid">Spacing, dot size, angle and fade.</param>
    /// <param name="color">The dots' colour.</param>
    /// <param name="inset">How far inside the shape's edge the dots are cut off.</param>
    /// <exception cref="ArgumentOutOfRangeException">The spacing is not above 0.</exception>
    public static void Dots(PaintBuffer buffer, DistanceField field, DotGrid grid, DrawColor color, float inset = 0)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(field);
        if (!(grid.Spacing > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(grid), "The dot spacing must be above 0.");
        }

        float angle = grid.AngleDegrees * MathF.PI / 180;
        float cos = MathF.Cos(angle), sin = MathF.Sin(angle);
        float span = grid.FadeToY - grid.FadeFromY;
        for (int y = 0; y < buffer.Height; y++)
        {
            float py = y + 0.5f;
            float t = span == 0 ? 1 : Math.Clamp((py - grid.FadeFromY) / span, 0, 1);
            float radius = grid.MaxRadius * t;
            if (radius <= 0)
            {
                continue;
            }

            for (int x = 0; x < buffer.Width; x++)
            {
                float px = x + 0.5f;
                float inside = Coverage.Edge(field.Distance(px, py) + inset);
                if (inside <= 0)
                {
                    continue;
                }

                // Turn the point into the grid's frame, then measure to the nearest dot centre in that frame.
                float gx = px - grid.OriginX, gy = py - grid.OriginY;
                float u = gx * cos + gy * sin, v = -gx * sin + gy * cos;
                float cu = u - grid.Spacing * MathF.Round(u / grid.Spacing);
                float cv = v - grid.Spacing * MathF.Round(v / grid.Spacing);
                float dot = MathF.Sqrt(cu * cu + cv * cv) - radius;
                buffer.Blend(x, y, color, inside * Coverage.Edge(dot));
            }
        }
    }

    /// <summary>A soft shadow: the shape moved by an offset and faded over a wider band than a crisp edge.</summary>
    /// <param name="buffer">The picture; leave room around the shape for the shadow to fall into.</param>
    /// <param name="field">The shape casting the shadow.</param>
    /// <param name="offsetX">How far right the shadow falls, in pixels.</param>
    /// <param name="offsetY">How far down it falls.</param>
    /// <param name="softness">How far either side of the moved edge the fade reaches, in pixels.</param>
    /// <param name="color">The colour (usually black at about 35%).</param>
    public static void Shadow(PaintBuffer buffer, DistanceField field, float offsetX, float offsetY, float softness,
        DrawColor color)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(field);
        for (int y = 0; y < buffer.Height; y++)
        {
            for (int x = 0; x < buffer.Width; x++)
            {
                float d = field.Distance(x + 0.5f - offsetX, y + 0.5f - offsetY);
                buffer.Blend(x, y, color, Coverage.SoftEdge(d, softness));
            }
        }
    }

    /// <summary>Mixes two colours, straight (not premultiplied), from <paramref name="a"/> at 0 to <paramref name="b"/> at 1.</summary>
    /// <param name="a">The first colour.</param>
    /// <param name="b">The second colour.</param>
    /// <param name="t">How far from the first to the second.</param>
    /// <returns>The mixed colour.</returns>
    public static DrawColor Lerp(DrawColor a, DrawColor b, float t) => new(
        a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t, a.A + (b.A - a.A) * t);
}
