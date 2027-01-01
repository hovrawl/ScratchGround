namespace ScratchGround.Kit;

/// <summary>Which edge a <see cref="KitSheet"/> slides in from.</summary>
public enum KitSheetSide
{
    /// <summary>Bottom sheet on narrow viewports (&lt; 600 DIPs), right-side drawer on wider screens.</summary>
    Auto,

    /// <summary>A bottom sheet anchored to the bottom of the viewport.</summary>
    Bottom,

    /// <summary>A side drawer anchored to the right edge of the viewport.</summary>
    Right,

    /// <summary>A side drawer anchored to the left edge of the viewport.</summary>
    Left,
}

/// <summary>
/// Interactive open/close animation and vertical drag state for a <see cref="KitSheet"/>.
/// Animates the sheet sliding in/out with a fading scrim, and lets users drag the grab handle or header
/// downward to dismiss or upward to expand/lift the sheet with elastic feedback.
/// </summary>
public sealed class KitSheetState
{
    private const float DragThreshold = 5f;

    private float progress;
    private float targetProgress;
    private float dragOffsetY;
    private float expandProgress;
    private bool allowExpand = true;
    private bool pointerDown;
    private float dragStartY;
    private float lastPointerY;
    private double lastPointerTime;
    private float velocityY;
    private double lastAdvanceTime = double.NaN;
    private float lastCardHeight = 280f;
    private float lastViewportHeight = 844f;

    /// <summary>True when the sheet is logically open.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>True while the sheet should still be described (open or finishing its close slide-out animation).</summary>
    public bool IsVisible => IsOpen || progress > 0.004f;

    /// <summary>True when the sheet is latched in its upward expanded detent.</summary>
    public bool IsExpanded { get; private set; }

    /// <summary>True while the user is actively dragging the sheet handle or header.</summary>
    public bool IsDragging { get; private set; }

    /// <summary>True on the input frame when a downward drag released past the close threshold.</summary>
    public bool Dismissed { get; private set; }

    /// <summary>Normalized open progress from 0 (off-screen) to 1 (fully presented).</summary>
    public float Progress => progress;

    /// <summary>Normalized expanded-mode progress from 0 (standard) to 1 (expanded).</summary>
    public float ExpandProgress => expandProgress;

    /// <summary>Current drag offset in DIPs (positive = pulled down, negative = lifted up).</summary>
    public float DragOffsetY => dragOffsetY;

    /// <summary>True while open/close, snap-back, or expansion animations require redraw frames.</summary>
    public bool IsAnimating =>
        MathF.Abs(progress - targetProgress) > 0.003f ||
        (!IsDragging && MathF.Abs(dragOffsetY) > 0.35f) ||
        MathF.Abs(expandProgress - (IsExpanded ? 1f : 0f)) > 0.003f;

    internal float LastCardHeight => lastCardHeight;

    internal float LastViewportHeight => lastViewportHeight;

    /// <summary>Opens the sheet with a smooth slide-in animation.</summary>
    public void Open(bool allowExpand = true)
    {
        this.allowExpand = allowExpand;
        IsOpen = true;
        IsExpanded = false;
        IsDragging = false;
        pointerDown = false;
        Dismissed = false;
        dragOffsetY = 0f;
        targetProgress = 1f;
        if (progress < 0.01f)
        {
            progress = 0.01f;
        }
    }

    /// <summary>Opens the sheet immediately at full visibility without a slide-in transition.</summary>
    public void OpenImmediate(bool allowExpand = true)
    {
        Open(allowExpand);
        progress = 1f;
    }

    /// <summary>Closes the sheet with a smooth slide-out animation.</summary>
    public void Close()
    {
        IsOpen = false;
        IsExpanded = false;
        IsDragging = false;
        pointerDown = false;
        targetProgress = 0f;
    }

    /// <summary>Snaps the sheet closed immediately without animating (for tests or teardown).</summary>
    public void Reset()
    {
        IsOpen = false;
        IsExpanded = false;
        IsDragging = false;
        pointerDown = false;
        Dismissed = false;
        progress = 0f;
        targetProgress = 0f;
        dragOffsetY = 0f;
        expandProgress = 0f;
    }

