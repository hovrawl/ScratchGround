namespace ScratchGround;

/// <summary>Converts individual element aspects into renderer-neutral drawing commands.</summary>
/// <remarks>
/// <para>
/// Subclass it to draw your own <see cref="IElementPaintAspect"/> data or to change how built-in aspects look, and
/// pass it to the <see cref="UiLayout"/> constructor. Each method is called once per element on every
/// layout pass, in paint order: background, underlay, text, then (after the element's children) border and overlay.
/// Call the base method to keep the built-in drawing.
/// </para>
/// <para>
/// A null list or a null command throws <see cref="ArgumentNullException"/> during layout. Keep any
/// <see cref="PushClipCommand"/> paired with a <see cref="PopClipCommand"/> in the same returned list, or drawing
/// throws. See <see cref="DrawCommand"/> for the values each command accepts.
/// </para>
/// </remarks>
public class ElementAspectRenderer
{
    /// <summary>Creates commands painted before an element's text and children.</summary>
    /// <remarks>By default, a <see cref="RoundedRectangleCommand"/> for <see cref="ElementOptions.Background"/>.</remarks>
    /// <param name="element">The arranged element, with its bounds in logical units (DIPs) and its options.</param>
    /// <returns>The commands to draw, in order; an empty list for none. Never null, and no null items.</returns>
    public virtual IReadOnlyList<DrawCommand> CreateBackgroundCommands(ArrangedElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        SurfaceAspect? surface = FindSurfaceAspect(element.Options.PaintAspects);
        ElementShadow? shadow = element.Options.Shadow;
        ElementBackground? background = element.Options.Background;
        if (surface is null && shadow is null && background is null)
        {
            return Array.Empty<DrawCommand>();
        }

        DrawCommand? bgCommand = background is { } bg ? CreateBackgroundCommand(element.Bounds, bg) : null;
        DrawCommand? shadowCommand = null;
        if (shadow is { } sh)
        {
            CornerRadii shadowCorners = sh.Corners ?? background?.EffectiveCorners ?? CornerRadii.Zero;
            shadowCommand = new BoxShadowCommand(element.Bounds, shadowCorners, sh.OffsetX, sh.OffsetY,
                sh.BlurRadius, sh.Spread, sh.Color);
        }

        if (surface is null)
        {
            if (shadowCommand is null)
            {
                return [bgCommand!];
            }

            return bgCommand is null ? [shadowCommand] : [shadowCommand, bgCommand];
        }

        var surfaceCommand = new SurfaceCommand(element.Bounds, surface.Style);
        if (shadowCommand is null && bgCommand is null)
        {
            return [surfaceCommand];
        }

        var list = new List<DrawCommand>(3);
        if (shadowCommand is not null) list.Add(shadowCommand);
        if (bgCommand is not null) list.Add(bgCommand);
        list.Add(surfaceCommand);
        return list;
    }

    private static SurfaceAspect? FindSurfaceAspect(IReadOnlyList<IElementPaintAspect> aspects)
    {
        for (int i = 0; i < aspects.Count; i++)
        {
            if (aspects[i] is SurfaceAspect surface)
            {
                return surface;
            }
        }

        return null;
    }

    internal static DrawCommand CreateBackgroundCommand(DrawRect bounds, ElementBackground background) =>
        background.Brush is { } brush
            ? new LinearGradientRectCommand(bounds, background.EffectiveCorners, brush)
            : background.Corners is { } corners && !corners.IsUniform
                ? new LinearGradientRectCommand(bounds, corners, DrawBrush.Solid(background.Color))
                : new RoundedRectangleCommand(bounds, background.EffectiveCorners.TopLeft, background.Color);

