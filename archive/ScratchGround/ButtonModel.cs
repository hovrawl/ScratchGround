namespace ScratchGround;

public enum ButtonVisual
{
    Normal,
    Hover,
    Pressed
}

/// <summary>What happened as a result of one pointer event.</summary>
/// <param name="Changed">The button's appearance changed, so it needs redrawing.</param>
/// <param name="Activated">The button was clicked: pressed and released over it.</param>
/// <param name="CaptureWanted">The pointer should be captured so the release is seen even outside the window.</param>
public readonly record struct ButtonResult(bool Changed, bool Activated, bool CaptureWanted);

/// <summary>
/// The pointer behavior of one button, as a pure state machine. The caller does the hit-testing and tells
/// the model whether the pointer is inside. A press starts inside the button; while it is held the
/// button looks pressed only while the pointer is over it, and releasing over it activates it. Releasing
/// elsewhere, or losing capture, cancels the press, so a button can never be left stuck pressed.
/// </summary>
public sealed class ButtonModel
{
    private bool hot;
    private bool pressed;

    public bool IsPressed => pressed;

    public ButtonVisual Visual => pressed
        ? (hot ? ButtonVisual.Pressed : ButtonVisual.Normal)
        : (hot ? ButtonVisual.Hover : ButtonVisual.Normal);

    public ButtonResult PointerMoved(bool inside)
    {
        ButtonVisual before = Visual;
        hot = inside;
        return Result(before);
    }

    /// <summary>The pointer left the window (when no capture keeps it).</summary>
    public ButtonResult PointerLeft()
    {
        ButtonVisual before = Visual;
        hot = false;
        return Result(before);
    }

    public ButtonResult ButtonDown(bool inside)
    {
        if (pressed)
        {
            return default;
        }

        ButtonVisual before = Visual;
        hot = inside;
        pressed = inside;
        return new ButtonResult(Visual != before, false, inside);
    }

    public ButtonResult ButtonUp(bool inside)
    {
        if (!pressed)
        {
            return PointerMoved(inside);
        }

        ButtonVisual before = Visual;
        pressed = false;
        hot = inside;
        return new ButtonResult(Visual != before, inside, false);
    }

    /// <summary>The capture ended without a release (another window took it, the window went away).</summary>
    public ButtonResult CaptureLost()
    {
        if (!pressed)
        {
            return default;
        }

        ButtonVisual before = Visual;
        pressed = false;
        hot = false;
        return new ButtonResult(Visual != before, false, false);
    }

    /// <summary>Forgets all state, for example when the window holding the button goes away.</summary>
    public void Reset()
    {
        hot = false;
        pressed = false;
    }

    private ButtonResult Result(ButtonVisual before)
    {
        return new ButtonResult(Visual != before, false, false);
    }
}

/// <summary>Pure geometry for the dock's content: a header strip with a button, above the tiles.</summary>
public static class DockContentLayout
{
    public const double Padding = 24;
    public const double HeaderHeight = 64;
    public const double ButtonWidth = 128;
    public const double ButtonHeight = 36;

    /// <summary>The text field at the left of the header.</summary>
    public const double FieldWidth = 260;

    public const double FieldHeight = 36;

    /// <summary>The multi-line text area at the right of the content area, below the header.</summary>
    public const double MultiLineWidth = 280;

    public const double MultiLineHeight = 216;

    /// <summary>The gap between the tiles and the multi-line text area.</summary>
    public const double ContentGap = 16;

    /// <summary>Where the row of dots starts: after the field, with a gap.</summary>
    public const double DotsStart = Padding + FieldWidth + 16;

    /// <summary>The header strip across the top of the dock, in the dock's pixels.</summary>
    public static PixelRect Header(int dockWidthPixels, uint dpi)
    {
        return new PixelRect(0, 0, dockWidthPixels, Placement.ToPhysical(HeaderHeight, dpi));
    }

    /// <summary>The multi-line text area, right-aligned and just below the header, in the dock's pixels.</summary>
    public static PixelRect MultiLine(int dockWidthPixels, uint dpi)
    {
        return new PixelRect(
            dockWidthPixels - Placement.ToPhysical(Padding + MultiLineWidth, dpi),
            Placement.ToPhysical(HeaderHeight, dpi),
            Placement.ToPhysical(MultiLineWidth, dpi),
            Placement.ToPhysical(MultiLineHeight, dpi));
    }

    /// <summary>The text field, at the header's left and vertically centered in it, in the dock's pixels.</summary>
    public static PixelRect Field(uint dpi)
    {
        return new PixelRect(
            Placement.ToPhysical(Padding, dpi),
            Placement.ToPhysical((HeaderHeight - FieldHeight) / 2, dpi),
            Placement.ToPhysical(FieldWidth, dpi),
            Placement.ToPhysical(FieldHeight, dpi));
    }

    /// <summary>
    /// The button, right-aligned in the header and vertically centered in it, in the dock's pixels. Its
    /// width in logical units defaults to <see cref="ButtonWidth"/> and is normally sized from its label.
    /// </summary>
    public static PixelRect Button(int dockWidthPixels, uint dpi, double buttonWidth = ButtonWidth)
    {
        return new PixelRect(
            dockWidthPixels - Placement.ToPhysical(Padding + buttonWidth, dpi),
            Placement.ToPhysical((HeaderHeight - ButtonHeight) / 2, dpi),
            Placement.ToPhysical(buttonWidth, dpi),
            Placement.ToPhysical(ButtonHeight, dpi));
    }
}
