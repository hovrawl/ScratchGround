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
        StyleAtlas atlas = StyleAtlas.Bake(StyleGallery.Document);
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
        StyleAtlas.Bake(StyleGallery.Document).Write(stream);
    }
}