    /// <summary>
    /// Handles drag gestures on the sheet's grab handle, header, or non-interactive card surface.
    /// Returns true when the gesture consumed the input event.
    /// </summary>
    public bool Update(in UiInputEvent input, string sheetId = KitSheet.DefaultId)
    {
        Dismissed = false;
        if (!IsVisible)
        {
            return false;
        }

        switch (input.Kind)
        {
            case UiInputKind.PointerDown:
            {
                if (!IsOpen || input.PresentedFrame is not { } frame)
                {
                    return false;
                }

                ArrangedElement? card = FindCard(frame, sheetId);
                if (card is null)
                {
                    return false;
                }

                lastCardHeight = MathF.Max(140f, card.Bounds.Height);
                lastViewportHeight = MathF.Max(320f, frame.Viewport.Height);

                if (!CanStartDragAt(frame, card, sheetId, input))
                {
                    return false;
                }

                pointerDown = true;
                IsDragging = false;
                dragStartY = input.Y;
                lastPointerY = input.Y;
                lastPointerTime = input.TimeSeconds;
                velocityY = 0f;
                return false;
            }

            case UiInputKind.PointerMoved when pointerDown:
            {
                float totalDy = input.Y - dragStartY;
                if (!IsDragging && MathF.Abs(totalDy) >= DragThreshold)
                {
                    IsDragging = true;
                }

                if (!IsDragging)
                {
                    return false;
                }

                double dt = input.TimeSeconds - lastPointerTime;
                if (dt > 0.0005 && dt < 0.25)
                {
                    float instantV = (float)((input.Y - lastPointerY) / dt);
                    velocityY = velocityY * 0.4f + instantV * 0.6f;
                }

                lastPointerY = input.Y;
                lastPointerTime = input.TimeSeconds;

                if (totalDy >= 0f)
                {
                    dragOffsetY = totalDy;
                }
                else
                {
                    float up = -totalDy;
                    if (allowExpand && !IsExpanded)
                    {
                        float freeRange = MathF.Min(130f, lastViewportHeight * 0.18f);
                        dragOffsetY = up <= freeRange
                            ? -up
                            : -(freeRange + RubberBand(up - freeRange, 56f));
                    }
                    else
                    {
                        dragOffsetY = -RubberBand(up, 52f);
                    }
                }

                return true;
            }

            case UiInputKind.PointerUp or UiInputKind.PointerCaptureLost when pointerDown:
            {
                bool wasDragging = IsDragging;
                pointerDown = false;
                IsDragging = false;
                if (!wasDragging)
                {
                    return false;
                }

                float dismissThreshold = MathF.Min(96f, MathF.Max(52f, lastCardHeight * 0.28f));
                if (IsExpanded && dragOffsetY > 44f && dragOffsetY < dismissThreshold * 1.85f && velocityY < 750f)
                {
                    IsExpanded = false;
                }
                else if (dragOffsetY > dismissThreshold || velocityY > 520f)
                {
                    float slideSpan = MathF.Max(180f, lastCardHeight + 24f);
                    progress = Math.Clamp(1f - dragOffsetY / slideSpan, 0.04f, 1f);
                    dragOffsetY = 0f;
                    Close();
                    Dismissed = true;
                }
                else if (allowExpand && !IsExpanded && (dragOffsetY < -50f || (dragOffsetY < -12f && velocityY < -480f)))
                {
                    IsExpanded = true;
                }

                return true;
            }

            default:
                return false;
        }
    }

