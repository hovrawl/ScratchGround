using ScratchGround.Style;

namespace ScratchGround.Tests.Style;

/// <summary>
/// The first component set in the storybook style, drawn from a baked atlas: buttons (primary, secondary, danger),
/// a panel with a slanted header band, tabs, a meter, badges and a speech bubble.
/// </summary>
internal static class StyleGallery
{
    public const float Width = 600, Height = 380;

    public static readonly StyleDocument Document = new(StyleDocument.CurrentVersion, StyleTheme.Storybook, [1, 2],
    [
        new(StyleRecipeKind.Button, StyleRole.AccentGreen, [StyleState.Normal, StyleState.Pressed], [StyleSizeClass.Medium]),
        new(StyleRecipeKind.Button, StyleRole.Water, [StyleState.Normal], [StyleSizeClass.Medium]),
        new(StyleRecipeKind.Button, StyleRole.Fire, [StyleState.Normal, StyleState.Disabled], [StyleSizeClass.Medium]),
        new(StyleRecipeKind.Panel, StyleRole.NeutralDark, [StyleState.Normal], [StyleSizeClass.Medium]),
        new(StyleRecipeKind.Tab, StyleRole.NeutralDark, [StyleState.Normal], [StyleSizeClass.Small]),
        new(StyleRecipeKind.Tab, StyleRole.Water, [StyleState.Selected], [StyleSizeClass.Small]),
        new(StyleRecipeKind.BarBody, StyleRole.NeutralDark, [StyleState.Normal], [StyleSizeClass.Small]),
        new(StyleRecipeKind.BarBody, StyleRole.Fire, [StyleState.Normal], [StyleSizeClass.Small]),
        new(StyleRecipeKind.RoundBadge, StyleRole.Fire, [StyleState.Normal], [StyleSizeClass.Small]),
        new(StyleRecipeKind.DiamondBadge, StyleRole.Light, [StyleState.Normal], [StyleSizeClass.Small]),
        new(StyleRecipeKind.Ribbon, StyleRole.Shadow, [StyleState.Normal], [StyleSizeClass.Medium]),
    ]);

