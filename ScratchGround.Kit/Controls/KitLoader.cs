namespace ScratchGround.Kit;

/// <summary>
/// A loader for work the person has to wait for: a scrim over the whole window, a card with a spinner and what is
/// happening. It takes the pointer, so nothing under it can be pressed until it goes.
/// </summary>
/// <remarks>Describe it last in the scene while the work runs, and keep frames coming so the spinner turns.</remarks>
public static class KitLoader
{
    /// <summary>How long the spinner takes to go round once, in seconds.</summary>
    public const double TurnSeconds = 0.9;

    /// <summary>How far round the spinner is at a time on the host's clock, from 0 to 1.</summary>
    public static float TurnAt(double seconds)
    {
        double turns = seconds / TurnSeconds;
        return (float)(turns - Math.Floor(turns));
    }

    /// <summary>Describes the loader over the whole window.</summary>
    /// <param name="ui">The builder to describe into, last in the scene.</param>
    /// <param name="theme">The theme to draw it in.</param>
    /// <param name="message">What is happening, such as "Opening the project…".</param>
    /// <param name="seconds">The host's clock, which turns the spinner.</param>
    /// <param name="viewWidth">The window or canvas width, in DIPs.</param>
    public static void Describe(UiBuilder ui, KitTheme theme, string message, double seconds, float viewWidth)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(theme);
        float width = MathF.Min(360f, MathF.Max(180f, viewWidth - 48f));
        using (ui.OpenElement("kit-loader", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow,
                       AlignX = ElementAlign.Center,
                       AlignY = ElementAlign.Center,
                   },
                   Background = new ElementBackground(theme.Scrim),
                   Floating = new ElementFloating(FloatingAttach.Root, ZIndex: 100, CapturesPointer: true),
               }))
        {
            using (ui.OpenElement("card", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Column, Padding: 20, Gap: 14)
                       {
                           Width = ElementSize.Fixed(width),
                           AlignX = ElementAlign.Center,
                       },
                       Background = new ElementBackground(theme.Card, theme.Radius + 2),
                       Border = new ElementBorder(theme.ControlBorder, 1, theme.Radius + 2),
                   }))
            {
                using (ui.OpenElement("spinner", new ElementOptions
                       {
                           Layout = new ElementLayout { Width = ElementSize.Fixed(28), Height = ElementSize.Fixed(28) },
                           PaintAspects = [new KitSpinnerAspect(theme.PanelBorder, theme.Progress, TurnAt(seconds))],
                       }))
                {
                }

                using (ui.OpenElement("text", new ElementOptions
                       {
                           Layout = new ElementLayout { Width = ElementSize.Fit with { Shrink = true } },
                           Text = new ElementText(message, theme.Type.Body, theme.Foreground, Wrap: true),
                       }))
                {
                }
            }
        }
    }
}
