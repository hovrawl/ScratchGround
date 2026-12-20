using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using ScratchGround.Ui.Analyzers;

namespace ScratchGround.Tests;

public sealed class UiPerformanceAnalyzerTests
{
    private static readonly Lazy<IReadOnlyList<MetadataReference>> References = new(BuildReferences);

    [Fact]
    public async Task Sgui008_FlagsSubtreeTransformsInsideLoopsAndAllowsBatchedApply()
    {
        const string source = """
            using ScratchGround;

            public sealed class Motion
            {
                public ElementFrame Bad(ElementFrame frame, string[] paths)
                {
                    ElementFrame current = frame;
                    foreach (string path in paths)
                    {
                        current = ElementPresentation.TranslateSubtree(current, path, 4, 0);
                    }

                    for (int i = 0; i < paths.Length; i++)
                    {
                        current = ElementPresentation.MapSubtreeToBounds(current, paths[i], new DrawRect(0, 0, 10, 10));
                    }

                    return current;
                }

                public ElementFrame Good(ElementFrame frame, string[] paths)
                {
                    ElementFrame single = ElementPresentation.TranslateSubtree(frame, paths[0], 4, 0);
                    var batch = new SubtreeTransform[paths.Length];
                    for (int i = 0; i < paths.Length; i++)
                    {
                        batch[i] = SubtreeTransform.Translate(paths[i], 4, 0);
                    }

                    return ElementPresentation.Apply(single, batch);
                }
            }
            """;

        ImmutableArray<Diagnostic> diagnostics = await RunAnalyzerAsync(source);
        Diagnostic[] rules = diagnostics.Where(d => d.Id == UiPerformanceRulesAnalyzer.SubtreeTransformInLoopId).ToArray();
        Assert.Equal(2, rules.Length);
        Assert.All(rules, d => Assert.Equal(DiagnosticSeverity.Warning, d.Severity));
        Assert.Contains("TranslateSubtree", rules[0].GetMessage(), StringComparison.Ordinal);
        Assert.Contains("MapSubtreeToBounds", rules[1].GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sgui009_FlagsNewUiBuilderAndCompleteInsideWindowsAndBrowserDescribe()
    {
        const string source = """
            using ScratchGround;

            public sealed class BadWin : WindowsUiWindow
            {
                public BadWin() : base(new WindowsUiHostOptions("Bad", new ScreenPixelRect(0, 0, 100, 100))) { }

                protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout)
                {
                    var local = new UiBuilder();
                    using (local.OpenElement("a")) { }
                    _ = ui.Complete();
                }

                public void OutsideHelper()
                {
                    var standalone = new UiBuilder();
                    using (standalone.OpenElement("ok")) { }
                    _ = standalone.Complete();
                }
            }

            public sealed class BadCanvas : BrowserUiCanvas
            {
                public BadCanvas() : base(new BrowserUiHostOptions("canvas")) { }

                protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout)
                {
                    var local = new UiBuilder();
                    using (ui.OpenElement("root")) { }
                    _ = local.Complete();
                }
            }

            public sealed class GoodWin : WindowsUiWindow
            {
                public GoodWin() : base(new WindowsUiHostOptions("Good", new ScreenPixelRect(0, 0, 100, 100))) { }

                protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout)
                {
                    using (ui.OpenElement("root")) { }
                }
            }
            """;

        ImmutableArray<Diagnostic> diagnostics = await RunAnalyzerAsync(source);
        Diagnostic[] rules = diagnostics.Where(d => d.Id == UiPerformanceRulesAnalyzer.HostDescribeBuilderUsageId).ToArray();
        Assert.Equal(4, rules.Length);
        Assert.All(rules, d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
        Assert.Equal(2, rules.Count(d => d.GetMessage().Contains("BadWin.Describe", StringComparison.Ordinal)));
        Assert.Equal(2, rules.Count(d => d.GetMessage().Contains("BadCanvas.Describe", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Sgui010_FlagsStatefulObjectsInFrameMethodsAndAllowsFieldsAndLazyInit()
    {
        const string source = """
            using System.Collections.Generic;
            using ScratchGround;

            public sealed class BadWin : WindowsUiWindow
            {
                private sealed class StubText : ITextMeasurer
                {
                    public TextSize Measure(string text, TextStyle style) => new(10, 10);
                }

                private readonly TextStyle style = new("Segoe UI", 14);
                private readonly StubText measurer = new();
                private readonly TextEditor retainedEditor = new("ok", new TextStyle("Segoe UI", 14));
                private ClayLayoutAdapter? lazyAdapter;
                private readonly Dictionary<string, ScalarTransition> cached = new();

                public BadWin() : base(new WindowsUiHostOptions("Bad", new ScreenPixelRect(0, 0, 100, 100))) { }

                protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout)
                {
                    var tempEditor = new TextEditor("bad", style);
                    var tempScroll = new ScrollModel();
                    var tempCaret = new CaretBlinkModel();
                    _ = retainedEditor;
                    _ = tempEditor;
                    _ = tempScroll;
                    _ = tempCaret;
                    using (ui.OpenElement("root")) { }
                }

                protected override ElementFrame PresentFrame(ElementFrame arrangedFrame)
                {
                    lazyAdapter ??= new ClayLayoutAdapter(measurer);
                    if (!cached.ContainsKey("k"))
                    {
                        cached.Add("k", new ScalarTransition(0, 0.2, Easing.OutCubic));
                    }

                    using var tempAdapter = new ClayLayoutAdapter(measurer);
                    var tempTransition = new BoundsTransition(new DrawRect(0, 0, 10, 10), 0.2, Easing.OutCubic);
                    _ = tempAdapter;
                    _ = tempTransition;
                    return arrangedFrame;
                }
            }
            """;

        ImmutableArray<Diagnostic> diagnostics = await RunAnalyzerAsync(source);
        Diagnostic[] rules = diagnostics.Where(d => d.Id == UiPerformanceRulesAnalyzer.StatefulObjectInFrameMethodId).ToArray();
        Assert.Equal(5, rules.Length);
        Assert.All(rules, d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
        Assert.Contains(rules, d => d.GetMessage().Contains("TextEditor", StringComparison.Ordinal));
        Assert.Contains(rules, d => d.GetMessage().Contains("ScrollModel", StringComparison.Ordinal));
        Assert.Contains(rules, d => d.GetMessage().Contains("CaretBlinkModel", StringComparison.Ordinal));
        Assert.Contains(rules, d => d.GetMessage().Contains("ClayLayoutAdapter", StringComparison.Ordinal));
        Assert.Contains(rules, d => d.GetMessage().Contains("BoundsTransition", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Sgui011_FlagsBoxedElementScopeAndAllowsStructUsingAndReturn()
    {
        const string source = """
            using System;
            using ScratchGround;

            public sealed class Scopes
            {
                public IDisposable BoxedReturn(UiBuilder ui) => ui.OpenElement("boxed-ret");

                public UiBuilder.ElementScope StructReturn(UiBuilder ui) => ui.OpenElement("struct-ret");

                public void Describe(UiBuilder ui)
                {
                    using (ui.OpenElement("direct")) { }
                    using var localVar = ui.OpenElement("using-var");
                    using (StructReturn(ui)) { }

                    using (IDisposable boxedLocal = ui.OpenElement("boxed-local")) { }
                    object boxedObj = ui.OpenElement("boxed-obj");
                    ((IDisposable)boxedObj).Dispose();
                }
            }
            """;

        ImmutableArray<Diagnostic> diagnostics = await RunAnalyzerAsync(source);
        Diagnostic[] rules = diagnostics.Where(d => d.Id == UiPerformanceRulesAnalyzer.BoxedElementScopeId).ToArray();
        Assert.Equal(3, rules.Length);
        Assert.All(rules, d => Assert.Equal(DiagnosticSeverity.Warning, d.Severity));
    }

    private static async Task<ImmutableArray<Diagnostic>> RunAnalyzerAsync(string source)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(source);
        CSharpCompilation compilation = CSharpCompilation.Create(
            "PerformanceRulesProbe",
            [tree],
            References.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        ImmutableArray<Diagnostic> compileErrors = compilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToImmutableArray();
        Assert.Empty(compileErrors);

        CompilationWithAnalyzers withAnalyzers = compilation.WithAnalyzers(
            ImmutableArray.Create<DiagnosticAnalyzer>(new UiPerformanceRulesAnalyzer()));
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

        foreach (Type type in new[] { typeof(UiBuilder), typeof(WindowsUiWindow), typeof(BrowserUiCanvas) })
        {
            string location = type.Assembly.Location;
            if (File.Exists(location) && seen.Add(location))
            {
                refs.Add(MetadataReference.CreateFromFile(location));
            }
        }

        return refs;
    }
}
