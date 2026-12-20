namespace ScratchGround.Benchmarks;

/// <summary>Measures text as 7 DIPs per character and 18 DIPs per line, wrapping at the shape's width.</summary>
internal sealed class FixedWidthText : ITextLayoutMeasurer
{
    public TextSize Measure(string text, TextStyle style) => new(text.Length * 7, 18);

    public TextSize Measure(string text, TextStyle style, TextShape shape)
    {
        float width = text.Length * 7;
        if (!shape.Wrap || width <= shape.MaxWidth || shape.MaxWidth <= 0)
        {
            return new TextSize(MathF.Min(width, shape.MaxWidth), 18);
        }

        int lines = (int)MathF.Ceiling(width / shape.MaxWidth);
        return new TextSize(shape.MaxWidth, lines * 18);
    }
}

/// <summary>
/// A large scrolling scene like an explorer or results list: a header, then rows that each hold a name, a detail and
/// a clickable action, inside a vertically clipped column.
/// </summary>
internal sealed class ListScene(int rows)
{
    private static readonly TextStyle NameStyle = new("Segoe UI", 14, 600);
    private static readonly TextStyle DetailStyle = new("Segoe UI", 12);
    private static readonly DrawColor Ink = new(0.93f, 0.95f, 0.99f);
    private static readonly DrawColor Muted = new(0.66f, 0.72f, 0.82f);
    private static readonly DrawColor Row = new(0.10f, 0.12f, 0.17f);
    private static readonly DrawColor RowHover = new(0.16f, 0.19f, 0.26f);
    private readonly string[] names = Enumerable.Range(0, rows).Select(i => $"Item {i:D3}.cs").ToArray();
    private readonly string[] details = Enumerable.Range(0, rows).Select(i => $"src/Folder{i % 17}/Item {i:D3}.cs · {i * 37 % 900} lines").ToArray();
    private readonly string[] rowIds = Enumerable.Range(0, rows).Select(i => $"row{i}").ToArray();
    private readonly string[] actions = Enumerable.Range(0, rows).Select(i => $"open:{i}").ToArray();

    public IReadOnlyList<ElementDescription> Describe(int hoveredRow)
    {
        var ui = new UiBuilder();
        Describe(ui, hoveredRow);
        return ui.Complete();
    }

    public void Describe(UiBuilder ui, int hoveredRow)
    {
        using (ui.OpenElement("root", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column, Padding: 12, Gap: 8)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow
                   }
               }))
        {
            using (ui.OpenElement("title", new ElementOptions
                   {
                       Text = new ElementText("Results", NameStyle, Ink)
                   }))
            {
            }

            using (ui.OpenElement("list", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Column, Gap: 2)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Grow
                       },
                       Clip = new ElementClip(Horizontal: false, Vertical: true)
                   }))
            {
                for (int i = 0; i < names.Length; i++)
                {
                    using (ui.OpenElement(rowIds[i], new ElementOptions
                           {
                               Layout = new ElementLayout(ElementDirection.Row, Padding: 6, Gap: 12)
                               {
                                   Width = ElementSize.Grow
                               },
                               Background = new ElementBackground(i == hoveredRow ? RowHover : Row, 4),
                               Interaction = new ElementInteraction(actions[i], 4)
                           }))
                    {
                        using (ui.OpenElement("name", new ElementOptions
                               {
                                   Text = new ElementText(names[i], NameStyle, Ink)
                               }))
                        {
                        }

                        using (ui.OpenElement("detail", new ElementOptions
                               {
                                   Text = new ElementText(details[i], DetailStyle, Muted)
                               }))
                        {
                        }
                    }
                }
            }
        }
    }
}
