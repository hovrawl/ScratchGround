using ScratchGround;

namespace ScratchGround.Tests;

/// <summary>
/// A small panel for presentation tests: a header (title, add and reset buttons) over a row of tiles. It draws only
/// backgrounds, borders and text, and takes the place of the archived layout experiment's demo.
/// </summary>
internal static class DemoPanelScene
{
    public static IReadOnlyList<ElementDescription> Describe(DrawColor ink)
    {
        var ui = new UiBuilder();
        var body = new TextStyle("Segoe UI", 12);
        using (ui.OpenElement("panel", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column, Padding: 16, Gap: 12)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow
                   },
                   Background = new ElementBackground(ink, 12)
               }))
        {
            using (ui.OpenElement("header", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Row, Gap: 8) { Width = ElementSize.Grow }
                   }))
            {
                using (ui.OpenElement("title", new ElementOptions { Text = new ElementText("Items", body, ink) }))
                {
                }

                foreach (string id in new[] { "add", "reset" })
                {
                    using (ui.OpenElement(id, new ElementOptions
                           {
                               Layout = new ElementLayout(Padding: 6),
                               Background = new ElementBackground(ink, 6),
                               Border = new ElementBorder(ink, 1, 6),
                               Interaction = new ElementInteraction(id, Radius: 6)
                           }))
                    {
                        using (ui.OpenElement("label", new ElementOptions { Text = new ElementText(id, body, ink) }))
                        {
                        }
                    }
                }
            }

            using (ui.OpenElement("tiles", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Row, Gap: 16) { Width = ElementSize.Grow }
                   }))
            {
                for (int i = 0; i < 3; i++)
                {
                    using (ui.OpenElement($"tile{i}", new ElementOptions
                           {
                               Layout = new ElementLayout(Padding: 8)
                               {
                                   Width = ElementSize.Fixed(120),
                                   Height = ElementSize.Fixed(80)
                               },
                               Background = new ElementBackground(ink, 8)
                           }))
                    {
                        using (ui.OpenElement("name", new ElementOptions { Text = new ElementText($"Tile {i}", body, ink) }))
                        {
                        }
                    }
                }
            }
        }

        return ui.Complete();
    }
}
