using ScratchGround;
using ScratchGround.Designer.Project;
using ScratchGround.Style;

namespace ScratchGround.Tests;

/// <summary>What the Designer adds to a project so it draws painted elements.</summary>
public sealed class DesignerPaintingSetupTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("sgsetup").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    private string Write(string path, string text)
    {
        string full = Path.GetFullPath(Path.Combine(root, path));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
        return full;
    }

    private static PaintingSetup Setup(string project) => PaintingSetup.For(ProjectWorkspaceLoader.LoadFromProjectFile(project));

    [Fact]
    public void ThePackageIsAddedAtTheProjectsVersionAndTheRendererWrapsTheOneThere()
    {
        string project = Write("Shop/Shop.csproj",
            "<Project Sdk=\"Microsoft.NET.Sdk\">\r\n  <ItemGroup>\r\n    <!-- <PackageReference Include=\"ScratchGround.Ui\" Version=\"0.1.0\" /> -->\r\n" +
            "    <PackageReference Include=\"ScratchGround.Ui\" Version=\"0.4.1\" />\r\n    <PackageReference Include=\"Other\" Version=\"2.0.0\" />\r\n  </ItemGroup>\r\n</Project>\r\n");
        string window = Write("Shop/MainWindow.cs", """
            using ScratchGround;
            using ScratchGround.Kit;

            namespace Shop;

            // WindowsUiHostOptions are made in three ways here.
            public static class Windows
            {
                public static WindowsUiHostOptions Main(ScreenPixelRect at) => new WindowsUiHostOptions("Shop", at) { AspectRenderer = new KitAspectRenderer() };

                public static WindowsUiHostOptions Tool(ScreenPixelRect at) => new("Tool", at) { LineBreaking = TextLineBreaking.ScratchGround };

                public static WindowsUiHostOptions Card(ScreenPixelRect at)
                {
                    return new WindowsUiHostOptions("Card", at);
                }
            }
            """);
        PaintingSetup setup = Setup(project);
        Assert.Equal(["Shop.csproj: reference ScratchGround.Style 0.4.1", "MainWindow.cs: draw painted pieces"],
            setup.Edits.Select(e => $"{Path.GetFileName(e.Path)}: {e.What}"));
        Assert.Empty(setup.ByHand);
        setup.Apply();

        Assert.Contains("Version=\"0.4.1\" />\r\n    <PackageReference Include=\"ScratchGround.Style\" Version=\"0.4.1\" />\r\n    <PackageReference Include=\"Other\"",
            File.ReadAllText(project));
        string code = File.ReadAllText(window);
        Assert.Contains("using ScratchGround.Kit;\nusing ScratchGround.Style;\n", code.ReplaceLineEndings("\n"));
        Assert.Contains("{ AspectRenderer = new StyleAspectRenderer(new KitAspectRenderer()) }", code);
        Assert.Contains("new(\"Tool\", at) { AspectRenderer = new StyleAspectRenderer(), LineBreaking", code);
        Assert.Contains("new WindowsUiHostOptions(\"Card\", at) { AspectRenderer = new StyleAspectRenderer() };", code);
        using (RoslynCompileHarness.CompileAndLoad("SetUp", ("MainWindow.cs", code)))
        {
        }

        Assert.True(Setup(project).Ready); // nothing more to do, and nothing added twice
        Assert.Throws<IOException>(setup.Apply);
    }

    [Fact]
    public void ACopyOfTheRepositoryIsReferencedBesideTheOneThereAndAHostElsewhereIsNamed()
    {
        string project = Write("Shop.Core/Shop.Core.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <ProjectReference Include="..\external\ScratchGround\ScratchGround.Ui.Core\ScratchGround.Ui.Core.csproj" />
              </ItemGroup>
            </Project>
            """);
        PaintingSetup setup = Setup(project);
        Assert.Contains("..\\external\\ScratchGround\\ScratchGround.Style\\ScratchGround.Style.csproj", Assert.Single(setup.Edits).After);
        Assert.Contains("StyleAspectRenderer", Assert.Single(setup.ByHand));

        // An old copy without it can't be referenced.
        Write("external/ScratchGround/ScratchGround.Ui.Core/ScratchGround.Ui.Core.csproj", "<Project />");
        Assert.Empty(Setup(project).Edits);
        Assert.Equal(2, Setup(project).ByHand.Count);

        // A project whose library has it already needs only the renderer.
        string app = Write("Shop/Shop.csproj", """<Project><ItemGroup><ProjectReference Include="../Shop.Core/Shop.Core.csproj" /></ItemGroup></Project>""");
        Write("Shop/Canvas.cs", """public class Canvas() : BrowserUiHost(new BrowserUiHostOptions("app") { AspectRenderer = AppScene.Renderer });""");
        File.WriteAllText(project, """<Project><ItemGroup><PackageReference Include="ScratchGround.Style" Version="1.0.0" /></ItemGroup></Project>""");
        Assert.StartsWith("using ScratchGround.Style;", Assert.Single(Setup(app).Edits).After);
        Assert.Contains("AspectRenderer = new StyleAspectRenderer(AppScene.Renderer) }", Setup(app).Edits[0].After);
    }

    [Fact]
    public void VersionsKeptInOnePlaceGetItThere()
    {
        string project = Write("Shop/Shop.csproj", """<Project><ItemGroup><PackageReference Include="ScratchGround.Kit" /></ItemGroup></Project>""");
        string versions = Write("Directory.Packages.props", """<Project><ItemGroup><PackageVersion Include="ScratchGround.Kit" Version="0.5.0" /></ItemGroup></Project>""");
        Write("Shop/App.cs", "var options = new BrowserUiHostOptions(\"app\");");
        PaintingSetup setup = Setup(project);
        Assert.Equal([project, versions, Path.Combine(root, "Shop", "App.cs")], setup.Edits.Select(e => e.Path));
        Assert.Contains("<PackageReference Include=\"ScratchGround.Style\" />", setup.Edits[0].After);
        Assert.Contains("<PackageVersion Include=\"ScratchGround.Style\" Version=\"0.5.0\" />", setup.Edits[1].After);
        setup.Apply();
        Assert.True(Setup(project).Ready);
    }

    [Fact]
    public void TheRendererAddsToAnother()
    {
        var measurer = new RoslynCompileHarness.StubTextMeasurer();
        var icon = new ScratchGround.Kit.KitIconAspect(ScratchGround.Kit.KitIcons.Check, new DrawColor(1, 1, 1));
        var pieces = new StylePieces([ScratchGround.Designer.Style.PieceTemplates.All[0]], StyleDocument.Starter.Theme);
        var ui = new UiBuilder();
        using (ui.OpenElement("both", new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Fixed(80), Height = ElementSize.Fixed(40) },
            PaintAspects = [new StylePieceAspect(pieces, "Box"), icon]
        })) { }
        using var layout = new UiLayout(measurer, new StyleAspectRenderer(new ScratchGround.Kit.KitAspectRenderer()));
        ElementFrame frame = layout.Arrange(ui.Complete(), 200, 200);
        Assert.IsType<ImageCommand>(frame.Commands[0]);
        Assert.Contains(frame.Commands, c => c is PathCommand or LineSegmentCommand);
    }
}
