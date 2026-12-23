namespace ScratchGround.Kit;

/// <summary>
/// A scroll area's thumb in the theme's colours: drawn over the viewport while there is something to scroll, wider
/// while the pointer is over it or drags it, and dragged with the mouse.
/// </summary>
/// <remarks>
/// <para>Describe the thumb with <see cref="Describe"/> right after the scroll area's content (it floats over the
/// viewport, so the content keeps its width), and pass input to <see cref="Update"/> before the scene's own pointer
/// handling. The Library, the Designer and Passenger Scratch each drew and dragged this thumb themselves.</para>
/// </remarks>
public sealed class KitScrollbar
{
    /// <summary>The thumb's width at rest, in DIPs.</summary>
    public const float Width = 6;

    /// <summary>The thumb's width while hovered or dragged, in DIPs.</summary>
    public const float WideWidth = 10;

    private const float Inset = 2;
    private const float MinimumLength = 24;
    private readonly ScrollArea area;
    private readonly string action;
    private bool hovered;

    /// <summary>Creates a thumb for a scroll area.</summary>
    /// <param name="area">The scroll area it shows and moves.</param>
    /// <param name="id">A name for the thumb, unique in the scene; its element is "kit-thumb-" and the name.</param>
    public KitScrollbar(ScrollArea area, string id)
    {
        this.area = area ?? throw new ArgumentNullException(nameof(area));
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        action = "kit-thumb:" + id;
        ElementId = "kit-thumb-" + id;
    }

    /// <summary>The id of the thumb's element.</summary>
    public string ElementId { get; }

    /// <summary>True while the pointer is over the thumb or drags it.</summary>
    public bool IsActive => hovered || area.IsDraggingThumb;

    /// <summary>Describes the thumb over the viewport, from the frame presented last; nothing when there is nothing
    /// to scroll yet.</summary>
    /// <param name="ui">The builder to describe into, after the scroll area.</param>
    /// <param name="theme">The theme to draw it in.</param>
    /// <param name="frame">The frame presented last, which holds the viewport's bounds; null before the first.</param>
    public void Describe(UiBuilder ui, KitTheme theme, ElementFrame? frame)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(theme);
        if (frame is null || area.ThumbBounds(frame, IsActive ? WideWidth : Width, Inset, MinimumLength) is not { } thumb)
        {
            return;
        }

        DrawColor color = IsActive ? theme.ScrollThumb with { A = MathF.Min(1, theme.ScrollThumb.A + 0.25f) } : theme.ScrollThumb;
        float radius = MathF.Min(thumb.Width, thumb.Height) / 2;
        using (ui.OpenElement(ElementId, new ElementOptions
               {
                   Layout = new ElementLayout
                   {
                       Width = ElementSize.Fixed(thumb.Width),
                       Height = ElementSize.Fixed(thumb.Height),
                   },
                   Background = new ElementBackground(color, radius),
                   Interaction = new ElementInteraction(action, radius),
                   Floating = new ElementFloating(FloatingAttach.Root, OffsetX: thumb.X, OffsetY: thumb.Y, ZIndex: 50),
               }))
        {
        }
    }

    /// <summary>Hovers and drags the thumb. Returns true when the event was the thumb's (the scene should describe
    /// again and handle it no further), or when the hover changed.</summary>
    public bool Update(in UiInputEvent input)
    {
        bool vertical = area.Axis == ScrollAxis.Vertical;
        float along = vertical ? input.Y : input.X;
        switch (input.Kind)
        {
            case UiInputKind.PointerDown when input.PointerKind != UiPointerKind.Touch && KitPointer.ActionAt(input) == action:
                area.BeginThumbDrag(along);
                return true;
            case UiInputKind.PointerMoved when area.IsDraggingThumb:
                if (Track(input.PresentedFrame) is { } track)
                {
                    area.DragThumbTo(along, track, MinimumLength);
                }

                return true;
            case UiInputKind.PointerMoved:
                bool over = KitPointer.ActionAt(input) == action;
                if (over == hovered)
                {
                    return false;
                }

                hovered = over;
                return true;
            case UiInputKind.PointerUp or UiInputKind.PointerCaptureLost when area.IsDraggingThumb:
                area.EndThumbDrag();
                return true;
            case UiInputKind.PointerLeft or UiInputKind.FocusLost:
                bool was = hovered;
                hovered = false;
                return was;
            default:
                return false;
        }
    }

    private float? Track(ElementFrame? frame)
    {
        if (frame?.FindElement(area.Viewport) is not { } viewport)
        {
            return null;
        }

        return (area.Axis == ScrollAxis.Vertical ? viewport.Bounds.Height : viewport.Bounds.Width) - 2 * Inset;
    }
}
