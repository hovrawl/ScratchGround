using ScratchGround;
using ScratchGround.Designer;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Persistence;
using ScratchGround.Designer.Preview;
using ScratchGround.Designer.Style;
using ScratchGround.Style;

namespace ScratchGround.Tests;

/// <summary>Elements painted with a style's own pieces: picked from a popup, drawn on the canvas and written as C#.</summary>
public sealed class DesignerPaintedTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("sgpainted").FullName;
    private double clock;

    public DesignerPaintedTests()
    {
        File.WriteAllText(Path.Combine(root, "Shop.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup>
              <ItemGroup><PackageReference Include="ScratchGround.Ui" Version="1.0.0" /></ItemGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(root, "game.sgstyle.json"), StyleJson.Write(StyleDocument.Starter with
        {
            Frames = [],
            Pieces = [PieceTemplates.All.First(p => p.Name == "Slanted"), PieceTemplates.All[1] with { Name = "big-button" }]
        }));
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private DesignerScene Open()
    {
        var scene = new DesignerScene();
        Assert.True(scene.OpenProject(Path.Combine(root, "Shop.csproj")));
        scene.Activate("project-new-scene");
        scene.ActivateDockPanel(DockPanelId.Inspector);
        scene.Activate("select-node:root/content-row/primary-card");
        return scene;
    }

    [Fact]
    public void APieceIsPickedFromAPopupOfPicturesAndDrawnOnTheCanvas()
    {
        using DesignerScene scene = Open();
        ElementFrame frame = Present(scene);
        scene.Activate("painted-toggle");
        Assert.True(scene.IsPiecePickerOpen);
        frame = Present(scene);
        ArrangedElement tile = frame.Elements.First(e => e.Options.Interaction?.Action == "painted-use:0:0");
        Assert.Contains(frame.Commands.OfType<ImageCommand>(), c => c.Bounds.X >= tile.Bounds.X - 2 && c.Bounds.Right <= tile.Bounds.Right + 2 &&
            c.Bounds.Y >= tile.Bounds.Y - 2 && c.Bounds.Bottom <= tile.Bounds.Bottom + 2);

        // Pressing a tile isn't a press on the canvas under it, and a press elsewhere closes the popup.
        scene.HandleInput(new UiInputEvent(UiInputKind.PointerDown, frame, tile.Path, null, tile.Bounds.X + 5, tile.Bounds.Y + 5, clock += 1));
        Assert.True(scene.IsPiecePickerOpen);
        scene.Activate("painted-use:0:0");
        Assert.False(scene.IsPiecePickerOpen);
        SceneNode node = Node(scene);
        Assert.Equal(new PaintedSpec("game", "Slanted"), node.Painted);
        Assert.Null(node.Background);

        // The canvas draws it where the element is, before the text over it.
        frame = Present(scene);
        ArrangedElement viewport = frame.Elements.First(e => e.Id == PreviewComposer.ViewportElementId);
        int picture = IndexIn(frame, viewport.Bounds, c => c is ImageCommand);
        int text = IndexIn(frame, viewport.Bounds, c => c is TextBoxCommand { Text: var t } && t == node.Children[0].Text!.Content);
        Assert.True(picture >= 0 && picture < text, $"{picture} {text}");
        Assert.Contains(frame.Elements, e => e.Id == "painted-edit");

        // It goes to the Style panel to be edited, a rename there is followed, and a scene file keeps it.
        scene.Activate("painted-edit");
        Assert.True(scene.ShowPieces);
        Assert.Equal("Slanted", scene.StyleStudio.Piece?.Name);
        SceneDocument read = SceneJsonSerializer.Deserialize(SceneJsonSerializer.Serialize(scene.Document)).Document!;
        Assert.Equal("Slanted", PaintedPiecesCode.In(read).Single().Piece);

        scene.Activate("dock-tab:Inspector");
        scene.Activate("painted-toggle");
        Assert.Null(Node(scene).Painted);
    }

    [Fact]
    public void SavingTheSceneWritesTheClassItsPiecesComeFromAndItCompiles()
    {
        using DesignerScene scene = Open();
        Present(scene);
        scene.Activate("painted-use:0:1");
        Assert.True(scene.SaveActiveSceneToProject(), scene.StatusMessage);
        // The project can't draw it yet: the Designer asks once, and changes nothing until told to.
        Assert.NotNull(scene.SetupOffer);
        string project = Path.Combine(root, "Shop.csproj");
        Assert.DoesNotContain("ScratchGround.Style", File.ReadAllText(project));
        Assert.Contains(Present(scene).Elements, e => e.Options.Interaction?.Action == "painting-setup-add");
        scene.Activate("painting-setup-later");
        Assert.True(scene.SaveActiveSceneToProject());
        Assert.Null(scene.SetupOffer);
        Assert.Contains(Present(scene).Elements, e => e.Id == "painted-setup");
        scene.Activate("painting-setup");
        scene.Activate("painting-setup-add");
        Assert.Contains("Include=\"ScratchGround.Style\" Version=\"1.0.0\"", File.ReadAllText(project));
        string pieces = File.ReadAllText(Path.Combine(root, "GamePieces.cs"));
        string designer = Directory.GetFiles(root, "*.Designer.cs", SearchOption.AllDirectories).Single();
        string source = File.ReadAllText(designer);
        Assert.Contains("PaintAspects = [GamePieces.BigButton(ui)],", source);

        using CompiledAssemblyHandle handle = RoslynCompileHarness.CompileAndLoad("PaintedScene",
            ("GamePieces.cs", pieces), ("Scene.Designer.cs", source), ("Scene.cs", File.ReadAllText(designer.Replace(".Designer.cs", ".cs"))));
        Type type = handle.GetRequiredType("Shop." + Path.GetFileName(designer).Replace(".Designer.cs", ""));
        var measurer = new Measurer();
        var ui = new UiBuilder { Viewport = new UiViewport(640, 420, 2) };
        type.GetMethod("Describe", [typeof(UiBuilder), typeof(ITextLayoutMeasurer)])!.Invoke(Activator.CreateInstance(type), [ui, measurer]);
        using var layout = new UiLayout(measurer, new StyleAspectRenderer());
        ElementFrame drawn = layout.Arrange(ui.Complete(), 640, 420);
        Assert.Contains(drawn.Commands, c => c is ImageCommand);

        // The class follows its style when that is saved again, and a file of someone's own is left alone.
        scene.Activate("painted-edit");
        scene.StyleStudio.TrySetField("piece:width", "180");
        scene.Activate("style-save");
        Assert.Contains("\"width\": 180", File.ReadAllText(Path.Combine(root, "GamePieces.cs")));
        File.WriteAllText(Path.Combine(root, "GamePieces.cs"), "// mine");
        scene.StyleStudio.TrySetField("piece:width", "190");
        scene.Activate("style-save");
        Assert.Equal("// mine", File.ReadAllText(Path.Combine(root, "GamePieces.cs")));
    }

    [Fact]
    public void AnElementIsSavedAsAWidgetWhoseTextsAreItsOwnInEachUse()
    {
        using DesignerScene scene = Open();
        Present(scene);
        scene.Activate("painted-use:0:0");
        ElementFrame before = Present(scene);
        scene.Activate("widget-make");
        scene.Activate("painting-setup-later");
        SceneNode use = Node(scene);
        Assert.Equal("PrimaryCard", use.Widget?.MethodName);
        string[] texts = [.. use.Widget!.Arguments!.Keys];
        Assert.Equal(["cardHeading", "cardBody"], texts);

        // It looks as it did, painted and all, and says something else when told to.
        Assert.Equal(Drawn(before), Drawn(Present(scene)));
        scene.ApplyInspectorField("widget-arg:cardHeading", "Shop \"open\"");
        Assert.Equal("\"Shop \\\"open\\\"\"", Node(scene).Widget!.Arguments!["cardHeading"]);
        Assert.Contains("Shop \"open\"", Drawn(Present(scene)));
        Assert.True(scene.SaveActiveSceneToProject(), scene.StatusMessage);

        string Widget() => File.ReadAllText(Path.Combine(root, "Widgets", "PrimaryCardWidget.cs"));
        void Compiles()
        {
            string designer = Directory.GetFiles(root, "*.Designer.cs", SearchOption.AllDirectories).Single();
            using CompiledAssemblyHandle handle = RoslynCompileHarness.CompileAndLoad("WidgetScene", ("GamePieces.cs", File.ReadAllText(Path.Combine(root, "GamePieces.cs"))),
                ("W.cs", Widget()), ("Scene.Designer.cs", File.ReadAllText(designer)), ("Scene.cs", File.ReadAllText(designer.Replace(".Designer.cs", ".cs"))));
        }

        Compiles();

        // Edited in the Designer and saved, it still takes its id and its texts.
        scene.Activate("select-node:root/content-row/primary-card");
        scene.Activate("widget-edit-selected");
        Assert.Contains(PaintedPiecesCode.In(scene.Document), painted => painted.Piece == "Slanted");
        scene.Activate("prop-cycle-alignx");
        scene.Activate("widget-save-close");
        Assert.Contains("ui.OpenElement(id,", Widget());
        Assert.Contains("new ElementText(cardHeading,", Widget());
        Assert.Contains("GamePieces.Slanted(ui)", Widget());
        Compiles();

        // What depends on the scene can't leave it.
        scene.Activate("select-node:root/content-row/status-card");
        scene.Activate("prop-add-hover");
        scene.Activate("widget-make");
        Assert.Null(SceneDocumentMutations.FindNodeByPath(scene.Document, "root/content-row/status-card")!.Widget);
    }

    private static string Drawn(ElementFrame frame)
    {
        DrawRect within = frame.Elements.First(e => e.Id == PreviewComposer.ViewportElementId).Bounds;
        return string.Join("\n", frame.Commands.Select(c => c switch
        {
            TextBoxCommand t when t.Bounds.X >= within.X && t.Bounds.Right <= within.Right && t.Bounds.Y >= within.Y => $"{t.Text} {t.Bounds}",
            ImageCommand i when i.Bounds.X >= within.X && i.Bounds.Right <= within.Right && i.Bounds.Y >= within.Y => $"image {i.Bounds}",
            _ => null
        }).OfType<string>());
    }

    [Fact]
    public void NamesBecomeDifferentMembersThatFindTheirPieceAgain()
    {
        StylePiece box = PieceTemplates.All[0];
        StylePiece[] pieces = [box with { Name = "my panel" }, box with { Name = "My-Panel" }, box with { Name = "2x" }, box with { Name = "All" }, box with { Name = "!" }];
        Assert.Equal(["MyPanel", "MyPanel2", "_2x", "AllPiece", "Piece"], PaintedPiecesCode.Members(pieces).Select(m => m.Member));
        var source = new PieceSource("game", null, pieces, new StylePieces(pieces, StyleDocument.Starter.Theme));
        Assert.All(PaintedPiecesCode.Members(pieces), m => Assert.Same(m.Piece, source.Find(m.Member)));
        Assert.Equal("AppStylePieces", PaintedPiecesCode.ClassName("style"));
    }

    private static SceneNode Node(DesignerScene scene) =>
        SceneDocumentMutations.FindNodeByPath(scene.Document, "root/content-row/primary-card")!;

    private static int IndexIn(ElementFrame frame, DrawRect within, Func<DrawCommand, bool> match)
    {
        for (int i = 0; i < frame.Commands.Count; i++)
        {
            DrawRect? at = frame.Commands[i] switch { ImageCommand c => c.Bounds, TextBoxCommand c => c.Bounds, _ => null };
            if (at is { } bounds && bounds.X >= within.X && bounds.Right <= within.Right && bounds.Y >= within.Y && match(frame.Commands[i]))
            {
                return i;
            }
        }

        return -1;
    }

    private static ElementFrame Present(DesignerScene scene)
    {
        var measurer = new Measurer();
        using var layout = new UiLayout(measurer, new ScratchGround.Designer.Shell.DesignerAspectRenderer());
        var ui = new UiBuilder { Viewport = new UiViewport(1440, 900) };
        scene.Describe(ui, true, measurer);
        return scene.PresentFrame(layout.Arrange(ui.Complete(), 1440, 900));
    }

    private sealed class Measurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new((text?.Length ?? 0) * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape) => Measure(text, style);
    }
}