    internal static DrawCommand CreateBorderCommand(DrawRect bounds, ElementBorder border) =>
        border.Brush is { } brush
            ? new GradientBorderCommand(bounds, border.EffectiveCorners, border.Width, brush)
            : border.Corners is { } corners && !corners.IsUniform
                ? new GradientBorderCommand(bounds, corners, border.Width, DrawBrush.Solid(border.Color))
                : new RoundedBorderCommand(bounds, border.EffectiveCorners.TopLeft, border.Width, border.Color);

    /// <summary>Creates commands painted after the background and before text and children.</summary>
    /// <remarks>
    /// By default, a <see cref="SharedTextureCommand"/> for <see cref="ElementOptions.SharedTexture"/>, or else an
    /// <see cref="ImageCommand"/> for <see cref="ElementOptions.Image"/>.
    /// </remarks>
    /// <param name="element">The arranged element, with its bounds in logical units (DIPs) and its options.</param>
    /// <returns>The commands to draw, in order; an empty list for none. Never null, and no null items.</returns>
    public virtual IReadOnlyList<DrawCommand> CreateUnderlayCommands(ArrangedElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.Options.SharedTexture is { } sharedTexture)
        {
            return [new SharedTextureCommand(element.Bounds, sharedTexture.Texture)];
        }

        return element.Options.Image is { } image
            ? [new ImageCommand(element.Bounds, image.Image)]
            : Array.Empty<DrawCommand>();
    }

    /// <summary>Creates commands painted after the background and underlay, and before children.</summary>
    /// <remarks>
    /// By default, a <see cref="TextEditorCommand"/> for <see cref="ElementOptions.EditableText"/>, or else a
    /// <see cref="TextBoxCommand"/> for <see cref="ElementOptions.Text"/>, inset by the element's padding.
    /// </remarks>
    /// <param name="element">The arranged element, with its bounds in logical units (DIPs) and its options.</param>
    /// <returns>The commands to draw, in order; an empty list for none. Never null, and no null items.</returns>
    public virtual IReadOnlyList<DrawCommand> CreateTextCommands(ArrangedElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.Options.EditableText is { } editor)
        {
            return [new TextEditorCommand(element.Bounds, editor)];
        }

        if (element.Options.Text is not { } text)
        {
            return Array.Empty<DrawCommand>();
        }

        ElementPadding padding = element.Options.Layout.EffectivePadding;
        DrawRect bounds = element.Bounds;
        return
        [
            new TextBoxCommand(text.Content, text.Style,
                new(bounds.X + padding.Left, bounds.Y + padding.Top,
                    Math.Max(0, bounds.Width - (padding.Left + padding.Right)),
                    Math.Max(0, bounds.Height - (padding.Top + padding.Bottom))),
                text.Wrap, text.Color, text.CacheBitmap && text.Runs is null, text.Runs)
        ];
    }

    /// <summary>Creates commands painted after an element's children.</summary>
    /// <remarks>
    /// By default, a <see cref="RoundedBorderCommand"/> for <see cref="ElementOptions.Border"/> when its width is above 0.
    /// It is drawn outside the element's own clip, so a clipped element's border is not cut.
    /// </remarks>
    /// <param name="element">The arranged element, with its bounds in logical units (DIPs) and its options.</param>
    /// <returns>The commands to draw, in order; an empty list for none. Never null, and no null items.</returns>
    public virtual IReadOnlyList<DrawCommand> CreateBorderCommands(ArrangedElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.Options.Border is { Width: > 0 } border
            ? [CreateBorderCommand(element.Bounds, border)]
            : Array.Empty<DrawCommand>();
    }

    /// <summary>Creates commands painted after an element's children and built-in border.</summary>
    /// <remarks>Draws nothing by default.</remarks>
    /// <param name="element">The arranged element, with its bounds in logical units (DIPs) and its options.</param>
    /// <returns>The commands to draw, in order; an empty list for none. Never null, and no null items.</returns>
    public virtual IReadOnlyList<DrawCommand> CreateOverlayCommands(ArrangedElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return Array.Empty<DrawCommand>();
    }
}