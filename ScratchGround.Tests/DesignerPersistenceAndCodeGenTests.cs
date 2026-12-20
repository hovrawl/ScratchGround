using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Persistence;

namespace ScratchGround.Tests;

public sealed class DesignerPersistenceAndCodeGenTests
{
    [Fact]
    public void JsonSerializerRoundTripsStarterSceneWithoutDataLoss()
    {
        SceneDocument original = SampleScenes.CreateStarterScene();

        string json = SceneJsonSerializer.Serialize(original);
        SceneLoadResult loaded = SceneJsonSerializer.Deserialize(json);

        Assert.True(loaded.Succeeded, loaded.Error);
        SceneDocument restored = loaded.Document!;
        Assert.Equal(SceneDocument.CurrentSchemaVersion, restored.SchemaVersion);
        Assert.Equal(original.Name, restored.Name);
        Assert.Equal(original.Artboard, restored.Artboard);
        Assert.Equal(original.RootNodes.Count, restored.RootNodes.Count);
        Assert.Equal(original.Overlays.Count, restored.Overlays.Count);
        Assert.Equal(original.States.Count, restored.States.Count);
        Assert.Equal(original.Rules.Count, restored.Rules.Count);
        Assert.Equal(original.Animations.Count, restored.Animations.Count);
        Assert.Equal("actions-menu", restored.Overlays[0].Id);
        Assert.Equal("menu-pop", restored.Animations[0].Id);
    }

    [Fact]
    public void JsonSerializerRejectsMalformedEmptyAndUnsupportedSchemaFiles()
    {
        Assert.False(SceneJsonSerializer.Deserialize(string.Empty).Succeeded);
        Assert.False(SceneJsonSerializer.Deserialize("{ not valid json").Succeeded);

        SceneLoadResult wrongVersion = SceneJsonSerializer.Deserialize("""
            {
              "schemaVersion": 99,
              "name": "FutureScene",
              "artboard": { "width": 640, "height": 420, "backgroundColor": { "r": 0, "g": 0, "b": 0, "a": 1 } }
            }
            """);
        Assert.False(wrongVersion.Succeeded);
        Assert.Contains("schemaVersion", wrongVersion.Error);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CSharpSceneGeneratorProducesSyntacticallyValidCSharpCode(bool includeWindowWrapper)
    {
        SceneDocument doc = SampleScenes.CreateStarterScene();
        string code = CSharpSceneGenerator.Generate(
            doc,
            new CodeGenOptions("MyApp.Views", "Dashboard", IncludeWindowWrapper: includeWindowWrapper));

        SyntaxTree tree = CSharpSyntaxTree.ParseText(code);
        Diagnostic[] errors = tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        Assert.Empty(errors);

        Assert.Contains("namespace MyApp.Views;", code);
        Assert.Contains("public sealed class DashboardScene", code);
        Assert.Contains("Describe(UiBuilder ui, ITextLayoutMeasurer layout)", code);
        Assert.Contains("DescribeOverlay_actionsMenu()", code);
        Assert.Contains("Activate(string? action", code);
        Assert.Contains("AdvanceAnimations(double elapsedSeconds)", code);
        Assert.Contains("PresentFrame(ElementFrame frame)", code);

        if (includeWindowWrapper)
        {
            Assert.Contains("public sealed class DashboardWindow : WindowsUiWindow", code);
        }
        else
        {
            Assert.DoesNotContain(": WindowsUiWindow", code);
        }
    }

    [Fact]
    public void CSharpSceneGeneratorSanitizesInvalidIdentifiersSafely()
    {
        SceneDocument doc = new()
        {
            Name = "123 My-Cool Scene!",
            States =
            [
                new SceneStateVariable("2nd-flag", StateValueKind.Bool, "false", ["false", "true"]),
                new SceneStateVariable("class", StateValueKind.Enum, "A", ["A", "B"])
            ],
            RootNodes = [new SceneNode { Id = "main" }]
        };

        string code = CSharpSceneGenerator.Generate(doc, new CodeGenOptions("99.my-app", IncludeWindowWrapper: true));

        SyntaxTree tree = CSharpSyntaxTree.ParseText(code);
        Diagnostic[] errors = tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        Assert.Empty(errors);
        Assert.Contains("private bool _2ndFlag = false;", code);
        Assert.Contains("private string @class = \"A\";", code);
    }
}
