namespace ScratchGround.Kit;

/// <summary>Marks an element as the place for an icon. <see cref="KitAspectRenderer"/> draws it inside the
/// element's padding, after its background and before its text and children.</summary>
/// <param name="Icon">The icon.</param>
/// <param name="Color">The stroke colour, usually <see cref="KitTheme.Foreground"/> or <see cref="KitTheme.Muted"/>.</param>
public sealed record KitIconAspect(KitIconShape Icon, DrawColor Color) : IElementPaintAspect;

/// <summary>A hover or press layer over a control, with the control's own corner radius. The Kit's buttons add it
/// from <see cref="KitPointer.LayerFor"/>; <see cref="KitAspectRenderer"/> draws it over the control and its
/// children.</summary>
/// <param name="Color">The layer, usually <see cref="KitTheme.Hover"/> or <see cref="KitTheme.Press"/>.</param>
public sealed record KitLayerAspect(DrawColor Color) : IElementPaintAspect;

/// <summary>A spinning arc for work in progress, drawn by <see cref="KitAspectRenderer"/> inside the element.</summary>
/// <param name="Track">The full circle behind the arc.</param>
/// <param name="Arc">The quarter circle that turns.</param>
/// <param name="Turn">How far round the arc is, from 0 to 1. Work it out from the clock, such as
/// <see cref="KitLoader.TurnAt"/>, and describe again each frame while it shows.</param>
/// <param name="StrokeWidth">The stroke width in DIPs.</param>
public sealed record KitSpinnerAspect(DrawColor Track, DrawColor Arc, float Turn, float StrokeWidth = 3) : IElementPaintAspect;

/// <summary>
/// An animated, draggable pill indicator painted in the underlay of a <see cref="KitNavBar"/> behind its tab items.
/// Positions are expressed in DIPs relative to the bar's top-left corner (or as normalized fractions when
/// <paramref name="Normalized"/> is true).
/// </summary>
public sealed record KitNavBarThumbAspect(
    float X,
    float Y,
    float Width,
    float Height,
    float Radius,
    DrawColor Fill,
    DrawColor TopEdge,
    DrawColor BottomEdge,
    DrawColor ShadowColor,
    float ShadowBlur = 5f,
    float ShadowOffsetY = 1.5f,
    bool Normalized = false) : IElementPaintAspect;

/// <summary>
/// The aspect renderer for the Kit's paint aspects. Give it to the host
/// (<c>WindowsUiHostOptions.AspectRenderer</c> or <c>BrowserUiHostOptions.AspectRenderer</c>) and elements with a
/// <see cref="KitIconAspect"/> draw their icon, <see cref="KitSpinnerAspect"/> a spinner and
/// <see cref="KitLayerAspect"/> a hover or press layer.
/// </summary>
/// <remarks>
/// An app with aspects of its own derives from this class and calls the base methods, or calls
/// <see cref="IconCommands"/> from its own renderer.
/// </remarks>
public class KitAspectRenderer : ElementAspectRenderer
{
    /// <summary>The built-in underlay, then the element's icons.</summary>
    public override IReadOnlyList<DrawCommand> CreateUnderlayCommands(ArrangedElement element)
    {
        IReadOnlyList<DrawCommand> underlay = base.CreateUnderlayCommands(element);
        IReadOnlyList<DrawCommand> icons = IconCommands(element);
        if (icons.Count == 0)
        {
            return underlay;
        }

        if (underlay.Count == 0)
        {
            return icons;
        }

        return [.. underlay, .. icons];
    }

    /// <summary>The built-in overlay, then the element's hover or press layer.</summary>
    public override IReadOnlyList<DrawCommand> CreateOverlayCommands(ArrangedElement element)
    {
        IReadOnlyList<DrawCommand> overlay = base.CreateOverlayCommands(element);
        IReadOnlyList<DrawCommand> layers = LayerCommands(element);
        if (layers.Count == 0)
        {
            return overlay;
        }

        return overlay.Count == 0 ? layers : [.. overlay, .. layers];
    }

    /// <summary>The commands for every <see cref="KitLayerAspect"/> on an element, over its whole bounds with the
    /// radius of its interaction (or else its background); an empty list when it has none.</summary>
    public static IReadOnlyList<DrawCommand> LayerCommands(ArrangedElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        IReadOnlyList<IElementPaintAspect> aspects = element.Options.PaintAspects;
        List<DrawCommand>? commands = null;
        foreach (IElementPaintAspect aspect in aspects)
        {
            if (aspect is KitLayerAspect layer)
            {
                float radius = element.Options.Interaction?.Radius ?? element.Options.Background?.Radius ?? 0;
                (commands ??= []).Add(new RoundedRectangleCommand(element.Bounds, radius, layer.Color));
            }
        }

        return commands is null ? Array.Empty<DrawCommand>() : commands.ToArray();
    }

