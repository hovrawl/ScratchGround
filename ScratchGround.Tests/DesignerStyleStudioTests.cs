using ScratchGround;
using ScratchGround.Designer;
using ScratchGround.Designer.Style;
using ScratchGround.Style;
using ScratchGround.Tests.Style;

namespace ScratchGround.Tests;

public class DesignerStyleStudioTests
{
    [Fact]
    public void TheStyleStudioIsADockPanelOnTheRightAndDrawsItsGalleryInTheViewport()
    {
        using var scene = new DesignerScene();
        Assert.Equal(DockSide.Right, scene.GetDockSide(DockPanelId.Style));

        scene.Activate("style-toggle");
        Assert.True(scene.ShowStyleStudio);

        var measurer = new StubMeasurer();
        using var layout = new UiLayout(measurer);
        ElementFrame frame = scene.PresentFrame(layout.Arrange(scene.Describe(false, measurer), 1280, 780));
        Assert.True(frame.Commands.OfType<ImageCommand>().Count() > 40, "The gallery draws its frames as images.");
        Assert.Contains(frame.Elements, e => e.Id == "style-num-outlineWidth");
        Assert.Contains(frame.Elements, e => e.Id == "style-row-base");
        Assert.True(scene.StyleGallery.LastViewport.Width > 0);
    }

    [Fact]
    public void FieldsParseClampAndBumpTheRevision()
    {
        var studio = new StyleStudio();
        int revision = studio.Revision;

        Assert.True(studio.TrySetField("outlineWidth", "3.5"));
        Assert.Equal(3.5f, studio.Document.Theme.OutlineWidth);
        Assert.True(studio.Revision > revision);
        Assert.True(studio.IsDirty);

        Assert.True(studio.TrySetField("gloss", "7"));
        Assert.Equal(1f, studio.Document.Theme.Gloss); // clamped to the field's range
        Assert.False(studio.TrySetField("gloss", "shiny"));

        Assert.True(studio.TrySetField(StyleStudio.ColorField(StyleRole.Fire, "base"), "#123456"));
        Assert.Equal("#123456", studio.FieldText(StyleStudio.ColorField(StyleRole.Fire, "base")));
        Assert.True(studio.TrySetField("outline", "abc"));
        Assert.Equal("#AABBCC", studio.FieldText("outline"));
        Assert.False(studio.TrySetField(StyleStudio.ColorField(StyleRole.Fire, "base"), "#12345"));

        int before = studio.Revision;
        Assert.True(studio.TrySetField("outlineWidth", "3.5")); // no change, no new revision
        Assert.Equal(before, studio.Revision);

        studio.Nudge("halftonePeriod", 2);
        Assert.Equal(8f, studio.Document.Theme.Halftone.Period); // a range over 16 steps by whole units
        studio.Nudge("bevel", -100);
        Assert.Equal(0f, studio.Document.Theme.Bevel);
        Assert.All(StyleStudio.FieldIds(), id => Assert.NotEqual(string.Empty, studio.FieldText(id)));
    }

    [Fact]
    public void StylesSaveOpenAndAreFoundBesideTheProject()
    {
        string root = Directory.CreateTempSubdirectory("sgstyle").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, ".git"));
            Directory.CreateDirectory(Path.Combine(root, "bin"));
            File.WriteAllText(Path.Combine(root, "bin", "copy.sgstyle.json"), "{}");

            var studio = new StyleStudio();
            studio.TrySetField("cornerRadius", "20");
            string path = studio.Save(Path.Combine(root, "content", "ui", "game.sgstyle.json"));
            Assert.False(studio.IsDirty);

            IReadOnlyList<string> found = StyleStudio.FindStyleFiles(root);
            Assert.Equal([path], found);

            var other = new StyleStudio();
            Assert.True(other.TryOpen(path, out string? error), error);
            Assert.Equal(20f, other.Document.Theme.CornerRadius);
            Assert.Equal(path, other.FilePath);

            File.WriteAllText(path, "not json");
            Assert.False(other.TryOpen(path, out error));
            Assert.NotNull(error);
            Assert.Equal(20f, other.Document.Theme.CornerRadius); // the open style stays
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TheGalleryRepaintsOnlyWhenTheStyleChanges()
    {
        var studio = new StyleStudio();
        var gallery = new StyleStudioGallery();
        var viewport = new DrawRect(0, 0, 900, 700);
        gallery.Commands(viewport, studio, 1);
        int painted = gallery.FramesPainted;
        Assert.True(painted >= 15);

        gallery.Commands(viewport, studio, 1);
        Assert.Equal(painted, gallery.FramesPainted);

        studio.SelectedRole = StyleRole.Water; // a different role paints its own frames once
        gallery.Commands(viewport, studio, 1);
        int afterRole = gallery.FramesPainted;
        Assert.True(afterRole > painted);

        studio.TrySetField("gloss", "0.4");
        gallery.Commands(viewport, studio, 1);
        Assert.True(gallery.FramesPainted > afterRole);
    }

    [Fact]
    public void LetteringIsDrawnWithTheFontBesideTheStyle()
    {
        string folder = Directory.CreateTempSubdirectory("sgstyle").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "fonts"));
            File.WriteAllBytes(Path.Combine(folder, "fonts", "Fredoka.ttf"), StyleGallery.ReadFont("Fredoka-SemiBold.ttf"));
            StyleDocument document = StyleDocument.Starter with
            {
                Fonts = [new StyleFontEntry("Fredoka", "fonts/Fredoka.ttf", "OFL-1.1")],
                Text = [new StyleGlyphSetEntry("display", "Fredoka", 30, StyleTextLook.Colored, StyleRole.Light),
                        new StyleGlyphSetEntry("label", "Fredoka", 16)],
            };
            string path = Path.Combine(folder, "game.sgstyle.json");
            File.WriteAllText(path, StyleJson.Write(document));

            var studio = new StyleStudio();
            Assert.True(studio.TryOpen(path, out _));
            var gallery = new StyleStudioGallery();
            IReadOnlyList<DrawCommand> commands = gallery.Commands(new DrawRect(0, 0, 1000, 760), studio, 1);
            var noFont = new StyleStudioGallery().Commands(new DrawRect(0, 0, 1000, 760), new StyleStudio(), 1);
            // Baked lettering draws each glyph as an image; without the font the labels are host text.
            Assert.True(commands.OfType<ImageCommand>().Count() > noFont.OfType<ImageCommand>().Count() + 40);

            PixelImage picture = CommandRasterizer.Render(commands, 1000, 760, 1, new DrawColor(0.16f, 0.18f, 0.24f));
            StyleArtefacts.Write("designer-style-studio.png", picture);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private sealed class StubMeasurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape) => Measure(text, style);
    }
}
