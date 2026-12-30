using ScratchGround.Designer;
using ScratchGround.Designer.Shell;
using ScratchGround.Kit;
using ScratchGround.Style;

namespace ScratchGround.Tests;

// The Designer's painted buttons: drawn as pictures in place of the flat fill, and readable where the label sits.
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
    public void EveryButtonIsPaintedAndItsLabelIsDrawnOverIt(KitThemePreference preference)
    {
        using var scene = new DesignerScene { ThemePreference = preference };
        ElementFrame frame = Present(scene);
        foreach ((string id, string text) in new[] { ("btn-design", "Design"), ("btn-preview", "Preview"), ("btn-dir", "Column"), ("tog-bg", "Fill") })
        {
            ArrangedElement button = Assert.Single(frame.Elements, e => e.Id == id);
            int[] pictures = [.. Commands(frame, button.Path).Where(i => frame.Commands[i] is ImageCommand)];
            int label = Assert.Single(Commands(frame, button.Path), i => frame.Commands[i] is TextBoxCommand box && box.Text == text);
            Assert.NotEmpty(pictures);
            Assert.True(pictures.Max() < label, $"{id}'s label is over its picture");
            Assert.DoesNotContain(Commands(frame, button.Path), i => frame.Commands[i] is RoundedRectangleCommand or RoundedBorderCommand);
        }
    }

    [Theory]
    [InlineData(28f)]
    [InlineData(44f)]
    [InlineData(36f)]
    [InlineData(40f)]
    public void LabelsAreReadableOnPaintedButtons(float height)
    {
        foreach (DesignerTheme theme in new[] { DesignerTheme.Light, DesignerTheme.Dark })
        {
            KitTheme kit = theme.Kit;
            foreach ((DrawColor fill, DrawColor ink) in new[]
                { (kit.Accent, kit.OnAccent), (kit.Button, kit.Foreground), (kit.Button, kit.Muted) })
            {
                foreach (bool on in new[] { false, true })
                {
                    SlicedFrame frame = new DesignerPaint().Button(fill, kit.ControlBorder, height, 5, on, 2).Frame;
                    PixelImage upper = frame.Piece(1)!, lower = frame.Piece(7)!;
                    int middle = frame.Height / 2, half = height > 40 ? 32 : 12;
                    for (int y = middle - half; y <= middle + half; y++) // at 2x: a line of 12 text, or a recent project's two lines
                    {
                        DrawColor behind = y < upper.Height ? Pixel(upper, y) : y == upper.Height ? Pixel(frame.Piece(4)!, 0) : Pixel(lower, y - upper.Height - 1);
                        double ratio = Contrast(ink, behind);
                        Assert.True(ratio >= 4.5, $"{(kit.IsDark ? "dark" : "light")}, on {on}, at {height}, row {y - middle}: {ratio:0.00}");
                    }
                }
            }
        }
    }

    private static DrawColor Pixel(PixelImage image, int y)
    {
        int at = (y * image.Width + image.Width / 2) * 4;
        return new DrawColor(image.Pixels[at + 2] / 255f, image.Pixels[at + 1] / 255f, image.Pixels[at] / 255f);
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
