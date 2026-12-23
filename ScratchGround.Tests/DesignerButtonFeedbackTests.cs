using ScratchGround.Designer;

namespace ScratchGround.Tests;

public sealed class DesignerButtonFeedbackTests
{
    private const float Width = 1366;
    private const float Height = 768;
    private double clock = 1;

    private sealed class Measurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape) => Measure(text, style);
    }

    [Fact]
    public void ButtonLabelsSitInTheMiddleOfTheirButtons()
    {
        using var scene = new DesignerScene();
        ElementFrame frame = Present(scene);
        ArrangedElement save = Element(frame, "btn-save");
        ArrangedElement label = Assert.Single(frame.Elements, e => e.Id == "lbl" && e.Path.StartsWith(save.Path + "/", StringComparison.Ordinal));

        Assert.Equal(Centre(save.Bounds).X, Centre(label.Bounds).X, 0.5f);
        Assert.Equal(Centre(save.Bounds).Y, Centre(label.Bounds).Y, 0.5f);
    }

    [Fact]
    public void TheMouseOverAButtonLightensIt()
    {
        using var scene = new DesignerScene();
        ElementFrame frame = Present(scene);
        ArrangedElement save = Element(frame, "btn-save");
        Assert.Empty(StateLayers(frame, save.Bounds));

        Assert.True(Pointer(scene, frame, UiInputKind.PointerMoved, save.Path, UiPointerKind.Mouse));
        DrawColor hover = Assert.Single(StateLayers(Present(scene), save.Bounds));

        Pointer(scene, frame, UiInputKind.PointerDown, save.Path, UiPointerKind.Mouse);
        DrawColor pressed = Assert.Single(StateLayers(Present(scene), save.Bounds));
        Assert.True(pressed.A > hover.A);
    }

    [Fact]
    public void AFingerDoesNotHoverButATapShowsBriefly()
    {
        using var scene = new DesignerScene();
        ElementFrame frame = Present(scene);
        ArrangedElement save = Element(frame, "btn-save");

        Pointer(scene, frame, UiInputKind.PointerMoved, save.Path, UiPointerKind.Touch);
        Assert.Empty(StateLayers(Present(scene), save.Bounds));

        Pointer(scene, frame, UiInputKind.PointerDown, save.Path, UiPointerKind.Touch);
        Pointer(scene, frame, UiInputKind.PointerUp, save.Path, UiPointerKind.Touch, timeStep: 0.05);
        Assert.Single(StateLayers(Present(scene), save.Bounds));
        Assert.True(scene.HasActiveAnimations);

        scene.AdvanceAnimations(clock + 1);
        Assert.Empty(StateLayers(Present(scene), save.Bounds));
        Assert.False(scene.HasActiveAnimations);
    }

    private static (float X, float Y) Centre(DrawRect r) => (r.X + r.Width / 2, r.Y + r.Height / 2);

    // Light rounded fills over exactly a button's bounds: the hover and press layers.
    private static List<DrawColor> StateLayers(ElementFrame frame, DrawRect bounds) =>
        frame.Commands.OfType<RoundedRectangleCommand>()
            .Where(c => c.Bounds == bounds && c.Color is { R: 1f, G: 1f, B: 1f } && c.Color.A < 0.5f)
            .Select(c => c.Color)
            .ToList();

    private ElementFrame Present(DesignerScene scene)
    {
        var measurer = new Measurer();
        using var layout = new UiLayout(measurer);
        var ui = new UiBuilder { Viewport = new UiViewport(Width, Height) };
        scene.Describe(ui, true, measurer);
        return scene.PresentFrame(layout.Arrange(ui.Complete(), Width, Height));
    }

    private static ArrangedElement Element(ElementFrame frame, string id) =>
        Assert.Single(frame.Elements, e => e.Id == id);

    private bool Pointer(DesignerScene scene, ElementFrame frame, UiInputKind kind, string path, UiPointerKind pointer,
        double timeStep = 1)
    {
        clock += timeStep;
        ArrangedElement element = Assert.Single(frame.Elements, e => e.Path == path);
        (float x, float y) = Centre(element.Bounds);
        return scene.HandleInput(new UiInputEvent(kind, frame, path, null, x, y, clock, PointerKind: pointer));
    }
}
