using ScratchGround;
using ScratchGround.Designer.Shell;
using ScratchGround.Designer.Style;

namespace ScratchGround.Designer;

// Sliders for the Style panel's numbers. With a mouse, a press on the track jumps there and dragging follows the
// pointer. A finger has to move sideways first, so a drag up or down still scrolls the panel; from there the thumb moves
// as far as the finger does, wherever on the slider it started, and a tap jumps to where it was.
internal sealed partial class DesignerScene
{
    internal const string SliderAction = "style-slide:";

    private const float SliderFieldWidth = 56;
    private const float SliderThumbWidth = 14;
    private const float SliderThumbHeight = 20;
    // How far a finger moves sideways before it moves the slider: less than a panel takes to start scrolling.
    private const float SlideThreshold = 6;

    private string slidingField = string.Empty;
    private DrawRect slidingBounds;
    private float slideStartFraction;

    /// <summary>Whether a slider is being dragged.</summary>
    internal bool IsSliding => gesture == PointerGesture.Sliding;

    private void DescribeSlider(UiBuilder ui, string id, string fieldId, float fraction, float zero)
    {
        using (ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout
            {
                Width = ElementSize.Grow with { Shrink = true },
                Height = ElementSize.Grow
            },
            Interaction = new ElementInteraction(SliderAction + fieldId, 4),
            PaintAspects = [new DesignerSliderAspect(fraction, zero, InputSurface, ControlBorder, AccentFill,
                shellPainter.Button(ButtonSurface, ControlBorder, SliderThumbHeight, ButtonRadius, sunken: false, shellPixelScale).Frame,
                SliderThumbWidth, SliderThumbHeight)]
        })) { }
    }

    // A press on a slider. Returns false for any other press.
    private bool TryBeginSlide(UiInputEvent input)
    {
        if (ActionAt(input) is not { } action || !action.StartsWith(SliderAction, StringComparison.Ordinal) ||
            input.PresentedFrame?.Elements.FirstOrDefault(element => element.Path == input.ElementPath) is not { } slider)
        {
            return false;
        }

        slidingField = action[SliderAction.Length..];
        slidingBounds = slider.Bounds;
        slideStartFraction = styleStudio.SliderPosition(slidingField).Fraction;
        if (input.PointerKind == UiPointerKind.Touch)
        {
            BeginGesture(PointerGesture.SlideCandidate, input);
            return true;
        }

        BeginGesture(PointerGesture.Sliding, input);
        // On the thumb the press only takes hold of it; anywhere else brings it there.
        if (MathF.Abs(input.X - DesignerSliderAspect.ThumbCentre(slidingBounds, slideStartFraction, SliderThumbWidth)) > SliderThumbWidth / 2)
        {
            JumpSlider(input.X);
        }

        return true;
    }

    private bool MoveSlide(UiInputEvent input)
    {
        if (gesture == PointerGesture.SlideCandidate)
        {
            float dx = MathF.Abs(input.X - gestureStartX);
            if (dx < SlideThreshold || dx <= MathF.Abs(input.Y - gestureStartY))
            {
                return false;
            }

            gesture = PointerGesture.Sliding;
            gestureStartX = input.X; // from here, so the thumb doesn't jump by the threshold
        }

        float room = MathF.Max(1, slidingBounds.Width - SliderThumbWidth);
        return SetSlider(slideStartFraction + (input.X - gestureStartX) / room);
    }

    private void JumpSlider(float x)
    {
        float room = MathF.Max(1, slidingBounds.Width - SliderThumbWidth);
        slideStartFraction = Math.Clamp((x - slidingBounds.X - SliderThumbWidth / 2) / room, 0, 1);
        SetSlider(slideStartFraction);
    }

    private bool SetSlider(float fraction)
    {
        int before = styleStudio.Revision;
        styleStudio.SlideTo(slidingField, fraction);
        if (styleStudio.Revision == before)
        {
            return false;
        }

        string label = Array.Find(StyleStudio.NumberFields, field => field.Id == slidingField).Label;
        statusMessage = $"{label}: {styleStudio.FieldText(slidingField)}";
        return true;
    }
}
