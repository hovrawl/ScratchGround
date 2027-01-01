namespace ScratchGround.Kit;

/// <summary>
/// A dialog drawn in the canvas: a scrim over the window and a card in the middle of it. Describe its content inside
/// the scope <see cref="Open"/> returns, and end with <see cref="OpenButtons"/>.
/// </summary>
/// <example>
/// <code>
/// using (KitDialog.Open(ui, theme, width: 440, viewWidth: ui.Viewport.Width, bottomInset: ui.Viewport.BottomInset))
/// {
///     KitText.Paragraph(ui, "heading", "Remove the book?", theme.Type.Heading, theme.Foreground);
///     using (KitDialog.OpenButtons(ui))
///     {
///         KitText.Spacer(ui);
///         KitButtons.Describe(ui, "cancel", new KitButton("cancel") { Label = "Cancel" }, theme, pointer);
///         KitButtons.Describe(ui, "remove", new KitButton("remove") { Label = "Remove", Kind = KitButtonKind.Danger }, theme, pointer);
///     }
/// }
/// </code>
/// </example>
public static class KitDialog
{
    /// <summary>Opens the scrim and the card; dispose the result to close both.</summary>
    /// <param name="ui">The builder to describe into, near the end of the scene so the dialog draws on top.</param>
    /// <param name="theme">The theme to draw it in.</param>
    /// <param name="width">The card's width in DIPs; it is kept 16 DIPs inside the window.</param>
    /// <param name="viewWidth">The window or canvas width, in DIPs.</param>
    /// <param name="bottomInset">The on-screen keyboard's height, from <c>ui.Viewport.BottomInset</c>, so the card
    /// is centred in what the keyboard leaves and a field in it stays in sight.</param>
    /// <param name="id">The scrim's id.</param>
    public static DialogScope Open(UiBuilder ui, KitTheme theme, float width, float viewWidth, float bottomInset = 0,
        string id = "kit-dialog")
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(theme);
        UiBuilder.ElementScope scrim = ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Grow,
                Sides = new ElementPadding(16, 16, 16, 16 + MathF.Ceiling(MathF.Max(0, bottomInset))),
                AlignX = ElementAlign.Center,
                AlignY = ElementAlign.Center,
            },
            Background = new ElementBackground(theme.Scrim),
            Floating = new ElementFloating(FloatingAttach.Root, ZIndex: 95, CapturesPointer: true),
        });
        UiBuilder.ElementScope card = ui.OpenElement("card", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column, Padding: 20, Gap: 14)
            {
                Width = ElementSize.Fixed(MathF.Max(0, MathF.Min(width, viewWidth - 32f))),
            },
            Background = new ElementBackground(theme.Card, theme.Radius + 4),
            Shadow = new ElementShadow(0, 14, 34, theme.Shadow),
            Border = theme.HighlightEdge.A > 0
                ? ElementBorder.FromBrush(KitButtons.CraftedBorderBrush(theme, theme.SubtleBorder.A > 0 ? theme.SubtleBorder : theme.ControlBorder), 1, theme.Radius + 4)
                : new ElementBorder(theme.SubtleBorder.A > 0 ? theme.SubtleBorder : theme.ControlBorder, 1, theme.Radius + 4),
            Semantics = new ElementSemantics(UiRole.Dialog),
        });
        return new DialogScope(scrim, card);
    }

    /// <summary>Opens the row of buttons at the bottom of a dialog; dispose the result to close it. Put a
    /// <see cref="KitText.Spacer"/> first to push the buttons to the right.</summary>
    public static UiBuilder.ElementScope OpenButtons(UiBuilder ui, string id = "buttons")
    {
        ArgumentNullException.ThrowIfNull(ui);
        return ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 8)
            {
                Width = ElementSize.Grow,
                Sides = new ElementPadding(0, 6, 0, 0),
                AlignY = ElementAlign.Center,
            },
        });
    }

    /// <summary>The open scrim and card of a dialog; disposing it closes the card, then the scrim.</summary>
    public readonly struct DialogScope : IDisposable
    {
        private readonly UiBuilder.ElementScope scrim;
        private readonly UiBuilder.ElementScope card;

        internal DialogScope(UiBuilder.ElementScope scrim, UiBuilder.ElementScope card)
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
