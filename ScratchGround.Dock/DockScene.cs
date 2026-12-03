using ScratchGround;

namespace ScratchGround.Dock;

internal sealed class DockScene
{
    private const int TileCapacity = 6;
    private const float Padding = 24;
    private const float Gap = 16;
    private static readonly DrawColor Foreground = new(0.93f, 0.95f, 0.99f);
    private static readonly DrawColor Muted = new(0.66f, 0.72f, 0.82f);
    private static readonly DrawColor TileInk = new(0.07f, 0.09f, 0.12f);
    private static readonly TextStyle HeadingStyle = new("Segoe UI", 22, 600);
    private static readonly TextStyle LabelStyle = new("Segoe UI", 16, 600);
    private static readonly TextStyle DetailStyle = new("Segoe UI", 12);
    private static readonly TextStyle ButtonStyle = new("Segoe UI", 14, 600);
    private static readonly DrawColor Surface = new(0.08f, 0.10f, 0.15f);
    private static readonly (string Id, string Label, string Detail, DrawColor Color)[] Tiles =
    [
        ("inbox", "Inbox", "Latin · café", new(0.30f, 0.62f, 1.00f)),
        ("japanese", "日本語", "ひらがな · 漢字", new(0.40f, 0.80f, 0.55f)),
        ("arabic", "مرحبا بالعالم", "Arabic · العربية", new(1.00f, 0.65f, 0.40f)),
        ("greek", "Ελληνικά", "Greek · Καλημέρα", new(0.80f, 0.60f, 0.95f)),
        ("cyrillic", "Кириллица", "Cyrillic · Привет", new(0.95f, 0.80f, 0.40f)),
        ("emoji", "🙂 🎉", "Emoji · Unicode", new(0.45f, 0.80f, 0.85f))
    ];

    private int itemCount;

    internal int ItemCount => itemCount;

    internal IReadOnlyList<ElementDescription> Describe()
    {
        var ui = new UiBuilder();
        using (ui.OpenElement("panel", new()
               {
                   Layout = new(ElementDirection.Column, Padding, Gap)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow
                   },
                   Background = new(Surface, 20)
               }))
        {
            using (ui.OpenElement("header", new()
                   {
                       Layout = new(ElementDirection.Row, Gap: 12)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Fixed(48)
                       }
                   }))
            {
                Label(ui, "title", "Layout lab", HeadingStyle, Foreground);
                using (ui.OpenElement("header-spacer", new()
                       {
                           Layout = new() { Width = ElementSize.Grow }
                       }))
                {
                }

                Button(ui, "add", "Add", "add", new(0.22f, 0.48f, 0.78f), 76);
                Button(ui, "remove", "Remove", "remove", new(0.34f, 0.44f, 0.56f), 96);
                Button(ui, "reset", "Reset", "reset", new(0.72f, 0.34f, 0.24f), 82);
                Button(ui, "close", "Close", "close", new(0.25f, 0.16f, 0.20f), 82);
            }

            Label(ui, "summary", $"Items: {itemCount} / {TileCapacity} · two rows · multilingual text",
                DetailStyle, Muted, growWidth: true);

            using (ui.OpenElement("tiles", new()
                   {
                       Layout = new(ElementDirection.Column, Gap)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Grow
                       }
                   }))
            {
                for (int row = 0; row < 2; row++)
                {
                    using (ui.OpenElement($"row-{row}", new()
                           {
                               Layout = new(ElementDirection.Row, Gap)
                               {
                                   Width = ElementSize.Grow,
                                   Height = ElementSize.Grow
                               }
                           }))
                    {
                        for (int column = 0; column < 3; column++)
                        {
                            int index = row * 3 + column;
                            (string id, string label, string detail, DrawColor color) = Tiles[index];
                            bool active = index < itemCount;
                            using (ui.OpenElement(id, new()
                                   {
                                       Layout = new(ElementDirection.Column, Padding: 16, Gap: 10)
                                       {
                                           Width = ElementSize.Grow,
                                           Height = ElementSize.Grow
                                       },
                                       Background = active ? new(color, 12) : null
                                   }))
                            {
                                if (active)
                                {
                                    Label(ui, "label", label, LabelStyle, TileInk, growWidth: true);
                                    using (ui.OpenElement("tile-spacer", new()
                                           {
                                               Layout = new() { Height = ElementSize.Grow }
                                           }))
                                    {
                                    }

                                    Label(ui, "detail", detail, DetailStyle, TileInk, growWidth: true);
                                }
                            }
                        }
                    }
                }
            }
        }

        return ui.Complete();
    }

    internal bool Activate(string? action)
    {
        switch (action)
        {
            case "add" when itemCount < TileCapacity:
                itemCount++;
                return true;
            case "remove" when itemCount > 0:
                itemCount--;
                return true;
            case "reset" when itemCount > 0:
                itemCount = 0;
                return true;
            default:
                return false;
        }
    }

    private static void Button(UiBuilder ui, string id, string label, string action, DrawColor color, float width)
    {
        using (ui.OpenElement(id, new()
               {
                   Layout = new(ElementDirection.Column)
                   {
                       Width = ElementSize.Fixed(width),
                       Height = ElementSize.Grow
                   },
                   Background = new(color, 8),
                   Border = new(new(0.8f, 0.9f, 1, 0.3f), 1, 8),
                   Interaction = new(action, 8)
               }))
        {
            Label(ui, "label", label, ButtonStyle, Foreground);
        }
    }

    private static void Label(UiBuilder ui, string id, string content, TextStyle style, DrawColor color,
        bool growWidth = false)
    {
        using (ui.OpenElement(id, new()
               {
                   Layout = new() { Width = growWidth ? ElementSize.Grow : ElementSize.Fit },
                   Text = new(content, style, color)
               }))
        {
        }
    }
}
