namespace ScratchGround.Kit;

/// <summary>
/// Combines a <see cref="ScrollArea"/> and a <see cref="KitScrollbar"/> into one ergonomic scrollable container so
/// variable-length lists always set <see cref="ElementSize.Shrink"/>, <see cref="ElementOptions.Clip"/> and
/// <see cref="UiRole.ScrollArea"/> automatically.
/// </summary>
public sealed class KitScrollView
{
    private readonly string elementId;
    private readonly bool crossClip;

    /// <summary>Creates a scroll view bound to <paramref name="viewport"/>.</summary>
    /// <param name="id">The viewport element id (also used to name its scrollbar thumb).</param>
    /// <param name="viewport">The viewport's address in the description tree.</param>
    /// <param name="axis">Vertical (default) or horizontal scrolling.</param>
    /// <param name="crossClip">Whether to clip the non-scrolling axis as well.</param>
    public KitScrollView(string id, ElementAddress viewport, ScrollAxis axis = ScrollAxis.Vertical, bool crossClip = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(viewport);
        elementId = id;
        this.crossClip = crossClip;
        Area = new ScrollArea(viewport, axis);
        Scrollbar = new KitScrollbar(Area, id);
    }

    /// <summary>The underlying scroll model and touch/wheel handler.</summary>
    public ScrollArea Area { get; }

    /// <summary>The matching themed scrollbar thumb.</summary>
    public KitScrollbar Scrollbar { get; }

    /// <summary>True while a touch fling animation needs frames.</summary>
    public bool NeedsFrames => Area.IsFlinging;

    /// <summary>Opens the clipped, shrinking scroll container. Dispose the returned scope when done adding children.</summary>
    /// <param name="ui">The builder to describe into.</param>
    /// <param name="padding">Inner padding in whole DIPs.</param>
    /// <param name="gap">Gap between items in whole DIPs.</param>
    /// <param name="background">Optional background fill.</param>
    /// <param name="border">Optional border.</param>
    /// <param name="name">Optional semantic name for the scroll area.</param>
    public UiBuilder.ElementScope Open(
        UiBuilder ui,
        float padding = 0,
        float gap = 4,
        ElementBackground? background = null,
        ElementBorder? border = null,
        string? name = null)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ElementDirection direction = Area.Axis == ScrollAxis.Vertical ? ElementDirection.Column : ElementDirection.Row;
        return ui.OpenElement(elementId, new ElementOptions
        {
            Layout = new ElementLayout(direction, Padding: padding, Gap: gap)
            {
                Width = ElementSize.Grow with { Shrink = true },
                Height = ElementSize.Grow with { Shrink = true },
            },
            Background = background,
            Border = border,
            Clip = Area.Clip(crossClip),
            Semantics = new ElementSemantics(UiRole.ScrollArea, name),
        });
    }

    /// <summary>Describes the floating scrollbar thumb from the previously presented frame.</summary>
    public void DescribeScrollbar(UiBuilder ui, KitTheme theme, ElementFrame? frame)
    {
        // Skip thumb placement on the single frame where viewport dimensions just changed so the previous frame's
        // thumb coordinates cannot briefly sit outside the resized viewport.
        if (frame is null || (ui.Viewport.IsKnown &&
            (MathF.Abs(frame.Viewport.Width - ui.Viewport.Width) > 0.5f ||
             MathF.Abs(frame.Viewport.Height - ui.Viewport.Height) > 0.5f)))
        {
            return;
        }

        Scrollbar.Describe(ui, theme, frame);
    }

    /// <summary>Measures the viewport's content extent after layout; returns true if the offset clamped and needs re-arrange.</summary>
    public bool Measure(ElementFrame frame) => Area.Measure(frame);

    /// <summary>Handles scrollbar thumb dragging, mouse wheel over the viewport and touch drag/fling.</summary>
    /// <returns>True when the event changed scroll state and the scene should describe again.</returns>
    public bool Update(in UiInputEvent input)
    {
        if (Scrollbar.Update(input))
        {
            return true;
        }

        if (Area.HandleTouch(input))
        {
            return true;
        }

        if (input.Kind == UiInputKind.PointerWheel && input.PresentedFrame is { } frame)
        {
            bool axisMatch = Area.Axis == ScrollAxis.Horizontal ? input.HorizontalWheel : !input.HorizontalWheel;
            if (axisMatch && frame.FindElement(Area.Viewport) is { } vp && Contains(vp.Bounds, input.X, input.Y))
            {
                return Area.Wheel(input.WheelDelta);
            }
        }

        return false;
    }

    /// <summary>Advances any active touch fling; returns true while moving.</summary>
    public bool Advance(double now) => Area.Advance(now);

    private static bool Contains(DrawRect r, float x, float y) =>
        x >= r.X && x < r.Right && y >= r.Y && y < r.Bottom;
}
