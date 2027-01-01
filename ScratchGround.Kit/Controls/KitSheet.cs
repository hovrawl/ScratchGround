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
/// A floating overlay sheet (bottom sheet on compact screens, side drawer on wider screens) over a dim scrim.
/// Opens above the scene without pushing or reflowing the underlying layout.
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
    /// <returns>A value-type scope whose disposal closes the sheet.</returns>
    public static SheetScope Open(
        UiBuilder ui,
        KitTheme theme,
        string title,
        KitSheetSide side = KitSheetSide.Auto,
        float size = 360,
        string closeAction = DefaultCloseAction,
        KitPointer? pointer = null,
        string id = DefaultId)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(closeAction);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        UiViewport view = ui.Viewport;
        float viewWidth = view.IsKnown ? view.Width : 1024;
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
            Background = new ElementBackground(theme.Scrim),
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

        UiBuilder.ElementScope card = ui.OpenElement("sheet-card", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column, Padding: 16, Gap: 12)
            {
                Width = ElementSize.Fixed(MathF.Floor(cardWidth)),
                Height = resolved == KitSheetSide.Bottom ? ElementSize.Fit : ElementSize.Grow,
            },
            Background = ElementBackground.FromBrush(DrawBrush.Solid(theme.Card), sheetCorners),
            Shadow = new ElementShadow(0, resolved == KitSheetSide.Bottom ? -6 : 8, 28, theme.Shadow),
            Border = theme.HighlightEdge.A > 0
                ? ElementBorder.FromBrush(DrawBrush.Vertical(theme.HighlightEdge, sheetEdge), 1, sheetCorners)
                : ElementBorder.FromBrush(DrawBrush.Solid(sheetEdge), 1, sheetCorners),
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
                           AlignX = ElementAlign.Center,
                       },
                   }))
            using (ui.OpenElement("sheet-handle", new ElementOptions
                   {
                       Layout = new ElementLayout { Width = ElementSize.Fixed(36), Height = ElementSize.Fixed(4) },
                       Background = new ElementBackground(theme.Muted with { A = 0.4f }, 2),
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

    /// <summary>The open scrim and sheet card; disposing closes the card, then the scrim.</summary>
    public readonly struct SheetScope : IDisposable
    {
        private readonly UiBuilder.ElementScope scrim;
        private readonly UiBuilder.ElementScope card;

        internal SheetScope(UiBuilder.ElementScope scrim, UiBuilder.ElementScope card)
        {
            this.scrim = scrim;
            this.card = card;
        }

        /// <summary>Closes the sheet card and its scrim.</summary>
        public void Dispose()
        {
            card.Dispose();
            scrim.Dispose();
        }
    }
}
