using ScratchGround;
using ScratchGround.Designer.Preview;

namespace ScratchGround.Designer;

// Dragging the preview to pan it, and dragging the edge between a side panel and the preview to resize the panel.
// Both work the same with a mouse, a pen or a finger.
internal sealed partial class DesignerScene
{
    internal const string DockResizeAction = "dock-resize:";

    // How far a press on the preview moves before it becomes a pan, so a tap still only selects or clicks.
    private const float PanThreshold = 5;
    private const float MinDockWidth = 200;
    private const float MaxDockWidth = 560;
    // The handle between a side panel and the preview: wide enough to hit with a finger.
    private const float DockResizeHandleWidth = 12;

    private enum PointerGesture
    {
        None,
        PanCandidate,
        Panning,
        Resizing,
        ResizingSheet,
        SlideCandidate,
        Sliding,
        ShapeCandidate,
        Shaping
    }

    private PointerGesture gesture;
    private DockSide resizingSide;
    private float gestureStartX;
    private float gestureStartY;
    private float gestureLastX;
    private float gestureLastY;
    private float gestureStartWidth;
    private bool pinching;
    // What a finger pressed on in Design mode, selected only if it lifts without panning or pinching.
    private PreviewHitResult? pendingTouchSelection;
    private float pinchLastX;
    private float pinchLastY;
    private float? leftDockWidth;
    private float? rightDockWidth;
    private float shellViewportWidth;
    private DockSide lastResizeSide;
    private double lastResizePressSeconds = double.NegativeInfinity;
    private const double DoubleClickSeconds = 0.4;

    internal bool IsPanningPreview => gesture == PointerGesture.Panning;

    internal (float X, float Y) PreviewPan => (previewComposer.PanX, previewComposer.PanY);

    internal float PreviewZoom => previewComposer.Zoom;

    internal DrawRect PreviewArtboardRect => previewComposer.LastArtboardRect;

    internal bool IsResizingDock => gesture == PointerGesture.Resizing;

    /// <summary>The width a side panel is drawn at: the width it was dragged to, or the size class's width, kept
    /// between 200 and 560 and at most 40% of the window.</summary>
    internal float DockWidth(DockSide side)
    {
        float wanted = (side == DockSide.Left ? leftDockWidth : rightDockWidth) ?? DockPanelWidth;
        float max = shellViewportWidth > 0 ? Math.Max(MinDockWidth, Math.Min(MaxDockWidth, shellViewportWidth * 0.4f)) : MaxDockWidth;
        return Math.Clamp(wanted, MinDockWidth, max);
    }

    /// <summary>Sets a side panel's width, or with null goes back to the width for the window's size.</summary>
    internal void SetDockWidth(DockSide side, float? width)
    {
        if (side == DockSide.Left)
        {
            leftDockWidth = width;
        }
        else
        {
            rightDockWidth = width;
        }
    }

    // A press on a resize handle starts a resize. Returns false for any other press.
    private bool TryBeginDockResize(UiInputEvent input)
    {
        if (ActionAt(input) is not { } action || !action.StartsWith(DockResizeAction, StringComparison.Ordinal) ||
            !Enum.TryParse(action[DockResizeAction.Length..], ignoreCase: false, out DockSide side) ||
            IsDockCollapsed(side))
        {
            return false;
        }

        // A second press on the same edge soon after the first puts the panel back to its usual width.
        if (side == lastResizeSide && input.TimeSeconds - lastResizePressSeconds is >= 0 and < DoubleClickSeconds)
        {
            SetDockWidth(side, null);
            lastResizePressSeconds = double.NegativeInfinity;
            statusMessage = $"{side} panel back to its usual width.";
            return true;
        }

        lastResizeSide = side;
        lastResizePressSeconds = input.TimeSeconds;
        BeginGesture(PointerGesture.Resizing, input);
        resizingSide = side;
        gestureStartWidth = DockWidth(side);
        return true;
    }

    // A press on the preview may become a pan once it moves; a middle-button press pans straight away.
    private void BeginPreviewPan(UiInputEvent input, bool immediately) =>
        BeginGesture(immediately ? PointerGesture.Panning : PointerGesture.PanCandidate, input);

    private void BeginGesture(PointerGesture kind, UiInputEvent input)
    {
        gesture = kind;
        gestureStartX = gestureLastX = input.X;
        gestureStartY = gestureLastY = input.Y;
    }

