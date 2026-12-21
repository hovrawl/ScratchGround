using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using ScratchGround;
using ScratchGround.Designer;
using ScratchGround.Ui.Analyzers;

namespace ScratchGround.Tests;

public sealed class UiLayoutAnalyzerTests
{
    private static readonly Lazy<IReadOnlyList<MetadataReference>> References = new(BuildReferences);

    [Fact]
    public async Task Analyzer_FlagsWrappedGrowText_InsideRow_AcrossHelperMethods()
    {
        const string source = """
            using ScratchGround;

            public sealed class BadScene
            {
                private static readonly TextStyle Body = new("Segoe UI", 12, 400);
                private static readonly DrawColor Ink = new(1, 1, 1, 1);

                public void Describe(UiBuilder ui)
                {
                    using (ui.OpenElement("workspace", new ElementOptions
                    {
                        Layout = new ElementLayout(ElementDirection.Row)
                        {
                            Width = ElementSize.Grow,
                            Height = ElementSize.Grow
                        }
                    }))
                    {
                        DescribePanel(ui);
                    }
                }

                private void DescribePanel(UiBuilder ui)
                {
                    using (ui.OpenElement("panel", new ElementOptions
                    {
                        Layout = new ElementLayout(ElementDirection.Column, Padding: 10)
                        {
                            Width = ElementSize.Fixed(300),
                            Height = ElementSize.Grow
                        }
                    }))
                    {
                        DescribeEmpty(ui);
                    }
                }

                private void DescribeEmpty(UiBuilder ui)
                {
                    using (ui.OpenElement("proj-empty", new ElementOptions
                    {
                        Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fixed(54) },
                        Text = new ElementText("Hello wrapped text", Body, Ink, Wrap: true)
                    })) { }
                }
            }
            """;

        ImmutableArray<Diagnostic> diagnostics = await RunAnalyzerAsync(source);

        // SGUI001 is retired in 0.3.0: wrapped text lays out under any ancestor, so the rule is off by default.
        Assert.DoesNotContain(diagnostics, d => d.Id == UiLayoutRulesAnalyzer.WrappedTextAncestorId);
    }

