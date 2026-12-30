using ScratchGround.Designer;
using ScratchGround.Designer.Model;
using ScratchGround.Kit;

namespace ScratchGround.Tests;

// Every panel at every size: nothing runs past the page or its panel, and a panel taller than its room scrolls.
public sealed class DesignerPanelFitTests
{
    private sealed class Measurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape)
        {
            TextSize one = Measure(text, style);
            return shape.Wrap && float.IsFinite(shape.MaxWidth) && one.Width > shape.MaxWidth && shape.MaxWidth > 0
                ? new TextSize(shape.MaxWidth, one.Height * MathF.Ceiling(one.Width / shape.MaxWidth))
                : one;
        }
    }

    public static TheoryData<float, float, bool> Sizes => new()
    {
        { 1440, 900, false }, { 1280, 780, false }, { 1180, 820, true }, { 1024, 768, true }, { 900, 700, false },
        { 1024, 1366, true }, { 820, 1180, true }, { 390, 844, true }, { 360, 640, true }
    };

    [Theory]
    [MemberData(nameof(Sizes))]
    public void EveryPanelStaysInsideThePageAndItself(float width, float height, bool touch)
    {
        using var scene = new DesignerScene { TouchSizes = touch };
        List<string> outside = [];
        foreach (DockPanelId panel in Enum.GetValues<DockPanelId>())
        {
            scene.ActivateDockPanel(panel);
            Present(scene, width, height);
            ElementFrame frame = Present(scene, width, height);
            DrawRect status = Element(frame, "status-bar").Bounds;
            Assert.True(status.Bottom <= height + 0.5f, $"{panel}: the page ends at {status.Bottom}");
            foreach (ArrangedElement body in frame.Elements.Where(e => e.Id is "left-dock-panel-body" or "right-dock-panel-body" or "bottom-sheet-body"))
            {
                outside.AddRange(frame.Elements
                    .Where(e => e.Path.StartsWith(body.Path + "/", StringComparison.Ordinal) && e.Bounds.Right > body.Bounds.Right + 0.5f)
                    .Select(e => $"{panel}: {e.Id} ends {e.Bounds.Right - body.Bounds.Right:0} past its panel"));
            }
        }

        Assert.Empty(outside);
    }

    [Theory]
    [InlineData(UiPointerKind.Mouse)]
    [InlineData(UiPointerKind.Touch)]
    public void ATallSidePanelScrollsAndItsHeaderAndTabsStay(UiPointerKind kind)
    {
        using var scene = new DesignerScene { TouchSizes = kind == UiPointerKind.Touch };
        scene.ActivateDockPanel(DockPanelId.Style);
        Present(scene, 1180, 820);
        ElementFrame frame = Present(scene, 1180, 820);
        DrawRect body = Element(frame, "right-dock-panel-body").Bounds;
        DrawRect header = Element(frame, "dock-hdr-row-Style").Bounds, tabs = Element(frame, "right-dock-rail").Bounds;
        string field = Element(frame, "style-row-light").Path;
        if (kind == UiPointerKind.Mouse)
        {
            Assert.True(scene.HandleInput(Input(UiInputKind.PointerWheel, frame, field, body.X + 40, body.Y + 200, kind) with { WheelDelta = -360 }));
        }
        else
        {
            scene.HandleInput(Input(UiInputKind.PointerDown, frame, field, body.X + 40, body.Y + 300, kind));
            scene.HandleInput(Input(UiInputKind.PointerMoved, frame, field, body.X + 40, body.Y + 280, kind));
            scene.HandleInput(Input(UiInputKind.PointerMoved, frame, field, body.X + 40, body.Y + 160, kind));
            scene.HandleInput(Input(UiInputKind.PointerUp, frame, field, body.X + 40, body.Y + 160, kind));
        }

        Assert.Equal(120, scene.PanelScrollOffset(DockSide.Right), 1f);
        frame = Present(scene, 1180, 820);
        Assert.Equal(header, Element(frame, "dock-hdr-row-Style").Bounds);
        Assert.Equal(tabs, Element(frame, "right-dock-rail").Bounds);

        // Another panel starts at its top.
        scene.ActivateDockPanel(DockPanelId.Inspector);
        Present(scene, 1180, 820);
        Assert.Equal(0, scene.PanelScrollOffset(DockSide.Right));
    }

    [Fact]
    public void SelectingOnTheCanvasBringsItsRowIntoView()
    {
        SceneNode[] rows = [.. Enumerable.Range(0, 60).Select(i => new SceneNode { Id = $"item-{i}" })];
        using var scene = new DesignerScene(initialDocument: new SceneDocument
        {
            Name = "Tall",
            RootNodes = [new SceneNode { Id = "root", Children = rows }]
        });
        Present(scene, 1280, 780);
        Assert.Equal(0, scene.PanelScrollOffset(DockSide.Left));

        scene.Activate("select-node:root/item-59");
        Present(scene, 1280, 780);
        ElementFrame frame = Present(scene, 1280, 780);
        DrawRect body = Element(frame, "left-dock-panel-body").Bounds;
        DrawRect row = frame.Elements.First(e => e.Options.Interaction?.Action == "select-node:root/item-59").Bounds;
        Assert.True(row.Y >= body.Y - 0.5f && row.Bottom <= body.Bottom + 0.5f, $"{row} in {body}");
    }

    private static UiInputEvent Input(UiInputKind kind, ElementFrame frame, string path, float x, float y, UiPointerKind pointer) =>
        new(kind, frame, path, null, x, y, 1, PointerKind: pointer);

    private static ArrangedElement Element(ElementFrame frame, string id) => Assert.Single(frame.Elements, e => e.Id == id);

    private static ElementFrame Present(DesignerScene scene, float width, float height)
    {
        var measurer = new Measurer();
        using var layout = new UiLayout(measurer, DesignerScene.AspectRenderer);
        var ui = new UiBuilder { Viewport = new UiViewport(width, height), Appearance = UiAppearance.Light };
        scene.Describe(ui, true, measurer);
        return scene.PresentFrame(layout.Arrange(ui.Complete(), width, height));
    }
}
