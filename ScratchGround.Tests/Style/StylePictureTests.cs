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
}