    [Fact]
    public async Task Analyzer_AllowsWrappedFixedText_InsideRow_AndWrappedGrowText_InsideColumnChain()
    {
        const string source = """
            using ScratchGround;

            public sealed class GoodScene
            {
                private static readonly TextStyle Body = new("Segoe UI", 12, 400);
                private static readonly DrawColor Ink = new(1, 1, 1, 1);

                public void DescribeRowWithFixedWrapped(UiBuilder ui)
                {
                    using (ui.OpenElement("row", new ElementOptions
                    {
                        Layout = new ElementLayout(ElementDirection.Row)
                        {
                            Width = ElementSize.Grow,
                            Height = ElementSize.Grow
                        }
                    }))
                    {
                        using (ui.OpenElement("ok-fixed", new ElementOptions
                        {
                            Layout = new ElementLayout { Width = ElementSize.Fixed(280), Height = ElementSize.Fixed(54) },
                            Text = new ElementText("Wrapped with fixed width", Body, Ink, Wrap: true)
                        })) { }
                    }
                }

                public void DescribeCleanColumnChain(UiBuilder ui)
                {
                    using (ui.OpenElement("col", new ElementOptions
                    {
                        Layout = new ElementLayout(ElementDirection.Column, Padding: 8)
                        {
                            Width = ElementSize.Grow,
                            Height = ElementSize.Grow
                        }
                    }))
                    {
                        using (ui.OpenElement("ok-grow", new ElementOptions
                        {
                            Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fit },
                            Text = new ElementText("Wrapped in clean column chain", Body, Ink, Wrap: true)
                        })) { }
                    }
                }
            }
            """;

        ImmutableArray<Diagnostic> diagnostics = await RunAnalyzerAsync(source);
        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Analyzer_FlagsNonLeafText_InteractiveIdentity_DuplicateSibling_AndInvalidGeometry()
    {
        const string source = """
            using ScratchGround;

            public sealed class MultiRuleScene
            {
                private static readonly TextStyle Body = new("Segoe UI", 12, 400);
                private static readonly DrawColor Ink = new(1, 1, 1, 1);

                public void Describe(UiBuilder ui)
                {
                    using (ui.OpenElement("root", new ElementOptions
                    {
                        Layout = new ElementLayout(ElementDirection.Column, Padding: 4.5f, Gap: -2)
                        {
                            Width = ElementSize.Grow,
                            Height = ElementSize.Grow
                        }
                    }))
                    {
                        using (ui.OpenElement("parent-text", new ElementOptions
                        {
                            Text = new ElementText("Not a leaf", Body, Ink)
                        }))
                        {
                            using (ui.OpenElement("child")) { }
                        }

                        using (ui.OpenElement(options: new ElementOptions
                        {
                            Interaction = new ElementInteraction("click-me")
                        })) { }

                        using (ui.OpenElement("empty-action", new ElementOptions
                        {
                            Interaction = new ElementInteraction("   ")
                        })) { }

                        using (ui.OpenElement("dup")) { }
                        using (ui.OpenElement("dup")) { }

                        using (ui.OpenElement("narrow-wrap", new ElementOptions
                        {
                            Layout = new ElementLayout(ElementDirection.Column, Padding: 20)
                            {
                                Width = ElementSize.Fixed(30)
                            },
                            Text = new ElementText("Too narrow", Body, Ink, Wrap: true)
                        })) { }
                    }
                }
            }
            """;

        ImmutableArray<Diagnostic> diagnostics = await RunAnalyzerAsync(source);

        Assert.Contains(diagnostics, d => d.Id == UiLayoutRulesAnalyzer.TextElementHasChildrenId);
        Assert.Equal(2, diagnostics.Count(d => d.Id == UiLayoutRulesAnalyzer.InteractiveElementIdentityId));
        Assert.Contains(diagnostics, d => d.Id == UiLayoutRulesAnalyzer.DuplicateSiblingId);
        Assert.Equal(3, diagnostics.Count(d => d.Id == UiLayoutRulesAnalyzer.InvalidLayoutGeometryId));
    }

    [Fact]
    public void DesignerScene_AllPanelsAndModes_ArrangeCleanlyThroughUiLayout()
    {
        var measurer = new StubShapedTextMeasurer();
        using var adapter = new UiLayout(measurer);
        using var scene = new DesignerScene();

        // 1. Default Design mode (Inspector with selected node)
        AssertArranges(adapter, scene, measurer, "Design/Inspector");

        // 2. Preview mode
        scene.Activate("mode-preview");
        AssertArranges(adapter, scene, measurer, "Preview");

        // 3. Project panel (empty workspace — regression for NotSupportedException crash)
        scene.Activate("project-toggle");
        AssertArranges(adapter, scene, measurer, "ProjectPanel/Empty");

        // 4. Project panel (loaded with real ScratchGround.Dock.csproj)
        string dockProj = FindRepoFile("Apps", "ScratchGround.Dock", "ScratchGround.Dock.csproj");
        Assert.True(scene.OpenProject(dockProj));
        AssertArranges(adapter, scene, measurer, "ProjectPanel/Loaded");

        // 5. Widget Toolbox panel (empty & loaded)
        scene.Activate("toolbox-toggle");
        AssertArranges(adapter, scene, measurer, "ToolboxPanel/Loaded");

        // 6. Code Export panel
        scene.Activate("code-toggle");
        AssertArranges(adapter, scene, measurer, "CodeExportPanel");

        // 7. Animation Studio panel
        scene.Activate("studio-toggle");
        AssertArranges(adapter, scene, measurer, "AnimationStudioPanel");

        // 8. Shape Studio panel
        scene.Activate("shape-toggle");
        AssertArranges(adapter, scene, measurer, "ShapeStudioPanel");

        // 9. Fresh scene with empty toolbox (regression for tb-empty wrapped Grow text)
        using var freshScene = new DesignerScene();
        freshScene.Activate("toolbox-toggle");
        AssertArranges(adapter, freshScene, measurer, "ToolboxPanel/Empty");
    }

    [Fact]
    public async Task Analyzer_Flags_Parameterized_Wrapped_Label_Helper_And_Allows_Wrap_Fixed_Guard()
    {
        const string source = """
            using ScratchGround;

            public sealed class ParameterizedHelperScene
            {
                private static readonly TextStyle Body = new("Segoe UI", 12);
                private static readonly DrawColor Ink = new(1, 1, 1);

                public void Describe(UiBuilder ui)
                {
                    using (ui.OpenElement("content", new ElementOptions
                    {
                        Layout = new ElementLayout(ElementDirection.Row) { Width = ElementSize.Grow }
                    }))
                    {
                        UnsafeLabel(ui, "bad", "wraps under row", growWidth: true, wrap: true);
                        SafeLabel(ui, "good", "fixed when wrapped", growWidth: true, wrap: true);
                        UnsafeLabel(ui, "not-wrapped", "single line", growWidth: true, wrap: false);
                    }
                }

                private static void UnsafeLabel(UiBuilder ui, string id, string text, bool growWidth = false, bool wrap = false)
                {
                    using (ui.OpenElement(id, new ElementOptions
                    {
                        Layout = new ElementLayout { Width = growWidth ? ElementSize.Grow : ElementSize.Fit },
                        Text = new ElementText(text, Body, Ink, wrap)
                    })) { }
                }

                private static void SafeLabel(UiBuilder ui, string id, string text, bool growWidth = false, bool wrap = false)
                {
                    using (ui.OpenElement(id, new ElementOptions
                    {
                        Layout = new ElementLayout
                        {
                            Width = wrap ? ElementSize.Fixed(198) : growWidth ? ElementSize.Grow : ElementSize.Fit
                        },
                        Text = new ElementText(text, Body, Ink, wrap)
                    })) { }
                }
            }
            """;

        ImmutableArray<Diagnostic> diagnostics = await RunAnalyzerAsync(source);
        // SGUI001 is retired in 0.3.0, so even the label under a row is not reported.
        Assert.DoesNotContain(diagnostics, d => d.Id == UiLayoutRulesAnalyzer.WrappedTextAncestorId);
    }

    [Fact]
    public void VisualiserScene_With_RuntimePanel_Open_Arranges_Without_Layout_Exceptions()
    {
        var measurer = new StubShapedTextMeasurer();
        using var adapter = new UiLayout(measurer);
        using var scene = new ScratchGround.Visualiser.VisualiserScene(textMeasurer: measurer);

        scene.Activate("toggle-real-panel");
        IReadOnlyList<ElementDescription> roots = scene.Describe(maximized: false);
        ElementFrame frame = adapter.Arrange(roots, 1280f, 820f);
        Assert.True(frame.Elements.Count > 0);
    }

    private static void AssertArranges(UiLayout adapter, DesignerScene scene, ITextLayoutMeasurer measurer, string label)
    {
        IReadOnlyList<ElementDescription> roots = scene.Describe(isMaximized: false, measurer);
        ElementFrame frame = adapter.Arrange(roots, 1280f, 820f);
        Assert.True(frame.Elements.Count > 0, $"Panel '{label}' produced no arranged elements.");
    }

    private static string FindRepoFile(params string[] parts)
    {
        string dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            if (File.Exists(Path.Combine(dir, "ScratchGround.slnx")))
            {
                return Path.Combine([dir, .. parts]);
            }

            dir = Path.GetDirectoryName(dir) ?? string.Empty;
        }

        throw new DirectoryNotFoundException("Could not locate ScratchGround.slnx.");
    }

