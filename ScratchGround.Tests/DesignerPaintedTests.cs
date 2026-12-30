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

        // A widget is told of the pointer as a whole, so a part with a look of its own can't go in one.
        scene.Activate("select-node:root/content-row/status-card/status-badge");
        scene.Activate("prop-add-hover");
        scene.Activate("select-node:root/content-row/status-card");
        scene.Activate("widget-make");
        Assert.Null(SceneDocumentMutations.FindNodeByPath(scene.Document, "root/content-row/status-card")!.Widget);
    }

    [Fact]
    public void HoverAndPressedSwapThePieceInThePreviewAndInTheSavedScene()
    {
        using DesignerScene scene = Open();
        PaintWithLooks(scene);
        Assert.Equal(["$hover", "$pressed"], Node(scene).Overrides.Select(look => look.When.StateName));
        ElementFrame frame = Present(scene);
        Assert.Contains(frame.Elements, e => e.Id == "hover-piece");
        Assert.Contains(frame.Elements, e => e.Id == "pressed-piece");
        SceneDocument read = SceneJsonSerializer.Deserialize(SceneJsonSerializer.Serialize(scene.Document)).Document!;
        Assert.Equal(["Slanted", "BigButton", "Slanted"], PaintedPiecesCode.In(read).Select(painted => PaintedPiecesCode.Expression(painted).Split('.', '(')[1]));

        // In the preview, over its text as much as beside it.
        string still = Picture(frame);
        scene.Activate("mode-preview");
        MoveTo(scene, Present(scene), "Overview Card");
        Assert.NotEqual(still, Picture(Present(scene)));

        Assert.True(scene.SaveActiveSceneToProject(), scene.StatusMessage);
        string designer = Directory.GetFiles(root, "*.Designer.cs", SearchOption.AllDirectories).Single(), source = File.ReadAllText(designer);
        Assert.Contains("PaintAspects = [(PressedElementId == \"primary-card\" ? GamePieces.Slanted(ui) : (HoveredElementId == \"primary-card\" ? GamePieces.BigButton(ui) : GamePieces.Slanted(ui)))],", source);
        using CompiledAssemblyHandle handle = RoslynCompileHarness.CompileAndLoad("LooksScene", ("GamePieces.cs", File.ReadAllText(Path.Combine(root, "GamePieces.cs"))),
            ("Scene.Designer.cs", source), ("Scene.cs", File.ReadAllText(designer.Replace(".Designer.cs", ".cs"))));
        Type type = handle.GetRequiredType("Shop." + Path.GetFileName(designer).Replace(".Designer.cs", ""));
        object app = Activator.CreateInstance(type)!;
        var measurer = new Measurer();
        using var layout = new UiLayout(measurer, new StyleAspectRenderer());
        ElementFrame Show()
        {
            var ui = new UiBuilder { Viewport = new UiViewport(640, 420, 2) };
            type.GetMethod("Describe", [typeof(UiBuilder), typeof(ITextLayoutMeasurer)])!.Invoke(app, [ui, measurer]);
            return layout.Arrange(ui.Complete(), 640, 420);
        }

        string Piece() => Show().Elements.First(e => e.Id == "primary-card").Options.PaintAspects.OfType<StylePieceAspect>().Single().Name;
        bool Track(UiInputKind kind, UiPointerKind pointer = UiPointerKind.Mouse, bool over = true)
        {
            ElementFrame shown = Show();
            return (bool)type.GetMethod("TrackPointer")!.Invoke(app, [new UiInputEvent(kind, shown,
                over ? shown.Elements.First(e => e.Id == "primary-card").Path : null, null, 0, 0, 0, PointerKind: pointer)])!;
        }

        Assert.Equal("Slanted", Piece());
        Assert.True(Track(UiInputKind.PointerMoved));
        Assert.Equal("big-button", Piece());
        Assert.False(Track(UiInputKind.PointerMoved));
        Assert.True(Track(UiInputKind.PointerDown));
        Assert.Equal("Slanted", Piece());
        Assert.True(Track(UiInputKind.PointerUp));
        Assert.Equal("big-button", Piece());
        Assert.True(Track(UiInputKind.PointerMoved, over: false));
        Assert.Equal("Slanted", Piece());
        // A finger doesn't leave it hovered.
        Track(UiInputKind.PointerDown, UiPointerKind.Touch);
        Track(UiInputKind.PointerUp, UiPointerKind.Touch);
        Assert.Null(type.GetProperty("HoveredElementId")!.GetValue(app));

        // The project's own window has to pass the pointer on, and is told so.
        Assert.Contains(scene.NoticeTexts, n => n.Contains("TrackPointer(input)"));

        // Without its own piece, there is nothing for the others to take the place of.
        scene.Activate("mode-design");
        scene.Activate("prop-add-press");
        Assert.Equal(["$hover"], Node(scene).Overrides.Select(look => look.When.StateName));
        scene.Activate("painted-toggle");
        Assert.Empty(Node(scene).Overrides);
    }

    [Fact]
    public void AWidgetIsToldOfThePointerWhereItIsUsedAndKeepsItsLooksWhenEdited()
    {
        using DesignerScene scene = Open();
        PaintWithLooks(scene, pressed: false);
        scene.Activate("widget-make");
        scene.Activate("painting-setup-later");
        Assert.Equal("$hover", Node(scene).Widget!.Arguments!["hovered"]);
        string Widget() => File.ReadAllText(Path.Combine(root, "Widgets", "PrimaryCardWidget.cs"));
        Assert.Contains("bool hovered = false)", Widget());
        Assert.Contains("PaintAspects = [(hovered ? GamePieces.BigButton(ui) : GamePieces.Slanted(ui))],", Widget());

        scene.Activate("mode-preview");
        ElementFrame frame = Present(scene);
        string still = Picture(frame);
        MoveTo(scene, frame, "Overview Card");
        Assert.NotEqual(still, Picture(Present(scene)));
        scene.Activate("mode-design");

        // Edited inside, it keeps its hover look and can get a pressed one, which each use then passes on.
        scene.Activate("select-node:root/content-row/primary-card");
        scene.Activate("widget-edit-selected");
        SceneNode inside = scene.Document.RootNodes.Single();
        Assert.Equal("Slanted", inside.Painted?.Piece);
        Assert.Equal("BigButton", PointerLooks.Of(inside, PointerLooks.Hover)?.Painted?.Piece);
        Present(scene);
        scene.Activate("prop-add-press");
        scene.Activate("painted-use:0:0");
        Assert.True(scene.SaveAndCloseWidgetEditor(), scene.StatusMessage);
        Assert.Contains("bool hovered = false, bool pressed = false)", Widget());
        Assert.Contains("PaintAspects = [(pressed ? GamePieces.Slanted(ui) : (hovered ? GamePieces.BigButton(ui) : GamePieces.Slanted(ui)))],", Widget());
        Assert.Equal("$pressed", Node(scene).Widget!.Arguments!["pressed"]);

        Assert.True(scene.SaveActiveSceneToProject(), scene.StatusMessage);
        string designer = Directory.GetFiles(root, "*.Designer.cs", SearchOption.AllDirectories).Single(), source = File.ReadAllText(designer);
        Assert.Contains("hovered: HoveredElementId == \"primary-card\", pressed: PressedElementId == \"primary-card\")", source);
        using CompiledAssemblyHandle handle = RoslynCompileHarness.CompileAndLoad("LooksWidget", ("GamePieces.cs", File.ReadAllText(Path.Combine(root, "GamePieces.cs"))),
            ("W.cs", Widget()), ("Scene.Designer.cs", source), ("Scene.cs", File.ReadAllText(designer.Replace(".Designer.cs", ".cs"))));
    }

    [Fact]
    public void AWindowTheDesignerWritesFollowsThePointerUnlessItsOwnFileTakesTheInput()
    {
        var look = new NodeStateOverride(PointerLooks.When(PointerLooks.Hover), Background: new BackgroundSpec(new DrawColorSpec(1, 0, 0)));
        SceneNode node = new() { Id = "buy", Interaction = new InteractionSpec("buy"), Overrides = [look] };
        var row = new SceneNode { Id = "list", Repeat = new RepeaterBindingSpec("Items", "item"), Children = [node] };
        var document = new SceneDocument { Name = "Till", TargetKind = ViewTargetKind.Window, RootNodes = [node, row] };
        string own = CSharpSceneGenerator.GenerateBundle(document, new CodeGenOptions(ClassName: "TillWindow", EmitAsWindowClass: true, HandlesOwnInput: true)).PrimaryCode;
        string code = CSharpSceneGenerator.GenerateBundle(document, new CodeGenOptions(ClassName: "TillWindow", EmitAsWindowClass: true)).PrimaryCode;
        Assert.Contains("protected override bool OnInput(", code);
        Assert.DoesNotContain("OnInput(", own);
        Assert.Contains("public bool TrackPointer(UiInputEvent input)", own);
        // Each repeated element is its own.
        Assert.Contains("HoveredElementId == $\"buy-{__idx_0}\"", code);
        using CompiledAssemblyHandle handle = RoslynCompileHarness.CompileAndLoad("TillWindow",
            ("Till.cs", CSharpSceneGenerator.GenerateBundle(document with { RootNodes = [node] }, new CodeGenOptions(ClassName: "TillWindow", EmitAsWindowClass: true)).PrimaryCode));
    }

    private static void PaintWithLooks(DesignerScene scene, bool pressed = true)
    {
        scene.Activate("prop-toggle-interaction");
        Present(scene);
        scene.Activate("painted-toggle");
        scene.Activate("painted-use:0:0");
        Present(scene);
        scene.Activate("prop-add-hover");
        Assert.True(scene.IsPiecePickerOpen);
        Assert.Empty(Node(scene).Overrides);
        scene.Activate("painted-use:0:1");
        if (pressed)
        {
            scene.Activate("prop-add-press");
            scene.Activate("painted-use:0:0");
        }
    }

    private void MoveTo(DesignerScene scene, ElementFrame frame, string text)
    {
        ArrangedElement viewport = frame.Elements.First(e => e.Id == PreviewComposer.ViewportElementId);
        DrawRect at = frame.Commands.OfType<TextBoxCommand>().Last(c => c.Text == text && c.Bounds.X >= viewport.Bounds.X && c.Bounds.Right <= viewport.Bounds.Right).Bounds;
        scene.HandleInput(new UiInputEvent(UiInputKind.PointerMoved, frame, viewport.Path, null, at.X + 4, at.Y + 4, clock += 1));
    }

    // Where the piece's slices are drawn from, which is different for each piece.
    private static string Picture(ElementFrame frame)
    {
        DrawRect within = frame.Elements.First(e => e.Id == PreviewComposer.ViewportElementId).Bounds;
        return string.Join("\n", frame.Commands.OfType<ImageCommand>().Where(i => i.Bounds.X >= within.X && i.Bounds.Right <= within.Right && i.Bounds.Y >= within.Y)
            .Select(i => $"{i.Bounds} {System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(i.Image)}"));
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