    public static IReadOnlyList<ElementDescription> Describe(StyleAtlas atlas, float scale)
    {
        StyleTheme theme = Document.Theme;
        SlicedFrame F(StyleRecipeKind kind, StyleRole role, StyleState state, StyleSizeClass size) =>
            atlas.TryGetFrame(new StyleFrameKey(kind, role, state, size), scale, out SlicedFrame frame)
                ? frame
                : throw new InvalidOperationException($"{kind} {role} {state} {size} was not baked.");
        IElementPaintAspect[] Frame(StyleRecipeKind kind, StyleRole role, StyleState state, StyleSizeClass size) =>
            [new StyleFrameAspect(F(kind, role, state, size))];

        var ui = new UiBuilder();
        using (ui.OpenElement("root", new()
               {
                   Layout = new ElementLayout(ElementDirection.Column, Padding: 20, Gap: 0)
                   {
                       Width = ElementSize.Fixed(Width), Height = ElementSize.Fixed(Height),
                   },
               }))
        {
            using (ui.OpenElement("panel", new()
                   {
                       Layout = new ElementLayout(ElementDirection.Column, Padding: 0, Gap: 18)
                       {
                           Width = ElementSize.Grow, Height = ElementSize.Grow, Sides = new ElementPadding(0, 16, 0, 16),
                       },
                       PaintAspects = Frame(StyleRecipeKind.Panel, StyleRole.NeutralDark, StyleState.Normal, StyleSizeClass.Medium),
                   }))
            {
                Row(ui, "heading", () =>
                    Leaf(ui, "header", 300, 40, StylePathAspect.FromTheme(StylePathShape.SlantedBand, theme, StyleRole.Water)));
                Row(ui, "buttons", () =>
                {
                    Leaf(ui, "primary", 150, 44, Frame(StyleRecipeKind.Button, StyleRole.AccentGreen, StyleState.Normal, StyleSizeClass.Medium));
                    Leaf(ui, "secondary", 150, 44, Frame(StyleRecipeKind.Button, StyleRole.Water, StyleState.Normal, StyleSizeClass.Medium));
                    Leaf(ui, "danger", 150, 44, Frame(StyleRecipeKind.Button, StyleRole.Fire, StyleState.Normal, StyleSizeClass.Medium));
                });
                Row(ui, "tabs", () =>
                {
                    Leaf(ui, "tab1", 110, 32, Frame(StyleRecipeKind.Tab, StyleRole.Water, StyleState.Selected, StyleSizeClass.Small));
                    Leaf(ui, "tab2", 110, 32, Frame(StyleRecipeKind.Tab, StyleRole.NeutralDark, StyleState.Normal, StyleSizeClass.Small));
                    Leaf(ui, "tab3", 110, 32, Frame(StyleRecipeKind.Tab, StyleRole.NeutralDark, StyleState.Normal, StyleSizeClass.Small));
                    Leaf(ui, "badge", 32, 32, Frame(StyleRecipeKind.RoundBadge, StyleRole.Fire, StyleState.Normal, StyleSizeClass.Small));
                    Leaf(ui, "diamond", 32, 32, Frame(StyleRecipeKind.DiamondBadge, StyleRole.Light, StyleState.Normal, StyleSizeClass.Small));
                });
                Row(ui, "meters", () =>
                {
                    Leaf(ui, "meter", 260, 32, new StyleMeterAspect(
                        F(StyleRecipeKind.BarBody, StyleRole.NeutralDark, StyleState.Normal, StyleSizeClass.Small),
                        F(StyleRecipeKind.BarBody, StyleRole.Fire, StyleState.Normal, StyleSizeClass.Small), 0.62f));
                    Leaf(ui, "ribbon", 200, 44, Frame(StyleRecipeKind.Ribbon, StyleRole.Shadow, StyleState.Normal, StyleSizeClass.Medium));
                });
                Row(ui, "speech", () =>
                {
                    Leaf(ui, "bubble", 260, 78, StylePathAspect.FromTheme(StylePathShape.SpeechBubble, theme, StyleRole.Light)
                        with { Fill = new DrawColor(0.98f, 0.97f, 0.93f) });
                    Leaf(ui, "pressed", 108, 44, Frame(StyleRecipeKind.Button, StyleRole.AccentGreen, StyleState.Pressed, StyleSizeClass.Medium));
                    Leaf(ui, "disabled", 108, 44, Frame(StyleRecipeKind.Button, StyleRole.Fire, StyleState.Disabled, StyleSizeClass.Medium));
                });
            }
        }

        return ui.Complete();
    }

    private static void Row(UiBuilder ui, string id, Action children)
    {
        using (ui.OpenElement(id, new()
               {
                   Layout = new ElementLayout(ElementDirection.Row, Padding: 0, Gap: 16)
                   {
                       Sides = new ElementPadding(24, 0, 24, 0), AlignY = ElementAlign.Center,
                   },
               }))
        {
            children();
        }
    }

    private static void Leaf(UiBuilder ui, string id, float width, float height, params IElementPaintAspect[] aspects)
    {
        using (ui.OpenElement(id, new()
               {
                   Layout = new() { Width = ElementSize.Fixed(width), Height = ElementSize.Fixed(height) },
                   PaintAspects = aspects,
               }))
        {
        }
    }

    private sealed class NoText : ITextMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 8, 16);
    }

    public static PixelImage Render(float scale)
    {
        StyleAtlas atlas = StyleAtlas.Bake(Document);
        using var layout = new UiLayout(new NoText(), new StyleAspectRenderer());
        ElementFrame frame = layout.Arrange(Describe(atlas, scale), Width, Height);
        return CommandRasterizer.Render(frame.Commands, Width, Height, scale, new DrawColor(0.95f, 0.93f, 0.89f));
    }
}
