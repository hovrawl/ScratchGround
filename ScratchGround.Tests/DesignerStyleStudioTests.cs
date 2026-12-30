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
        scene.Activate("piece-view:shared");

        var measurer = new StubMeasurer();
        using var layout = new UiLayout(measurer);
        ElementFrame frame = scene.PresentFrame(layout.Arrange(scene.Describe(false, measurer), 1280, 780));
        Assert.True(frame.Commands.OfType<ImageCommand>().Count() > 40, "The gallery draws its frames as images.");
        Assert.Contains(frame.Elements, e => e.Id == "style-num-outlineWidth");
        Assert.Contains(frame.Elements, e => e.Id == "style-row-base");
        Assert.Contains(frame.Elements, e => e.Id == "style-text-add");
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

        // Sliders land on the field's natural steps and stop at the ends of its range.
        studio.SlideTo("halftonePeriod", 0.26f);
        Assert.Equal(8f, studio.Document.Theme.Halftone.Period); // 2 to 24 by whole units
        studio.SlideTo("shadowOffsetY", 0.51f);
        Assert.Equal(0f, studio.Document.Theme.Shadow.OffsetY); // -12 to 12 by whole units
        Assert.Equal((0.5f, 0.5f), studio.SliderPosition("shadowOffsetY")); // both ways from the middle
        studio.SlideTo("gloss", 0.16f);
        Assert.Equal("0.15", studio.FieldText("gloss"));
        studio.SlideTo("bevel", -3);
        Assert.Equal(0f, studio.Document.Theme.Bevel);
        studio.SlideTo("bevel", 3);
        Assert.Equal((1f, 0f), studio.SliderPosition("bevel"));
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

    [Fact]
    public void FontsAreKeptBesideTheStyleAndLetteringCanBeAddedAndChanged()
    {
        string folder = Directory.CreateTempSubdirectory("sgstyle").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "fonts"));
            string fontPath = Path.Combine(folder, "fonts", "Fredoka-SemiBold.ttf");
            File.WriteAllBytes(fontPath, StyleGallery.ReadFont("Fredoka-SemiBold.ttf"));
            File.WriteAllText(Path.Combine(folder, "fonts", "OFL.txt"), "This Font Software is licensed under the SIL Open Font License, Version 1.1.");

            var studio = new StyleStudio();
            Assert.False(studio.AddLettering()); // no font yet
            Assert.False(studio.TryUseFont(fontPath, out string? error)); // not saved yet, so no folder to keep it beside
            Assert.NotNull(error);

            studio.Save(Path.Combine(folder, "game.sgstyle.json"));
            Assert.True(studio.TryUseFont(fontPath, out error), error);
            StyleFontEntry font = Assert.Single(studio.Fonts);
            Assert.Equal(("Fredoka", "fonts/Fredoka-SemiBold.ttf", "OFL-1.1"), (font.Name, font.File, font.License));
            Assert.False(studio.TryUseFont(Path.Combine(folder, "game.sgstyle.json"), out _)); // not a font

            Assert.True(studio.AddLettering());
            Assert.True(studio.AddLettering());
            Assert.Equal(["text", "text2"], studio.Lettering.Select(e => e.Name));
            Assert.True(studio.TrySetField("text:1:name", "banner"));
            Assert.False(studio.TrySetField("text:1:name", "text")); // names stay unique
            Assert.False(studio.TrySetField("text:1:name", "two words"));
            Assert.True(studio.TrySetField("text:1:size", "500"));
            Assert.Equal(160f, studio.Lettering[1].Size);
            studio.CycleLettering(1, "look");
            Assert.Equal(StyleTextLook.Colored, studio.Lettering[1].Look);
            studio.CycleLettering(1, "role");
            Assert.NotEqual(StyleRole.NeutralDark, studio.Lettering[1].Role);
            Assert.Contains("text:1:size", studio.AllFieldIds());
            Assert.Equal("160", studio.FieldText("text:1:size"));
            studio.RemoveLettering(0);
            Assert.Equal("banner", Assert.Single(studio.Lettering).Name);

            studio.Save();
            var reopened = new StyleStudio();
            Assert.True(reopened.TryOpen(studio.FilePath!, out _));
            Assert.Equal("banner", Assert.Single(reopened.Lettering).Name);
            Assert.Equal("Fredoka", StyleStudio.FontName("Fredoka[wdth,wght].ttf"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void AReferencePngIsReadAndShownBesideTheFrames()
    {
        var pixels = new byte[3 * 2 * 4];
        for (int i = 0; i < 6; i++)
        {
            pixels[i * 4] = 40; // blue
            pixels[i * 4 + 1] = 80;
            pixels[i * 4 + 2] = 200; // red
            pixels[i * 4 + 3] = 255;
        }

        byte[] png = Png.Encode(new PixelImage(3, 2, pixels));
        PixelImage read = PngReader.Read(png);
        Assert.Equal((3, 2), (read.Width, read.Height));
        Assert.Equal(pixels, read.Pixels.ToArray());
        Assert.Throws<InvalidDataException>(() => PngReader.Read([1, 2, 3]));

        string folder = Directory.CreateTempSubdirectory("sgstyle").FullName;
        try
        {
            string path = Path.Combine(folder, "reference.png");
            File.WriteAllBytes(path, png);
            var studio = new StyleStudio { ReferencePath = path };
            IReadOnlyList<DrawCommand> commands = new StyleStudioGallery().Commands(new DrawRect(0, 0, 1000, 700), studio, 1);
            Assert.Contains(commands, c => c is ImageCommand { Image.Width: 3 } image && image.Bounds.X > 600);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void SavingBakesTheAtlasBesideTheStyleAsTheBakeCommandWould()
    {
        string folder = Directory.CreateTempSubdirectory("sgstyle").FullName;
        try
        {
            var studio = new StyleStudio();
            Assert.True(studio.BakeOnSave);
            Assert.Null(studio.AtlasPath);
            Assert.Throws<InvalidOperationException>(() => studio.Bake());

            // Nothing until it's asked for: a style can be all pieces.
            Assert.Empty(studio.BakeList);
            studio.AddStorybookFrames();
            int frames = studio.BakeList.Count;
            studio.AddFrame();
            Assert.Equal(frames + 1, studio.BakeList.Count);
            studio.ChangeFrame(frames, StyleRecipeKind.Panel);
            Assert.Equal(StyleRecipeKind.Panel, studio.BakeList[frames].Recipe);
            studio.ChangeFrame(frames, StyleState.Disabled);
            Assert.Equal([StyleState.Normal, StyleState.Pressed, StyleState.Disabled], studio.BakeList[frames].States);
            studio.ChangeFrame(frames, StyleSizeClass.Small);
            Assert.Equal([StyleSizeClass.Small, StyleSizeClass.Medium], studio.BakeList[frames].Sizes);
            studio.ChangeFrame(frames, StyleSizeClass.Medium);
            studio.ChangeFrame(frames, StyleSizeClass.Small); // the last one stays
            Assert.Equal([StyleSizeClass.Small], studio.BakeList[frames].Sizes);
            studio.RemoveFrame(0);
            Assert.Equal(frames, studio.BakeList.Count);

            string path = studio.Save(Path.Combine(folder, "game.sgstyle.json"));
            (string atlasPath, int baked, _) = studio.Bake();
            Assert.Equal(Path.Combine(folder, "game.sgatlas"), atlasPath);
            Assert.Equal(studio.Document.FrameKeys().Count * studio.Document.Scales.Count, baked);
            StyleAtlas atlas = StyleAtlas.Read(File.ReadAllBytes(atlasPath));
            Assert.True(StyleBake.IsCurrent(atlas, File.ReadAllText(path), _ => []));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void AShellCanSayWhereTheRepositoryIsSoStylesBesideTheProjectAreFound()
    {
        string root = Directory.CreateTempSubdirectory("sgrepo").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "content", "ui"));
            File.WriteAllText(Path.Combine(root, "content", "ui", "guild.sgstyle.json"), StyleJson.Write(StyleDocument.Starter));
            using var scene = new DesignerScene();
            Assert.Empty(scene.StyleFiles);
            scene.RepositoryRoot = root;
            Assert.Single(scene.StyleFiles);
            scene.Activate("style-open:0");
            Assert.EndsWith("guild.sgstyle.json", scene.StyleStudio.FilePath, StringComparison.Ordinal);

            scene.StyleStudio.BakeOnSave = false;
            scene.StyleStudio.TrySetField("gloss", "0.5");
            scene.Activate("style-save");
            Assert.False(scene.StyleStudio.IsDirty);
            Assert.False(File.Exists(Path.Combine(root, "content", "ui", "guild.sgatlas")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private sealed class StubMeasurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape) => Measure(text, style);
    }
}
