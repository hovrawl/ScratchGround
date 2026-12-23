namespace ScratchGround.Kit;

/// <summary>Small layout helpers the Kit's controls use, open to apps too.</summary>
public static class KitText
{
    /// <summary>One line of text as wide as it needs, cut with an ellipsis when its parent is narrower.</summary>
    public static void Label(UiBuilder ui, string id, string text, TextStyle style, DrawColor color)
    {
        ArgumentNullException.ThrowIfNull(ui);
        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout { Width = ElementSize.Fit with { Shrink = true } },
                   Text = new ElementText(text, style, color),
               }))
        {
        }
    }

    /// <summary>Text that fills its parent's width and wraps onto as many lines as it needs.</summary>
    public static void Paragraph(UiBuilder ui, string id, string text, TextStyle style, DrawColor color)
    {
        ArgumentNullException.ThrowIfNull(ui);
        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fit },
                   Text = new ElementText(text, style, color, Wrap: true),
               }))
        {
        }
    }

    /// <summary>An empty element that takes the width left in a row, to push what follows to the far
    /// end.</summary>
    public static void Spacer(UiBuilder ui, string id = "space")
    {
        ArgumentNullException.ThrowIfNull(ui);
        using (ui.OpenElement(id, new ElementOptions { Layout = new ElementLayout { Width = ElementSize.Grow } }))
        {
        }
    }

    /// <summary>A square slot that draws an icon, for <see cref="KitAspectRenderer"/>.</summary>
    public static void Icon(UiBuilder ui, string id, KitIconShape icon, DrawColor color, float size = 16)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(icon);
        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout { Width = ElementSize.Fixed(size), Height = ElementSize.Fixed(size) },
                   PaintAspects = [new KitIconAspect(icon, color)],
               }))
        {
        }
    }
}
