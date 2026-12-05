using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using ScratchGround;
using ScratchGround.Designer;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Preview;

namespace ScratchGround.Tests;

public sealed class DesignerTemplatesAndPartialCodeGenTests
{
    [Theory]
    [InlineData(ComponentTemplateKind.Button)]
    [InlineData(ComponentTemplateKind.Card)]
    [InlineData(ComponentTemplateKind.Toolbar)]
    [InlineData(ComponentTemplateKind.InputField)]
    [InlineData(ComponentTemplateKind.DropdownOverlay)]
    [InlineData(ComponentTemplateKind.ModalOverlay)]
    public void EveryComponentTemplateInsertsAndArrangesCleanly(ComponentTemplateKind kind)
    {
        SceneDocument doc = SampleScenes.CreateStarterScene();
        MutationResult inserted = ComponentTemplates.InsertTemplate(doc, kind, "root");

        Assert.True(inserted.Succeeded);
        Assert.Null(inserted.Error);

        // Inserting a second time must also succeed with unique IDs
        MutationResult second = ComponentTemplates.InsertTemplate(inserted.Document, kind, "root");
        Assert.True(second.Succeeded);

        var measurer = new StubMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        using var scene = new DesignerScene(initialDocument: second.Document);
        ElementFrame shellFrame = shellAdapter.Arrange(scene.Describe(false, measurer), 1280, 780);
        scene.PresentFrame(shellFrame);

        Assert.Null(scene.PreviewComposer.LastError);
        Assert.NotNull(scene.PreviewComposer.LastPreviewFrame);
    }

    [Fact]
    public void OverlayTemplatesWireStateOverlayAndRules()
    {
        SceneDocument doc = new()
        {
            Name = "Blank",
            RootNodes = [new SceneNode { Id = "anchor-btn" }]
        };

        MutationResult dropdown = ComponentTemplates.InsertTemplate(doc, ComponentTemplateKind.DropdownOverlay, "anchor-btn");
        Assert.True(dropdown.Succeeded);
        SceneOverlay overlay = Assert.Single(dropdown.Document.Overlays);
        Assert.Equal("anchor-btn", overlay.Anchor.TargetNodeId);
        Assert.Single(dropdown.Document.States);
        Assert.True(dropdown.Document.Rules.Count >= 2);
    }

    [Fact]
    public void PartialSplitCodeGenProducesValidSyntaxAndHooks()
    {
        SceneDocument doc = SampleScenes.CreateStarterScene();
        GeneratedCodeBundle bundle = CSharpSceneGenerator.GenerateBundle(
            doc,
            new CodeGenOptions("MyApp.Views", "Dashboard", IncludeWindowWrapper: true, UsePartialSplit: true));

        Assert.Equal("DashboardScene.Designer.cs", bundle.PrimaryFileName);
        Assert.Equal("DashboardScene.cs", bundle.CompanionFileName);
        Assert.NotNull(bundle.CompanionCode);

        Assert.Contains("public sealed partial class DashboardScene", bundle.PrimaryCode, StringComparison.Ordinal);
        Assert.Contains("partial void OnInitialize();", bundle.PrimaryCode, StringComparison.Ordinal);
        Assert.Contains("partial void OnAfterActivate(string? action, ref bool changed);", bundle.PrimaryCode, StringComparison.Ordinal);
        Assert.DoesNotContain("WindowsUiWindow", bundle.PrimaryCode, StringComparison.Ordinal);

        Assert.Contains("public sealed partial class DashboardScene", bundle.CompanionCode, StringComparison.Ordinal);
        Assert.Contains("public sealed class DashboardWindow : WindowsUiWindow", bundle.CompanionCode, StringComparison.Ordinal);

        AssertNoSyntaxErrors(bundle.PrimaryCode);
        AssertNoSyntaxErrors(bundle.CompanionCode!);
    }

    [Fact]
    public void PartialExportOverwritesDesignerFileAndPreservesUserCompanion()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"sg-designer-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            using var scene = new DesignerScene();
            scene.Activate("code-toggle-partial");

            string targetPath = Path.Combine(tempDir, "DemoScene.cs");
            string designerPath = Path.Combine(tempDir, "DemoScene.Designer.cs");

            scene.ExportCSharpToFile(targetPath);
            Assert.True(File.Exists(designerPath));
            Assert.True(File.Exists(targetPath));

            string customUserCode = "// custom user code that must be preserved";
            File.WriteAllText(targetPath, customUserCode);

            scene.Activate("tpl:Button");
            scene.ExportCSharpToFile(targetPath);

            Assert.Equal(customUserCode, File.ReadAllText(targetPath));
            Assert.Contains("\"button\"", File.ReadAllText(designerPath), StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private static void AssertNoSyntaxErrors(string code)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(code);
        List<Diagnostic> errors = tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.Empty(errors);
    }

    private sealed class StubMeasurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape)
        {
            float raw = string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f;
            if (!shape.Wrap || !float.IsFinite(shape.MaxWidth) || shape.MaxWidth <= 0f)
            {
                return new TextSize(raw, style.Size * 1.35f);
            }

            int lines = Math.Max(1, (int)Math.Ceiling(raw / shape.MaxWidth));
            return new TextSize(Math.Min(raw, shape.MaxWidth), lines * style.Size * 1.35f);
        }
    }
}
