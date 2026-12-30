using ScratchGround.Designer;
using ScratchGround.Designer.Preview;
using ScratchGround.Kit;

namespace ScratchGround.Tests;

// The Designer's own controls against WCAG 2.1 AA: text 4.5:1, and the edge of anything you can press or type in
// 3:1 against what it sits on (1.4.11), so a button or field can be told from its panel.
public sealed class DesignerContrastTests
{
    private sealed class Measurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape) => Measure(text, style);
    }

    [Theory]
    [InlineData(1366f, 768f, false)]
    [InlineData(820f, 1180f, false)]
    [InlineData(1366f, 768f, true)]
    [InlineData(820f, 1180f, true)]
    public void ControlEdgesStandOutFromTheirPanels(float width, float height, bool dark)
    {
        using var scene = new DesignerScene { ThemePreference = dark ? KitThemePreference.Dark : KitThemePreference.Light };
        foreach (DockPanelId panel in Enum.GetValues<DockPanelId>())
        {
            scene.ActivateDockPanel(panel);
            CheckEdges(Present(scene, width, height), panel);
        }
    }

    private static void CheckEdges(ElementFrame frame, DockPanelId panel)
    {
        List<string> faint = [];
        foreach (ArrangedElement element in frame.Elements)
        {
            // The preview area takes presses too, but it is a pane, not a control.
            if (element.Options.Interaction is null || element.Options.Border is not { } border ||
                element.Id == PreviewComposer.ViewportElementId || Behind(frame, element) is not { } behind)
            {
                continue;
            }

            double ratio = Contrast(border.Color, behind);
            if (ratio < 3)
            {
                faint.Add($"{panel}: {element.Id} {ratio:0.00}");
            }
        }

        Assert.Empty(faint);
    }

    [Theory]
    [InlineData(1366f, 768f, false)]
    [InlineData(820f, 1180f, false)]
    [InlineData(1366f, 768f, true)]
    [InlineData(820f, 1180f, true)]
    public void TextIsReadableOnWhatItSitsOn(float width, float height, bool dark)
    {
        using var scene = new DesignerScene { ThemePreference = dark ? KitThemePreference.Dark : KitThemePreference.Light };
        foreach (DockPanelId panel in Enum.GetValues<DockPanelId>())
        {
            scene.ActivateDockPanel(panel);
            CheckText(Present(scene, width, height), panel);
        }
    }

    private static void CheckText(ElementFrame frame, DockPanelId panel)
    {
        List<string> faint = [];
        foreach (ArrangedElement element in frame.Elements)
        {
            if (element.Options.Text is not { } text || string.IsNullOrWhiteSpace(text.Content))
            {
                continue;
            }

            DrawColor? behind = element.Options.Background?.Color ?? Behind(frame, element);
            if (behind is { } colour && Contrast(text.Color, colour) is var ratio && ratio < 4.5)
            {
                faint.Add($"{panel}: {element.Id} {ratio:0.00}");
            }
        }

        Assert.Empty(faint);
    }

    // The background of the nearest ancestor that has one.
    private static DrawColor? Behind(ElementFrame frame, ArrangedElement element)
    {
        string path = element.Path;
        for (int slash = path.LastIndexOf('/'); slash > 0; slash = path.LastIndexOf('/'))
        {
            path = path[..slash];
            if (frame.FindElement(path) is { Options.Background: { } background })
            {
                return background.Color;
            }
        }

        return null;
    }

    private static double Contrast(DrawColor a, DrawColor b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(DrawColor c)
    {
        static double Channel(float v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    private static ElementFrame Present(DesignerScene scene, float width, float height)
    {
        var measurer = new Measurer();
        using var layout = new UiLayout(measurer);
        var ui = new UiBuilder { Viewport = new UiViewport(width, height) };
        scene.Describe(ui, true, measurer);
        return scene.PresentFrame(layout.Arrange(ui.Complete(), width, height));
    }
}