    private static async Task<ImmutableArray<Diagnostic>> RunAnalyzerAsync(string source)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview));
        CSharpCompilation compilation = CSharpCompilation.Create(
            "AnalyzerTestAssembly",
            [tree],
            References.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        ImmutableArray<Diagnostic> compileErrors = compilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToImmutableArray();
        Assert.Empty(compileErrors);

        CompilationWithAnalyzers withAnalyzers = compilation.WithAnalyzers(
            ImmutableArray.Create<DiagnosticAnalyzer>(new UiLayoutRulesAnalyzer()));
        return await withAnalyzers.GetAnalyzerDiagnosticsAsync();
    }

    private static IReadOnlyList<MetadataReference> BuildReferences()
    {
        var refs = new List<MetadataReference>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string tpa)
        {
            foreach (string path in tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                if (File.Exists(path) && seen.Add(path))
                {
                    refs.Add(MetadataReference.CreateFromFile(path));
                }
            }
        }

        string uiLocation = typeof(UiBuilder).Assembly.Location;
        if (File.Exists(uiLocation) && seen.Add(uiLocation))
        {
            refs.Add(MetadataReference.CreateFromFile(uiLocation));
        }

        return refs;
    }

    private sealed class StubShapedTextMeasurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string content, TextStyle style) =>
            new(MathF.Max(8f, content.Length * style.Size * 0.5f), style.Size * 1.3f);

        public TextSize Measure(string content, TextStyle style, TextShape shape)
        {
            float maxWidth = shape.MaxWidth;
            float charWidth = MathF.Max(4f, style.Size * 0.5f);
            float rawWidth = content.Length * charWidth;
            int lines = Math.Max(1, (int)MathF.Ceiling(rawWidth / MathF.Max(1f, maxWidth)));
            return new(MathF.Min(rawWidth, maxWidth), lines * style.Size * 1.3f);
        }
    }
}
