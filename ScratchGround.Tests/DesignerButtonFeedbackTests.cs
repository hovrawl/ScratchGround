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
        ArrangedElement card = Element(frame, "tpl-card");
        ArrangedElement label = Assert.Single(frame.Elements, e => e.Id == "lbl" && e.Path.StartsWith(card.Path + "/", StringComparison.Ordinal));

        Assert.Equal(Centre(card.Bounds).X, Centre(label.Bounds).X, 0.5f);
        Assert.Equal(Centre(card.Bounds).Y, Centre(label.Bounds).Y, 0.5f);
    }

    [Fact]
    public void TheMouseOverAButtonLightensIt()
    {
        using var scene = new DesignerScene();
        ElementFrame frame = Present(scene);
        ArrangedElement save = Element(frame, "btn-save");
        Assert.Empty(StateLayers(scene, frame, save.Bounds));

        Assert.True(Pointer(scene, frame, UiInputKind.PointerMoved, save.Path, UiPointerKind.Mouse));
        DrawColor hover = Assert.Single(StateLayers(scene, Present(scene), save.Bounds));

        Pointer(scene, frame, UiInputKind.PointerDown, save.Path, UiPointerKind.Mouse);
        DrawColor pressed = Assert.Single(StateLayers(scene, Present(scene), save.Bounds));
        Assert.True(pressed.A > hover.A);
    }

    [Fact]
    public void AFingerDoesNotHoverButATapShowsBriefly()
    {
        using var scene = new DesignerScene { TouchSizes = true };
        Present(scene);
        ElementFrame frame = Present(scene);
        ArrangedElement save = Element(frame, "btn-save");

        Pointer(scene, frame, UiInputKind.PointerMoved, save.Path, UiPointerKind.Touch);
        Assert.Empty(StateLayers(scene, Present(scene), save.Bounds));

        Pointer(scene, frame, UiInputKind.PointerDown, save.Path, UiPointerKind.Touch);
        Pointer(scene, frame, UiInputKind.PointerUp, save.Path, UiPointerKind.Touch, timeStep: 0.05);
        Assert.Single(StateLayers(scene, Present(scene), save.Bounds));
        Assert.True(scene.HasActiveAnimations);

        scene.AdvanceAnimations(clock + 1);
        Assert.Empty(StateLayers(scene, Present(scene), save.Bounds));
        Present(scene);
        Assert.False(scene.HasActiveAnimations);
    }

    [Fact]
    public void AnIconOnlyButtonNamesItselfInTheStatusBar()
    {
        using var scene = new DesignerScene();
        ElementFrame frame = Present(scene);
        ArrangedElement moveDown = Element(frame, "btn-dn");
        Assert.DoesNotContain(frame.Elements, e => e.Id == "lbl" && e.Path.StartsWith(moveDown.Path + "/", StringComparison.Ordinal));
        Assert.Contains(frame.Commands, c => c is PathCommand);

        Pointer(scene, frame, UiInputKind.PointerMoved, moveDown.Path, UiPointerKind.Mouse);
        Assert.Equal("Move down", Element(Present(scene), "status-bar").Options.Text?.Content);
    }

    [Theory]
    [InlineData(1366f, true)]
    [InlineData(820f, false)]
    public void TheTopBarNamesItsButtonsWhenThereIsRoom(float width, bool named)
    {
        using var scene = new DesignerScene();
        ElementFrame frame = Present(scene, width, 1000);
        ArrangedElement save = Element(frame, "btn-save");
        bool hasLabel = frame.Elements.Any(e => e.Id == "lbl" && e.Path.StartsWith(save.Path + "/", StringComparison.Ordinal));
        Assert.Equal(named, hasLabel);
        Assert.True(Element(frame, "top-bar").Bounds.Right <= width);
    }

    [Fact]
    public void AFingerMakesTheControlsBiggerAndAMouseSmallerAgain()
    {
        using var scene = new DesignerScene();
        ElementFrame frame = Present(scene);
        float mouse = Element(frame, "btn-save").Bounds.Height;

        Pointer(scene, frame, UiInputKind.PointerDown, Element(frame, "btn-save").Path, UiPointerKind.Touch);
        Pointer(scene, frame, UiInputKind.PointerUp, Element(frame, "btn-save").Path, UiPointerKind.Touch);
        frame = Present(scene);
        float touch = Element(frame, "btn-save").Bounds.Height;
        Assert.True(touch >= 36 && mouse >= 28 && touch > mouse);

        Pointer(scene, frame, UiInputKind.PointerDown, Element(frame, "btn-save").Path, UiPointerKind.Mouse);
        frame = Present(scene);
        // Not while it is held, or the button would move from under the pointer.
        Assert.Equal(touch, Element(frame, "btn-save").Bounds.Height);
        Pointer(scene, frame, UiInputKind.PointerUp, Element(frame, "btn-save").Path, UiPointerKind.Mouse);
        Assert.Equal(mouse, Element(Present(scene), "btn-save").Bounds.Height);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheSidePanelsFitTheWindowAtEitherSize(bool touch)
    {
        using var scene = new DesignerScene { TouchSizes = true };
        scene.TouchSizes = touch;
        // The first frames measure the panels and fit the artboard; then nothing more is due.
        Present(scene, 1180, 820);
        scene.AdvanceAnimations(1);
        Present(scene, 1180, 820);
        scene.AdvanceAnimations(2);
        ElementFrame frame = Present(scene, 1180, 820);
        Assert.False(scene.HasActiveAnimations);
        // What is inside a panel's body scrolls.
        Assert.All(frame.Elements.Where(e => !e.Path.Contains("-dock-panel-body/", StringComparison.Ordinal)), e => Assert.True(e.Bounds.Bottom <= 820.5f, $"{e.Id} ends at {e.Bounds.Bottom}"));
    }

    [Fact]
    public void OpeningTheShapeStudioLeavesTheSceneSaved()
    {
        using var scene = new DesignerScene();
        Present(scene);
        Assert.False(scene.IsDirty);

        scene.Activate("dock-tab:Shape");
        Present(scene);
        Assert.False(scene.IsDirty);
    }

    private static (float X, float Y) Centre(DrawRect r) => (r.X + r.Width / 2, r.Y + r.Height / 2);

    // Light rounded fills over exactly a button's bounds: the hover and press layers.
    private static List<DrawColor> StateLayers(DesignerScene scene, ElementFrame frame, DrawRect bounds) =>
        frame.Commands.OfType<RoundedRectangleCommand>()
            .Where(c => c.Bounds == bounds && (c.Color == scene.Theme.Kit.Hover || c.Color == scene.Theme.Kit.Press))
            .Select(c => c.Color)
            .ToList();

    private static ElementFrame Present(DesignerScene scene, float width = Width, float height = Height)
    {
        var measurer = new Measurer();
        using var layout = new UiLayout(measurer);
        var ui = new UiBuilder { Viewport = new UiViewport(width, height) };
        scene.Describe(ui, true, measurer);
        return scene.PresentFrame(layout.Arrange(ui.Complete(), width, height));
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