    /// <summary>Advances open, close, snap-back, and expand animations. Returns true while animating.</summary>
    public bool Advance(double nowSeconds)
    {
        if (double.IsNaN(lastAdvanceTime) || nowSeconds < lastAdvanceTime)
        {
            lastAdvanceTime = nowSeconds;
            return IsAnimating;
        }

        float dt = Math.Clamp((float)(nowSeconds - lastAdvanceTime), 0.001f, 0.05f);
        lastAdvanceTime = nowSeconds;

        if (!IsAnimating)
        {
            progress = targetProgress;
            if (!IsDragging)
            {
                dragOffsetY = 0f;
            }

            expandProgress = IsExpanded ? 1f : 0f;
            return false;
        }

        float openSpeed = targetProgress > progress ? 16f : 19f;
        float tOpen = 1f - MathF.Exp(-dt * openSpeed);
        progress += (targetProgress - progress) * tOpen;
        if (MathF.Abs(progress - targetProgress) <= 0.003f)
        {
            progress = targetProgress;
        }

        if (!IsDragging)
        {
            float tDrag = 1f - MathF.Exp(-dt * 18f);
            dragOffsetY += (0f - dragOffsetY) * tDrag;
            if (MathF.Abs(dragOffsetY) <= 0.35f)
            {
                dragOffsetY = 0f;
            }
        }

        float targetExpand = IsExpanded ? 1f : 0f;
        float tExp = 1f - MathF.Exp(-dt * 14f);
        expandProgress += (targetExpand - expandProgress) * tExp;
        if (MathF.Abs(expandProgress - targetExpand) <= 0.003f)
        {
            expandProgress = targetExpand;
        }

        return true;
    }

    private static float RubberBand(float distance, float limit) =>
        distance <= 0f ? 0f : (distance * limit) / (distance + limit);

    private static ArrangedElement? FindCard(ElementFrame frame, string sheetId)
    {
        string expected = sheetId + "/sheet-card";
        for (int i = frame.Elements.Count - 1; i >= 0; i--)
        {
            if (string.Equals(frame.Elements[i].Path, expected, StringComparison.Ordinal) ||
                (frame.Elements[i].Id == "sheet-card" && frame.Elements[i].Path.Contains(sheetId, StringComparison.Ordinal)))
            {
                return frame.Elements[i];
            }
        }

        return null;
    }

    private static bool CanStartDragAt(ElementFrame frame, ArrangedElement card, string sheetId, in UiInputEvent input)
    {
        if (input.X < card.Bounds.X || input.X > card.Bounds.Right ||
            input.Y < card.Bounds.Y || input.Y > card.Bounds.Bottom)
        {
            return false;
        }

        // Top grip zone (handle + header, ~64 DIPs) always initiates dragging unless pressing the close button.
        string? hitAction = KitPointer.ActionAt(input);
        if (hitAction == sheetId + ":handle" || hitAction == sheetId + ":body")
        {
            return true;
        }

        // Do not steal taps on the close button or text inputs.
        if (hitAction is not null &&
            (hitAction.StartsWith(KitFields.ActionPrefix, StringComparison.Ordinal) ||
             hitAction == KitSheet.DefaultCloseAction ||
             hitAction == KitSelect.SheetCloseAction))
        {
            return false;
        }

        // Allow starting a vertical drag anywhere inside the top handle/header zone or on touch list rows.
        return input.Y <= card.Bounds.Y + 68f || input.PointerKind == UiPointerKind.Touch;
    }
}

/// <summary>
/// A floating overlay sheet (bottom sheet on compact screens, side drawer on wider screens) over a dim scrim.
/// Opens above the scene without pushing or reflowing the underlying layout, and supports smooth open/close
/// animations plus interactive handle dragging via <see cref="KitSheetState"/>.
/// </summary>
public static class KitSheet
{
    /// <summary>The default element id of the sheet's scrim.</summary>
    public const string DefaultId = "kit-sheet";

    /// <summary>The default action sent by the scrim and close button.</summary>
    public const string DefaultCloseAction = "kit-sheet:close";

    /// <summary>The viewport width below which <see cref="KitSheetSide.Auto"/> uses a bottom sheet.</summary>
    public const float CompactThreshold = 600;

