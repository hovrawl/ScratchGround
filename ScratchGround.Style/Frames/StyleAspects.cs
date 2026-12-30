namespace ScratchGround.Style;

/// <summary>Shapes drawn as real geometry (paths) rather than baked pictures, because their shape changes with their size.</summary>
public enum StylePathShape
{
    /// <summary>A band leaning by a slant, as for a header across a panel.</summary>
    SlantedBand,
    /// <summary>A rounded box with a tail at the bottom.</summary>
    SpeechBubble,
    /// <summary>A diamond filling the bounds.</summary>
    Diamond,
}

/// <summary>Builds the outlines of <see cref="StylePathShape"/>s as path figures inside a rectangle.</summary>
public static class StylePaths
{
    /// <summary>How far along a quarter circle's tangents a cubic Bezier's controls sit to draw it closely.</summary>
    private const float Kappa = 0.5522848f;

    /// <summary>A parallelogram filling <paramref name="bounds"/>: its top edge starts in from the left, its bottom
    /// edge stops short of the right, by the slant over the height.</summary>
    /// <param name="bounds">The rectangle.</param>
    /// <param name="slantDegrees">The lean from upright; positive leans the top right.</param>
    /// <returns>One closed figure.</returns>
    public static PathFigure SlantedBand(DrawRect bounds, float slantDegrees)
    {
        float skew = Math.Clamp(MathF.Tan(slantDegrees * MathF.PI / 180) * bounds.Height, -bounds.Width / 2, bounds.Width / 2);
        float a = MathF.Max(skew, 0), b = MathF.Max(-skew, 0);
        return new PathFigure(new DrawPoint(bounds.X + a, bounds.Y),
        [
            new LineToSegment(bounds.Right - b, bounds.Y),
            new LineToSegment(bounds.Right - a, bounds.Bottom),
            new LineToSegment(bounds.X + b, bounds.Bottom),
        ]);
    }

    /// <summary>A diamond touching the middle of each side of <paramref name="bounds"/>.</summary>
    /// <param name="bounds">The rectangle.</param>
    /// <returns>One closed figure.</returns>
    public static PathFigure Diamond(DrawRect bounds)
    {
        float cx = bounds.X + bounds.Width / 2, cy = bounds.Y + bounds.Height / 2;
        return new PathFigure(new DrawPoint(cx, bounds.Y),
        [
            new LineToSegment(bounds.Right, cy),
            new LineToSegment(cx, bounds.Bottom),
            new LineToSegment(bounds.X, cy),
        ]);
    }

    /// <summary>A speech bubble: a rounded box filling the top of <paramref name="bounds"/>, and a tail pointing down
    /// from its bottom edge to the bottom of <paramref name="bounds"/>.</summary>
    /// <param name="bounds">The rectangle, tail included.</param>
    /// <param name="radius">The box's corner radius.</param>
    /// <param name="tailLength">How far the tail reaches below the box.</param>
    /// <param name="tailPosition">Where the tail sits along the bottom edge, from 0 (left) to 1 (right).</param>
    /// <param name="tailWidth">The tail's width where it meets the box.</param>
    /// <returns>One closed figure.</returns>
    public static PathFigure SpeechBubble(DrawRect bounds, float radius, float tailLength, float tailPosition,
        float tailWidth)
    {
        float length = Math.Clamp(tailLength, 0, bounds.Height / 2);
        float top = bounds.Y, left = bounds.X, right = bounds.Right, bottom = bounds.Bottom - length;
        float r = Math.Clamp(radius, 0, MathF.Min(bounds.Width, bottom - top) / 2);
        float k = r * Kappa;
        float halfTail = Math.Clamp(tailWidth / 2, 0, MathF.Max(0, (bounds.Width - 2 * r) / 2));
        float tailX = Math.Clamp(left + bounds.Width * tailPosition, left + r + halfTail, right - r - halfTail);
        return new PathFigure(new DrawPoint(left + r, top),
        [
            new LineToSegment(right - r, top),
            new CubicBezierToSegment(right - r + k, top, right, top + r - k, right, top + r),
            new LineToSegment(right, bottom - r),
            new CubicBezierToSegment(right, bottom - r + k, right - r + k, bottom, right - r, bottom),
            new LineToSegment(tailX + halfTail, bottom),
            new LineToSegment(tailX - halfTail * 0.6f, bounds.Bottom), // the tip leans back a little
            new LineToSegment(tailX - halfTail, bottom),
            new LineToSegment(left + r, bottom),
            new CubicBezierToSegment(left + r - k, bottom, left, bottom - r + k, left, bottom - r),
            new LineToSegment(left, top + r),
            new CubicBezierToSegment(left, top + r - k, left + r - k, top, left + r, top),
        ]);
    }
}