    /// <summary>The commands for every <see cref="KitIconAspect"/> and <see cref="KitSpinnerAspect"/> on an
    /// element, inside its padding; an empty list when it has none.</summary>
    public static IReadOnlyList<DrawCommand> IconCommands(ArrangedElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        IReadOnlyList<IElementPaintAspect> aspects = element.Options.PaintAspects;
        if (aspects.Count == 0)
        {
            return Array.Empty<DrawCommand>();
        }

        ElementPadding padding = element.Options.Layout.EffectivePadding;
        DrawRect bounds = element.Bounds;
        var slot = new DrawRect(bounds.X + padding.Left, bounds.Y + padding.Top,
            MathF.Max(0, bounds.Width - (padding.Left + padding.Right)),
            MathF.Max(0, bounds.Height - (padding.Top + padding.Bottom)));
        List<DrawCommand>? commands = null;
        foreach (IElementPaintAspect aspect in aspects)
        {
            if (aspect is KitNavBarThumbAspect thumb)
            {
                float tx = thumb.Normalized ? bounds.X + padding.Left + thumb.X * slot.Width : bounds.X + thumb.X;
                float ty = thumb.Normalized ? bounds.Y + padding.Top : bounds.Y + thumb.Y;
                float tw = thumb.Normalized ? thumb.Width * slot.Width : thumb.Width;
                float th = thumb.Normalized ? slot.Height : thumb.Height;
                if (tw > 1f && th > 1f)
                {
                    var rect = new DrawRect(tx, ty, tw, th);
                    CornerRadii corners = CornerRadii.All(thumb.Radius);
                    var list = commands ??= [];
                    if (thumb.ShadowColor.A > 0)
                    {
                        list.Add(new BoxShadowCommand(rect, corners, 0, thumb.ShadowOffsetY, thumb.ShadowBlur, 0, thumb.ShadowColor));
                    }

                    list.Add(new RoundedRectangleCommand(rect, thumb.Radius, thumb.Fill));
                    if (thumb.TopEdge.A > 0 && thumb.BottomEdge.A > 0)
                    {
                        list.Add(new GradientBorderCommand(rect, corners, 1f, DrawBrush.Vertical(thumb.TopEdge, thumb.BottomEdge)));
                    }
                    else if (thumb.BottomEdge.A > 0)
                    {
                        list.Add(new RoundedBorderCommand(rect, thumb.Radius, 1f, thumb.BottomEdge));
                    }
                }
            }
            else if (aspect is KitIconAspect icon)
            {
                IReadOnlyList<DrawCommand> drawn = icon.Icon.Draw(slot, icon.Color);
                if (drawn.Count > 0)
                {
                    (commands ??= []).AddRange(drawn);
                }
            }
            else if (aspect is KitSpinnerAspect spinner && Spinner(slot, spinner) is { } drawn)
            {
                (commands ??= []).AddRange(drawn);
            }
        }

        return commands is null ? Array.Empty<DrawCommand>() : commands.ToArray();
    }

    private static DrawCommand[]? Spinner(DrawRect slot, KitSpinnerAspect spinner)
    {
        float stroke = spinner.StrokeWidth;
        float radius = MathF.Min(slot.Width, slot.Height) / 2f - stroke;
        if (!float.IsFinite(radius) || radius <= 0 || !float.IsFinite(spinner.Turn) || !float.IsFinite(stroke) || stroke < 0)
        {
            return null;
        }

        float cx = slot.X + slot.Width / 2f;
        float cy = slot.Y + slot.Height / 2f;
        float start = (spinner.Turn - MathF.Floor(spinner.Turn)) * MathF.Tau;
        float end = start + MathF.PI / 2f;
        return
        [
            new EllipseCommand(new DrawRect(cx - radius, cy - radius, radius * 2f, radius * 2f), Stroke: spinner.Track, StrokeWidth: stroke),
            new PathCommand(
            [
                new PathFigure(new DrawPoint(cx + radius * MathF.Cos(start), cy + radius * MathF.Sin(start)),
                    [new ArcToSegment(cx + radius * MathF.Cos(end), cy + radius * MathF.Sin(end), radius, radius)],
                    IsClosed: false),
            ], Stroke: spinner.Arc, StrokeWidth: stroke),
        ];
    }
}