    /// <summary>Opens the sheet's scrim, card and header; dispose the returned scope to close them.</summary>
    /// <param name="ui">The builder to describe into, near the end of the scene.</param>
    /// <param name="theme">The theme to draw it in.</param>
    /// <param name="title">The sheet's heading.</param>
    /// <param name="side">Which edge the sheet attaches to; <see cref="KitSheetSide.Auto"/> picks bottom on compact widths and right on wider ones.</param>
    /// <param name="size">Drawer width for left/right sheets, or maximum card width for bottom sheets, in DIPs.</param>
    /// <param name="closeAction">The action sent when the scrim or close button is pressed.</param>
    /// <param name="pointer">Optional hover and press state for the close button.</param>
    /// <param name="id">The scrim's element id.</param>
    /// <param name="state">Optional animation and vertical drag state for slide-in/out and handle dragging.</param>
    /// <returns>A value-type scope whose disposal closes the sheet.</returns>
    public static SheetScope Open(
        UiBuilder ui,
        KitTheme theme,
        string title,
        KitSheetSide side = KitSheetSide.Auto,
        float size = 360,
        string closeAction = DefaultCloseAction,
        KitPointer? pointer = null,
        string id = DefaultId,
        KitSheetState? state = null)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(closeAction);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        UiViewport view = ui.Viewport;
        float viewWidth = view.IsKnown ? view.Width : 1024;
        float viewHeight = view.IsKnown ? view.Height : 800;
        float bottomInset = view.IsKnown ? MathF.Ceiling(MathF.Max(0, view.BottomInset)) : 0;

        KitSheetSide resolved = side == KitSheetSide.Auto
            ? (viewWidth < CompactThreshold ? KitSheetSide.Bottom : KitSheetSide.Right)
            : side;

        ElementAlign alignX = resolved switch
        {
            KitSheetSide.Left => ElementAlign.Start,
            KitSheetSide.Right => ElementAlign.End,
            _ => ElementAlign.Center,
        };
        ElementAlign alignY = resolved == KitSheetSide.Bottom ? ElementAlign.End : ElementAlign.Start;

        float openT = state is not null ? Math.Clamp(state.Progress, 0f, 1f) : 1f;
        float dragY = state is not null && resolved == KitSheetSide.Bottom ? state.DragOffsetY : 0f;
        float expandT = state is not null && resolved == KitSheetSide.Bottom ? state.ExpandProgress : 0f;
        float dragDown = MathF.Max(0f, dragY);
        float dragUp = MathF.Max(0f, -dragY);
        float slideSpan = state is not null ? MathF.Max(260f, state.LastCardHeight + 24f) : 320f;
        float dragFade = 1f - Math.Clamp(dragDown / MathF.Max(180f, slideSpan), 0f, 0.85f);
        DrawColor scrimColor = theme.Scrim with { A = theme.Scrim.A * openT * dragFade };