/// <summary>Draws a baked frame behind an element, sized to the element's bounds.</summary>
/// <param name="Frame">The frame, from <see cref="StyleAtlas.TryGetFrame"/> or a <see cref="SlicedFrame"/> you made.</param>
public sealed record StyleFrameAspect(SlicedFrame Frame) : IElementPaintAspect;

/// <summary>
/// A meter: a track frame across the whole element, and a fill frame over the first <paramref name="Fraction"/> of it.
/// </summary>
/// <remarks>
/// The fill is drawn at full width and clipped to the fraction, so its slanted or rounded right end is cut straight
/// (clips are rectangular). Animate the fraction freely; the frames are reused.
/// </remarks>
/// <param name="Track">The empty track's frame.</param>
/// <param name="Fill">The fill's frame.</param>
/// <param name="Fraction">How full, from 0 to 1; clamped.</param>
public sealed record StyleMeterAspect(SlicedFrame Track, SlicedFrame Fill, float Fraction) : IElementPaintAspect;

/// <summary>A path shape with a hard drop shadow, a fill and an outline, drawn inside the element's bounds.</summary>
/// <param name="Shape">Which shape.</param>
/// <param name="Fill">The body colour.</param>
/// <param name="Outline">The outline colour.</param>
/// <param name="OutlineWidth">The outline width; it is kept inside the bounds.</param>
/// <param name="ShadowOffsetX">How far right the shadow copy falls.</param>
/// <param name="ShadowOffsetY">How far down it falls.</param>
/// <param name="ShadowColor">The shadow's colour; fully transparent for none.</param>
/// <param name="SlantDegrees">For a slanted band, its lean.</param>
/// <param name="CornerRadius">For a speech bubble, its corner radius.</param>
/// <param name="TailLength">For a speech bubble, how far the tail reaches below the box.</param>
/// <param name="TailPosition">For a speech bubble, where the tail sits, from 0 (left) to 1 (right).</param>
public sealed record StylePathAspect(
    StylePathShape Shape,
    DrawColor Fill,
    DrawColor Outline,
    float OutlineWidth,
    float ShadowOffsetX,
    float ShadowOffsetY,
    DrawColor ShadowColor,
    float SlantDegrees = 12,
    float CornerRadius = 12,
    float TailLength = 12,
    float TailPosition = 0.25f) : IElementPaintAspect
{
    /// <summary>A path aspect coloured from a theme: the role's body colour, the theme's outline and shadow.</summary>
    /// <param name="shape">Which shape.</param>
    /// <param name="theme">The theme.</param>
    /// <param name="role">The colour role.</param>
    /// <returns>The aspect.</returns>
    public static StylePathAspect FromTheme(StylePathShape shape, StyleTheme theme, StyleRole role)
    {
        ArgumentNullException.ThrowIfNull(theme);
        StyleRoleColors colors = theme.Palette[role];
        return new StylePathAspect(shape, colors.Base, theme.Outline, theme.OutlineWidth, theme.Shadow.OffsetX,
            theme.Shadow.OffsetY, new DrawColor(0, 0, 0, theme.Shadow.Opacity), theme.SlantDegrees,
            theme.CornerRadius, 12, 0.25f);
    }

    /// <summary>The commands for an element at <paramref name="bounds"/>: shadow copy, then fill and outline.</summary>
    /// <param name="bounds">The element's bounds.</param>
    /// <returns>The commands; empty for empty bounds.</returns>
    public IReadOnlyList<DrawCommand> Commands(DrawRect bounds)
    {
        if (!(bounds.Width > 0) || !(bounds.Height > 0))
        {
            return [];
        }

        // Keep the stroke (centred on the path) inside the bounds, and leave room for the shadow.
        float half = MathF.Max(OutlineWidth, 0) / 2;
        var inner = new DrawRect(bounds.X + half, bounds.Y + half,
            MathF.Max(bounds.Width - 2 * half - MathF.Abs(ShadowOffsetX), 1),
            MathF.Max(bounds.Height - 2 * half - MathF.Abs(ShadowOffsetY), 1));
        PathFigure body = Figure(inner);
        var commands = new List<DrawCommand>(2);
        if (ShadowColor.A > 0)
        {
            commands.Add(new PathCommand([Figure(inner with { X = inner.X + ShadowOffsetX, Y = inner.Y + ShadowOffsetY })],
                ShadowColor, ShadowColor, OutlineWidth > 0 ? OutlineWidth : 0));
        }

        commands.Add(new PathCommand([body], Fill, OutlineWidth > 0 ? Outline : null, MathF.Max(OutlineWidth, 0)));
        return commands;
    }

    private PathFigure Figure(DrawRect rect) => Shape switch
    {
        StylePathShape.SlantedBand => StylePaths.SlantedBand(rect, SlantDegrees),
        StylePathShape.Diamond => StylePaths.Diamond(rect),
        StylePathShape.SpeechBubble => StylePaths.SpeechBubble(rect, CornerRadius, TailLength, TailPosition, TailLength * 1.2f),
        _ => throw new ArgumentOutOfRangeException(nameof(Shape), Shape, "Unknown path shape."),
    };
}

