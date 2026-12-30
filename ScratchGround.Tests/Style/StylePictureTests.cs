using ScratchGround.Style;

namespace ScratchGround.Tests.Style;

/// <summary>Writes the checkpoint pictures to <c>artifacts/style/</c> and checks they are readable PNGs.</summary>
public sealed class StylePictureTests
{
    [Fact]
    public void WritesTheSixStepButton()
    {
        PixelImage strip = ButtonSteps.Strip();
        string path = StyleArtefacts.Write("button-steps.png", strip);
        Assert.Equal((strip.Width, strip.Height), Png.ReadSize(File.ReadAllBytes(path)));
    }

    [Fact]
    public void WritesTheRecipeContactSheet()
    {
        PixelImage sheet = ContactSheet.EveryRecipe(StyleTheme.Storybook, scale: 1);
        string path = StyleArtefacts.Write("recipes.png", sheet);
        Assert.Equal((sheet.Width, sheet.Height), Png.ReadSize(File.ReadAllBytes(path)));
        File.WriteAllText(Path.Combine(StyleArtefacts.Directory, "starter.sgstyle.json"), StyleJson.Write(StyleDocument.Starter));
    }

    [Fact]
    public void WritesFramesAtFiveSizes()
    {
        StyleAtlas atlas = StyleAtlas.Bake(StyleGallery.Document, StyleGallery.ReadFont);
        (StyleRecipeKind Kind, StyleRole Role, StyleState State, StyleSizeClass Size)[] rows =
        [
            (StyleRecipeKind.Button, StyleRole.AccentGreen, StyleState.Normal, StyleSizeClass.Medium),
            (StyleRecipeKind.Tab, StyleRole.Water, StyleState.Selected, StyleSizeClass.Small),
            (StyleRecipeKind.Ribbon, StyleRole.Shadow, StyleState.Normal, StyleSizeClass.Medium),
            (StyleRecipeKind.BarBody, StyleRole.Fire, StyleState.Normal, StyleSizeClass.Small),
            (StyleRecipeKind.Panel, StyleRole.NeutralDark, StyleState.Normal, StyleSizeClass.Medium),
        ];
        float[] widths = [30, 60, 110, 170, 240];
        const float scale = 2;
        var commands = new List<DrawCommand>();
        float y = 14;
        foreach (var row in rows)
        {
            Assert.True(atlas.TryGetFrame(new StyleFrameKey(row.Kind, row.Role, row.State, row.Size), scale, out SlicedFrame frame));
            float x = 14, rowHeight = 0;
            foreach (float width in widths)
            {
                float height = row.Kind == StyleRecipeKind.Panel ? width * 0.6f : frame.NaturalSize.Height;
                commands.AddRange(frame.Commands(new DrawRect(x, y, width, height)));
                x += width + 16;
                rowHeight = MathF.Max(rowHeight, height);
            }

            y += rowHeight + 18;
        }

        PixelImage sheet = CommandRasterizer.Render(commands, 14 + widths.Sum() + 16 * widths.Length, y, scale,
            new DrawColor(0.95f, 0.93f, 0.89f));
        StyleArtefacts.Write("frames-at-five-sizes.png", sheet);
    }

    [Fact]
    public void WritesTheComponentGallery()
    {
        PixelImage gallery = StyleGallery.Render(scale: 2);
        string path = StyleArtefacts.Write("gallery.png", gallery);
        Assert.Equal((gallery.Width, gallery.Height), Png.ReadSize(File.ReadAllBytes(path)));
        using var stream = File.Create(Path.Combine(StyleArtefacts.Directory, "gallery.sgatlas"));
        StyleAtlas.Bake(StyleGallery.Document, StyleGallery.ReadFont).Write(stream);
    }

    [Fact]
    public void WritesBannersAndNumbers()
    {
        using var font = new StyleFont(StyleGallery.ReadFont("Fredoka-SemiBold.ttf"));
        StyleTheme theme = StyleTheme.Storybook;
        const float scale = 2;
        (string Text, BakedGlyphSet Set)[] lines =
        [
            ("YOUR MOVE", GlyphBaker.Bake(font, "banner", "YOUR MOVE", 40, GlyphStyle.Label(theme) with { OutlineWidth = 4, ShadowOffsetY = 3 }, scale)),
            ("COMPLETE!", GlyphBaker.Bake(font, "complete", "COMPLETE!", 40, GlyphStyle.Colored(theme, StyleRole.Light) with { OutlineWidth = 4, ShadowOffsetY = 3 }, scale)),
            ("Fire  Water  Wind  Shadow", GlyphBaker.Bake(font, "roles", "Fire  Water  Wind  Shadow", 26, GlyphStyle.Colored(theme, StyleRole.Fire), scale)),
            ("0123456789  +1,250  62/100", GlyphBaker.Bake(font, "numbers", "0123456789  +1,250  62/100", 28, GlyphStyle.Colored(theme, StyleRole.Water), scale)),
            ("The quick brown fox jumps over the lazy dog.", GlyphBaker.Bake(font, "label", GlyphBaker.Ascii, 22, GlyphStyle.Label(theme), scale)),
        ];
        var commands = new List<DrawCommand>();
        float y = 20;
        foreach ((string text, BakedGlyphSet set) in lines)
        {
            y += set.Ascent;
            commands.AddRange(StyleText.Commands(set, text, 24, y));
            y += set.Descent + 18;
        }

        PixelImage sheet = CommandRasterizer.Render(commands, 640, y, scale, new DrawColor(0.36f, 0.33f, 0.55f));
        StyleArtefacts.Write("banners-and-numbers.png", sheet);
    }
}
