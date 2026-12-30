using ScratchGround.Designer;
using ScratchGround.Designer.Shell;
using ScratchGround.Kit;
using ScratchGround.Style;

namespace ScratchGround.Tests;

// The Designer's own painted buttons: drawn as pictures in place of the flat fill, and readable where the label sits.
public sealed class DesignerPaintTests
{
    private sealed class Measurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape) => Measure(text, style);
    }

    [Theory]
    [InlineData(KitThemePreference.Light)]
    [InlineData(KitThemePreference.Dark)]
    public void ThePrimaryButtonIsPaintedAndItsLabelIsDrawnOverIt(KitThemePreference preference)
    {
        using var scene = new DesignerScene { ThemePreference = preference };
        ElementFrame frame = Present(scene);
        ArrangedElement design = Assert.Single(frame.Elements, e => e.Id == "btn-design");
        ArrangedElement preview = Assert.Single(frame.Elements, e => e.Id == "btn-preview");
        int[] pictures = [.. Commands(frame, design.Path).Where(i => frame.Commands[i] is ImageCommand)];
        int label = Assert.Single(Commands(frame, design.Path), i => frame.Commands[i] is TextBoxCommand { Text: "Design" });
        Assert.NotEmpty(pictures);
        Assert.True(pictures.Max() < label, "the label is over the painted button");
        Assert.DoesNotContain(Commands(frame, design.Path), i => frame.Commands[i] is RoundedRectangleCommand);
        Assert.DoesNotContain(Commands(frame, preview.Path), i => frame.Commands[i] is ImageCommand);
    }

    [Theory]
    [InlineData(28f)]
    [InlineData(36f)]
    [InlineData(40f)]
    public void LabelsAreReadableOnPaintedButtons(float height)
    {
        foreach (DesignerTheme theme in new[] { DesignerTheme.Light, DesignerTheme.Dark })
        {
            StyleTheme style = (theme.Kit.IsDark ? DesignerPaint.Dark : DesignerPaint.Light) with { Sizes = new StyleSizes(height, height, height) };
            foreach ((StyleRole role, DrawColor ink) in new[] { (StyleRole.Water, theme.Kit.OnAccent), (StyleRole.NeutralDark, theme.Kit.Foreground), (StyleRole.NeutralDark, theme.Kit.Muted) })
            {
                PaintedFrame painted = StylePainter.Paint(new StyleFrameKey(StyleRecipeKind.Button, role, StyleState.Normal, StyleSizeClass.Medium), style, 2);
                int middle = painted.Image.Height / 2, half = 12; // a line of 12 text at 2x
                for (int y = middle - half; y <= middle + half; y++)
                {
                    int at = (y * painted.Image.Width + painted.Image.Width / 2) * 4;
                    ReadOnlySpan<byte> p = painted.Image.Pixels;
                    double ratio = Contrast(ink, new DrawColor(p[at + 2] / 255f, p[at + 1] / 255f, p[at] / 255f));
                    Assert.True(ratio >= 4.5, $"{(theme.Kit.IsDark ? "dark" : "light")} {role} at {height}, row {y - middle}: {ratio:0.00}");
                }
            }
        }
    }

    private static IEnumerable<int> Commands(ElementFrame frame, string path) => Enumerable.Range(0, frame.Commands.Count)
        .Where(i => frame.CommandSources[i].ElementPath is { } source && (source == path || source.StartsWith(path + "/", StringComparison.Ordinal)));

    private static double Contrast(DrawColor a, DrawColor b)
    {
        static double Channel(float v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        static double Luminance(DrawColor c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static ElementFrame Present(DesignerScene scene)
    {
        var measurer = new Measurer();
        using var layout = new UiLayout(measurer, DesignerScene.AspectRenderer);
        var ui = new UiBuilder { Viewport = new UiViewport(1440, 900) };
        scene.Describe(ui, true, measurer);
        return scene.PresentFrame(layout.Arrange(ui.Complete(), 1440, 900));
    }
}
