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
}
