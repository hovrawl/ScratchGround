using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using ScratchGround;
using ScratchGround.Designer;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Persistence;
using ScratchGround.Designer.Widgets;

namespace ScratchGround.Tests;

public sealed class DesignerWidgetToolboxTests
{
    private const string SampleWidgetSource = """
        using ScratchGround;

        namespace Contoso.App.Widgets;

        public static class AppWidgets
        {
            [UiWidget("Status Pill", Category = "Indicators", Description = "Shows a status badge.")]
            public static void StatusPill(UiBuilder ui, string id, string text = "Ready", bool active = true)
            {
                using (ui.OpenElement(id, new ElementOptions())) { }
            }

            [ScratchGround.UiWidgetAttribute("Metric Tile", Category = "Dashboard")]
            public static void MetricTile(UiBuilder ui, string label = "CPU", int value = 42)
            {
                using (ui.OpenElement("metric", new ElementOptions())) { }
            }

            public static void NotAWidget(UiBuilder ui) { }
        }
        """;

    [Fact]
    public void ScannerDiscoversUiWidgetMethodsMetadataAndParameters()
    {
        IReadOnlyList<WidgetDescriptor> widgets = WidgetCatalogScanner.ScanSource(SampleWidgetSource, "AppWidgets.cs");

        Assert.Equal(2, widgets.Count);

        WidgetDescriptor pill = widgets[0];
        Assert.Equal("Status Pill", pill.DisplayName);
        Assert.Equal("Indicators", pill.Category);
        Assert.Equal("Shows a status badge.", pill.Description);
        Assert.Equal("Contoso.App.Widgets", pill.Namespace);
        Assert.Equal("AppWidgets", pill.DeclaringTypeName);
        Assert.Equal("StatusPill", pill.MethodName);
        Assert.True(pill.AcceptsUiBuilder);
        Assert.True(pill.AcceptsId);
        Assert.Equal(2, pill.Parameters.Count);
        Assert.Equal("text", pill.Parameters[0].Name);
        Assert.Equal("\"Ready\"", pill.Parameters[0].DefaultValueLiteral);
        Assert.Equal("active", pill.Parameters[1].Name);
        Assert.Equal("true", pill.Parameters[1].DefaultValueLiteral);

        WidgetDescriptor tile = widgets[1];
        Assert.Equal("Metric Tile", tile.DisplayName);
        Assert.Equal("Dashboard", tile.Category);
        Assert.True(tile.AcceptsUiBuilder);
        Assert.False(tile.AcceptsId);
        Assert.Equal(2, tile.Parameters.Count);
    }

    [Fact]
    public void ScannerReadsDirectoryAndDesignerInsertsWidgetWithValidCSharpCodegen()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"sg-widgets-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string csPath = Path.Combine(tempDir, "AppWidgets.cs");
            File.WriteAllText(csPath, SampleWidgetSource);

            using var scene = new DesignerScene();
            int count = scene.ScanWidgetsFromPath(csPath);
            Assert.Equal(2, count);

            WidgetDescriptor pill = scene.DiscoveredWidgets.Single(w => w.MethodName == "StatusPill");
            Assert.True(scene.InsertDiscoveredWidget(pill.Id));

            // JSON round-trip preserves WidgetInvocationSpec
            string json = SceneJsonSerializer.Serialize(scene.Document);
            SceneLoadResult loaded = SceneJsonSerializer.Deserialize(json);
            Assert.True(loaded.Succeeded);

            // Live preview renders without error
            var measurer = new StubMeasurer();
            using var shellAdapter = new ClayLayoutAdapter(measurer);
            ElementFrame shellFrame = shellAdapter.Arrange(scene.Describe(false, measurer), 1280, 780);
            ElementFrame presented = scene.PresentFrame(shellFrame);
            Assert.Null(scene.PreviewComposer.LastError);
            Assert.Contains(presented.Commands, c => c is TextBoxCommand tb && tb.Text.Contains("[Widget] Status Pill", StringComparison.Ordinal));

            // C# codegen emits using directive and exact widget call
            string generated = CSharpSceneGenerator.Generate(
                loaded.Document!,
                new CodeGenOptions("MyApp.Views", "WidgetHost"));
            Assert.Contains("using Contoso.App.Widgets;", generated, StringComparison.Ordinal);
            Assert.Contains("AppWidgets.StatusPill(ui, \"status-pill\", text: \"Ready\", active: true);", generated, StringComparison.Ordinal);

            SyntaxTree tree = CSharpSyntaxTree.ParseText(generated);
            List<Diagnostic> errors = tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
            Assert.Empty(errors);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private sealed class StubMeasurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape) => Measure(text, style);
    }
}