        UiBuilder.ElementScope scrim = ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Grow,
                Sides = resolved == KitSheetSide.Bottom
                    ? new ElementPadding(0, 24, 0, bottomInset)
                    : new ElementPadding(0, 0, 0, bottomInset),
                AlignX = alignX,
                AlignY = alignY,
            },
            Background = new ElementBackground(scrimColor),
            Interaction = new ElementInteraction(closeAction),
            Floating = new ElementFloating(FloatingAttach.Root, ZIndex: 100, CapturesPointer: true),
        });

        float cardWidth = resolved == KitSheetSide.Bottom
            ? MathF.Min(MathF.Max(size, viewWidth), viewWidth)
            : MathF.Min(size, MathF.Max(240, viewWidth - 24));

        CornerRadii sheetCorners = resolved switch
        {
            KitSheetSide.Bottom => CornerRadii.Top(theme.Radius + 6),
            KitSheetSide.Right => new CornerRadii(theme.Radius + 6, 0, 0, theme.Radius + 6),
            KitSheetSide.Left => new CornerRadii(0, theme.Radius + 6, theme.Radius + 6, 0),
            _ => CornerRadii.All(theme.Radius + 4),
        };
        DrawColor sheetEdge = theme.SubtleBorder.A > 0 ? theme.SubtleBorder : theme.PanelBorder;

        ElementTransform? cardTransform = null;
        float extraBottomSkirt = 0f;
        if (state is not null)
        {
            if (resolved == KitSheetSide.Bottom)
            {
                float translateY = (1f - openT) * slideSpan + dragDown;
                if (translateY > 0.25f)
                {
                    cardTransform = ElementTransform.Translate(0f, translateY);
                }

                // Lifting up or latching expanded raises the handle and list upward while keeping the bottom anchored.
                // Round to whole DIPs because ElementPadding requires integer logical units.
                float expandExtra = expandT * MathF.Min(220f, viewHeight * 0.28f);
                extraBottomSkirt = MathF.Round(dragUp + expandExtra);
            }
            else if (resolved == KitSheetSide.Right)
            {
                float tx = (1f - openT) * cardWidth;
                if (tx > 0.25f)
                {
                    cardTransform = ElementTransform.Translate(tx, 0f);
                }
            }
            else if (resolved == KitSheetSide.Left)
            {
                float tx = -(1f - openT) * cardWidth;
                if (tx < -0.25f)
                {
                    cardTransform = ElementTransform.Translate(tx, 0f);
                }
            }
        }

        UiBuilder.ElementScope card = ui.OpenElement("sheet-card", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column, Gap: 12)
            {
                Width = ElementSize.Fixed(MathF.Floor(cardWidth)),
                Height = resolved == KitSheetSide.Bottom ? ElementSize.Fit : ElementSize.Grow,
                Sides = new ElementPadding(16, resolved == KitSheetSide.Bottom ? 8 : 16, 16, 16 + extraBottomSkirt),
            },
            Background = ElementBackground.FromBrush(DrawBrush.Solid(theme.Card), sheetCorners),
            Shadow = new ElementShadow(0, resolved == KitSheetSide.Bottom ? -6 : 8, 28, theme.Shadow with { A = theme.Shadow.A * openT }),
            Border = theme.HighlightEdge.A > 0
                ? ElementBorder.FromBrush(KitButtons.CraftedBorderBrush(theme, sheetEdge), 1, sheetCorners)
                : ElementBorder.FromBrush(DrawBrush.Solid(sheetEdge), 1, sheetCorners),
            Transform = cardTransform,
            // Stops presses on the sheet body from reaching the scrim's close action.
            Interaction = new ElementInteraction(id + ":body", theme.Radius + 4),
            Semantics = new ElementSemantics(UiRole.Dialog, title),
        });

        if (resolved == KitSheetSide.Bottom)
        {
            using (ui.OpenElement("sheet-handle-row", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Row)
                       {
                           Width = ElementSize.Grow,
                           Sides = new ElementPadding(0, 6, 0, 6),
                           AlignX = ElementAlign.Center,
                           AlignY = ElementAlign.Center,
                       },
                       Interaction = new ElementInteraction(id + ":handle"),
                       Cursor = UiCursor.Pointer,
                   }))
            using (ui.OpenElement("sheet-handle", new ElementOptions
                   {
                       Layout = new ElementLayout { Width = ElementSize.Fixed(40), Height = ElementSize.Fixed(4.5f) },
                       Background = new ElementBackground(theme.Muted with { A = state?.IsDragging == true ? 0.65f : 0.42f }, 2.25f),
                   }))
            {
            }
        }

        using (ui.OpenElement("sheet-header", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Gap: 8)
                   {
                       Width = ElementSize.Grow,
                       AlignY = ElementAlign.Center,
                   },
               }))
        {
            using (ui.OpenElement("sheet-title", new ElementOptions
                   {
                       Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true } },
                       Text = new ElementText(title, theme.Type.Heading, theme.Foreground),
                       Semantics = new ElementSemantics(UiRole.Heading, title),
                   }))
            {
            }

            KitButtons.Describe(ui, "sheet-close", new KitButton(closeAction)
            {
                Icon = KitIcons.Close,
                Name = "Close " + title,
                Kind = KitButtonKind.Quiet,
            }, theme, pointer);
        }

        return new SheetScope(scrim, card);
    }

    /// <summary>The open scrim and card of a sheet; disposing it closes the card, then the scrim.</summary>
    public readonly struct SheetScope : IDisposable
    {
        private readonly UiBuilder.ElementScope scrim;
        private readonly UiBuilder.ElementScope card;

        internal SheetScope(UiBuilder.ElementScope scrim, UiBuilder.ElementScope card)
        {
            this.scrim = scrim;
            this.card = card;
        }

        /// <summary>Closes the card, then the scrim.</summary>
        public void Dispose()
        {
            card.Dispose();
            scrim.Dispose();
        }
    }
}