/// <summary>
/// Draws the style aspects: <see cref="StyleFrameAspect"/>, <see cref="StyleMeterAspect"/> and
/// <see cref="StylePathAspect"/> behind elements, and <see cref="StyleTextAspect"/> where their text goes. Give it to the host as the options' <c>AspectRenderer</c>, or to a
/// <see cref="UiLayout"/>.
/// </summary>
/// <remarks>
/// Frame, meter and path aspects are drawn after the element's own background and before its image, text and children,
/// in the order they are listed; text aspects are drawn with the element's text, inside its padding. Subclass it to add
/// aspects of your own, and call <c>base</c>, or give it a renderer you have, such as the Kit's, whose drawing it adds to.
/// </remarks>
/// <param name="others">What draws everything else; null draws the built-in aspects.</param>
public class StyleAspectRenderer(ElementAspectRenderer? others) : ElementAspectRenderer
{
    /// <summary>Draws the style aspects and the built-in ones.</summary>
    public StyleAspectRenderer()
        : this(null)
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<DrawCommand> CreateUnderlayCommands(ArrangedElement element) =>
        others?.CreateUnderlayCommands(element) ?? base.CreateUnderlayCommands(element);

    /// <inheritdoc/>
    public override IReadOnlyList<DrawCommand> CreateBorderCommands(ArrangedElement element) =>
        others?.CreateBorderCommands(element) ?? base.CreateBorderCommands(element);

    /// <inheritdoc/>
    public override IReadOnlyList<DrawCommand> CreateOverlayCommands(ArrangedElement element) =>
        others?.CreateOverlayCommands(element) ?? base.CreateOverlayCommands(element);

    /// <inheritdoc/>
    public override IReadOnlyList<DrawCommand> CreateBackgroundCommands(ArrangedElement element)
    {
        IReadOnlyList<DrawCommand> builtIn = others?.CreateBackgroundCommands(element) ?? base.CreateBackgroundCommands(element);
        if (element.Options.PaintAspects.Count == 0)
        {
            return builtIn;
        }

        List<DrawCommand>? commands = null;
        foreach (IElementPaintAspect aspect in element.Options.PaintAspects)
        {
            IReadOnlyList<DrawCommand> added = aspect switch
            {
                StyleFrameAspect frame => frame.Frame.Commands(element.Bounds),
                StyleMeterAspect meter => MeterCommands(meter, element.Bounds),
                StylePathAspect path => path.Commands(element.Bounds),
                StylePieceAspect piece => piece.Pieces.Frame(piece.Name, element.Bounds.Width, element.Bounds.Height, piece.PixelScale)
                    ?.Commands(element.Bounds) ?? [],
                _ => [],
            };
            if (added.Count > 0)
            {
                commands ??= [.. builtIn];
                commands.AddRange(added);
            }
        }

        return commands ?? builtIn;
    }

    /// <inheritdoc/>
    public override IReadOnlyList<DrawCommand> CreateTextCommands(ArrangedElement element)
    {
        IReadOnlyList<DrawCommand> builtIn = others?.CreateTextCommands(element) ?? base.CreateTextCommands(element);
        List<DrawCommand>? commands = null;
        foreach (IElementPaintAspect aspect in element.Options.PaintAspects)
        {
            if (aspect is StyleTextAspect text)
            {
                ElementPadding padding = element.Options.Layout.EffectivePadding;
                DrawRect b = element.Bounds;
                var inner = new DrawRect(b.X + padding.Left, b.Y + padding.Top,
                    MathF.Max(0, b.Width - padding.Left - padding.Right), MathF.Max(0, b.Height - padding.Top - padding.Bottom));
                commands ??= [.. builtIn];
                commands.AddRange(StyleText.Commands(text.Set, text.Text, inner, text.Align));
            }
        }

        return commands ?? builtIn;
    }

    private static IReadOnlyList<DrawCommand> MeterCommands(StyleMeterAspect meter, DrawRect bounds)
    {
        var commands = new List<DrawCommand>(meter.Track.Commands(bounds));
        float fraction = Math.Clamp(float.IsFinite(meter.Fraction) ? meter.Fraction : 0, 0, 1);
        if (fraction > 0)
        {
            float outsetLeft = meter.Fill.Outset.Left / meter.Fill.Scale;
            float outsetY = (meter.Fill.Outset.Top + meter.Fill.Outset.Bottom) / meter.Fill.Scale;
            commands.Add(new PushClipCommand(new DrawRect(bounds.X - outsetLeft, bounds.Y - meter.Fill.Outset.Top / meter.Fill.Scale,
                outsetLeft + bounds.Width * fraction, bounds.Height + outsetY)));
            commands.AddRange(meter.Fill.Commands(bounds));
            commands.Add(new PopClipCommand());
        }

        return commands;
    }
}
