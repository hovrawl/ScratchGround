namespace ScratchGround.Kit;

/// <summary>Marks an element as the place for an icon. <see cref="KitAspectRenderer"/> draws it inside the
/// element's padding, after its background and before its text and children.</summary>
/// <param name="Icon">The icon.</param>
/// <param name="Color">The stroke colour, usually <see cref="KitTheme.Foreground"/> or <see cref="KitTheme.Muted"/>.</param>
public sealed record KitIconAspect(KitIconShape Icon, DrawColor Color) : IElementPaintAspect;

/// <summary>
/// The aspect renderer for the Kit's paint aspects. Give it to the host
/// (<c>WindowsUiHostOptions.AspectRenderer</c> or <c>BrowserUiHostOptions.AspectRenderer</c>) and elements with a
/// <see cref="KitIconAspect"/> draw their icon.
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

    /// <summary>The commands for every <see cref="KitIconAspect"/> on an element, inside its padding; an empty list
    /// when it has none.</summary>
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
            if (aspect is KitIconAspect icon)
            {
                IReadOnlyList<DrawCommand> drawn = icon.Icon.Draw(slot, icon.Color);
                if (drawn.Count > 0)
                {
                    (commands ??= []).AddRange(drawn);
                }
            }
        }

        return commands is null ? Array.Empty<DrawCommand>() : commands.ToArray();
    }
}