    // Moves while a gesture is under way. Null when there is none, so the move goes to the other handlers.
    private bool? HandleGestureMove(UiInputEvent input)
    {
        switch (gesture)
        {
            case PointerGesture.PanCandidate:
                if (MathF.Abs(input.X - gestureStartX) < PanThreshold && MathF.Abs(input.Y - gestureStartY) < PanThreshold)
                {
                    return false;
                }

                gesture = PointerGesture.Panning;
                // A press that turned into a pan no longer presses the element under it.
                runtimeState.PressedElementPath = null;
                goto case PointerGesture.Panning;
            case PointerGesture.Panning:
                CanvasPanBy(input.X - gestureLastX, input.Y - gestureLastY);
                gestureLastX = input.X;
                gestureLastY = input.Y;
                return true;
            case PointerGesture.Resizing:
                float delta = input.X - gestureStartX;
                float width = resizingSide == DockSide.Left ? gestureStartWidth + delta : gestureStartWidth - delta;
                SetDockWidth(resizingSide, Math.Clamp(width, MinDockWidth, MaxDockWidth));
                gestureLastX = input.X;
                return true;
            case PointerGesture.ResizingSheet:
                MoveSheetResize(input);
                return true;
            case PointerGesture.SlideCandidate:
            case PointerGesture.Sliding:
                return MoveSlide(input);
            case PointerGesture.ShapeCandidate:
            case PointerGesture.Shaping:
                return MoveShaping(input);
            default:
                return null;
        }
    }

    // Ends a gesture on release or a lost capture. True when the end changes what is drawn.
    private bool EndGesture()
    {
        bool drew = gesture is PointerGesture.Panning or PointerGesture.Resizing or PointerGesture.ResizingSheet or PointerGesture.Sliding or
            PointerGesture.ShapeCandidate or PointerGesture.Shaping;
        if (gesture == PointerGesture.ResizingSheet)
        {
            EndSheetResize();
        }
        else if (gesture == PointerGesture.Resizing)
        {
            // Keep the width the panel is drawn at, so a drag past the limit doesn't leave an unreachable width.
            SetDockWidth(resizingSide, DockWidth(resizingSide));
            statusMessage = $"{resizingSide} panel {DockWidth(resizingSide):0} wide. Tap or click its edge twice for the usual width.";
        }

        styleStudio.EndChange();
        gesture = PointerGesture.None;
        pendingTouchSelection = null;
        return drew;
    }

    // Two fingers on the preview zoom it about their midpoint and pan it as the midpoint moves. A pinch that started
    // anywhere else is left alone.
    private bool HandlePinch(UiInputEvent input)
    {
        if (!input.IsRepeat)
        {
            gesture = PointerGesture.None;
            pendingTouchSelection = null;
            runtimeState.PressedElementPath = null;
            pinching = input.ElementPath is { } path && (previewComposer.LastViewportBounds.Width > 0 || ShowStyleStudio) &&
                input.PresentedFrame?.Elements.FirstOrDefault(element => element.Path == path)?.Id ==
                PreviewComposer.ViewportElementId && !ShowShapeStudio && !ShowSourceEditor;
            pinchLastX = input.X;
            pinchLastY = input.Y;
            return pinching;
        }

        if (!pinching)
        {
            return false;
        }

        CanvasPanBy(input.X - pinchLastX, input.Y - pinchLastY);
        CanvasZoomAt(input.Scale, input.X, input.Y);
        pinchLastX = input.X;
        pinchLastY = input.Y;
        statusMessage = $"Zoom: {(int)MathF.Round(CanvasZoom * 100f)}%";
        return true;
    }

    private static string? ActionAt(UiInputEvent input) =>
        input.ElementPath is { } path
            ? input.PresentedFrame?.Elements.FirstOrDefault(element => element.Path == path)?.Options.Interaction?.Action
            : null;

    private void DescribeDockResizeHandle(UiBuilder ui, DockSide side)
    {
        if (IsDockCollapsed(side))
        {
            using (ui.OpenElement($"dock-gap-{side}", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Fixed(8), Height = ElementSize.Grow }
            })) { }
            return;
        }

        bool active = gesture == PointerGesture.Resizing && resizingSide == side;
        using (ui.OpenElement($"dock-resize-{side}", new ElementOptions
        {
            Layout = new ElementLayout
            {
                Width = ElementSize.Fixed(DockResizeHandleWidth),
                Height = ElementSize.Grow,
                AlignX = ElementAlign.Center,
                AlignY = ElementAlign.Center
            },
            Interaction = new ElementInteraction($"{DockResizeAction}{side}", 4)
        }))
        {
            using (ui.OpenElement("grip", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Fixed(active ? 3 : 2), Height = ElementSize.Fixed(active ? 64 : 40) },
                Background = new ElementBackground(active ? AccentBorder : PanelBorder, 1)
            })) { }
        }
    }
}
