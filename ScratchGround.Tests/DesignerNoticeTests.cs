using ScratchGround.Designer;
using ScratchGround.Kit;

namespace ScratchGround.Tests;

// File and network work shows as a loader while it blocks, and its results as notices at the top right.
public sealed class DesignerNoticeTests
{
    private const float Width = 1366;
    private const float Height = 768;

    private sealed class Measurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape) => Measure(text, style);
    }

    [Fact]
    public void ANoticeShowsAtTheTopRightAndGoesBySelf()
    {
        using var scene = new DesignerScene();
        scene.AdvanceAnimations(10);
        scene.Notify("Saved 'card.sgscene.json'.");
        ElementFrame frame = Present(scene);

        ArrangedElement notice = Assert.Single(frame.Elements, e => e.Id.StartsWith("notice-", StringComparison.Ordinal));
        Assert.True(notice.Bounds.Right > Width - 20);
        Assert.True(notice.Bounds.Y > Element(frame, "top-bar").Bounds.Bottom);
        Assert.Equal("Saved 'card.sgscene.json'.", Inside(frame, notice, "text").Options.Text?.Content);
        Assert.NotEqual("Saved 'card.sgscene.json'.", Element(frame, "status-bar").Options.Text?.Content);
        Assert.True(scene.HasActiveAnimations);

        // Its time starts at the first frame after it is posted, not at the scene's last frame.
        scene.AdvanceAnimations(11);
        scene.AdvanceAnimations(13);
        Assert.Single(scene.NoticeTexts);
        scene.AdvanceAnimations(15.5);
        Assert.Empty(scene.NoticeTexts);
        Assert.DoesNotContain(Present(scene).Elements, e => e.Id == "kit-notices");
        Assert.False(scene.HasActiveAnimations);
    }

    [Fact]
    public void TappingANoticeDismissesIt()
    {
        using var scene = new DesignerScene();
        scene.Notify("Opened hovrawl/example@main.");
        ElementFrame frame = Present(scene);
        ArrangedElement notice = Assert.Single(frame.Elements, e => e.Options.Interaction?.Action?.StartsWith(KitNotices.DismissAction, StringComparison.Ordinal) == true);

        scene.Activate(notice.Options.Interaction!.Value.Action);
        Assert.Empty(scene.NoticeTexts);
    }

    [Fact]
    public void ErrorsStayLongerAndTheSameMessageDoesNotStack()
    {
        using var scene = new DesignerScene();
        scene.Notify("Saved.");
        scene.Notify("Saved.");
        scene.Notify("Couldn't reach GitHub.", isError: true);
        Assert.Equal(["Saved.", "Couldn't reach GitHub."], scene.NoticeTexts);

        scene.AdvanceAnimations(1);
        scene.AdvanceAnimations(6);
        Assert.Equal(["Couldn't reach GitHub."], scene.NoticeTexts);
    }

    [Fact]
    public void BlockingWorkCoversTheDesignerWithALoader()
    {
        using var scene = new DesignerScene();
        ElementFrame before = Present(scene);
        ArrangedElement open = Element(before, "btn-open");

        scene.ShowBusy("Copied 30 of 50 files from hovrawl/passenger-scratch…");
        ElementFrame frame = Present(scene);
        ArrangedElement loader = Element(frame, "kit-loader");
        Assert.Equal(0, loader.Bounds.X, 0.5f);
        Assert.Equal(Width, loader.Bounds.Width, 0.5f);
        Assert.Equal(Height, loader.Bounds.Height, 0.5f);
        Assert.Equal("Copied 30 of 50 files from hovrawl/passenger-scratch…", Inside(frame, loader, "text").Options.Text?.Content);
        Assert.Contains(frame.Commands, c => c is PathCommand { Stroke: not null, Figures: [{ Segments: [ArcToSegment] }] });
        Assert.True(scene.HasActiveAnimations);

        // Nothing underneath reacts until the work ends.
        (float x, float y) = (open.Bounds.X + open.Bounds.Width / 2, open.Bounds.Y + open.Bounds.Height / 2);
        Assert.False(scene.HandleInput(new UiInputEvent(UiInputKind.PointerMoved, frame, open.Path, null, x, y, 1, PointerKind: UiPointerKind.Mouse)));

        scene.EndBusy();
        Assert.DoesNotContain(Present(scene).Elements, e => e.Id == "kit-loader");
        Assert.True(scene.HandleInput(new UiInputEvent(UiInputKind.PointerMoved, frame, open.Path, null, x, y, 2, PointerKind: UiPointerKind.Mouse)));
    }

    [Fact]
    public void TheLoaderAndNoticesFitOnAPhone()
    {
        using var scene = new DesignerScene { TouchSizes = true };
        scene.Notify("Opened hovrawl/passenger-scratch@main. Save writes into the project here; Commit sends it to GitHub.");
        scene.ShowBusy("Reading hovrawl/passenger-scratch@main…");
        ElementFrame frame = Present(scene, 390, 844);

        ArrangedElement notice = Assert.Single(frame.Elements, e => e.Id.StartsWith("notice-", StringComparison.Ordinal));
        Assert.True(notice.Bounds.X >= 0 && notice.Bounds.Right <= 390);
        ArrangedElement card = Inside(frame, Element(frame, "kit-loader"), "card");
        Assert.True(card.Bounds.X >= 0 && card.Bounds.Right <= 390);
        Assert.DoesNotContain(frame.FindOverflow(), o => o.Elements.Any(e =>
            e.Path.Contains("notice", StringComparison.Ordinal) || e.Path.Contains("loader", StringComparison.Ordinal)));
    }

    private static ArrangedElement Inside(ElementFrame frame, ArrangedElement parent, string id) =>
        frame.Elements.First(e => e.Id == id && e.Path.StartsWith(parent.Path + "/", StringComparison.Ordinal));

    private static ElementFrame Present(DesignerScene scene, float width = Width, float height = Height)
    {
        var measurer = new Measurer();
        using var layout = new UiLayout(measurer, DesignerScene.AspectRenderer);
        var ui = new UiBuilder { Viewport = new UiViewport(width, height) };
        scene.Describe(ui, true, measurer);
        return scene.PresentFrame(layout.Arrange(ui.Complete(), width, height));
    }

    private static ArrangedElement Element(ElementFrame frame, string id) =>
        Assert.Single(frame.Elements, e => e.Id == id);
}
