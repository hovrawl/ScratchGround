using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using ScratchGround.Ui.Analyzers;

namespace ScratchGround.Tests;

public sealed class UiValueAnalyzerTests
{
    private static readonly Lazy<IReadOnlyList<MetadataReference>> References = new(BuildReferences);

    [Fact]
    public async Task Analyzer_FlagsDiscardedElementScopes()
    {
        const string source = """
            using ScratchGround;

            public sealed class Scene
            {
                public void Describe(UiBuilder ui)
                {
                    ui.OpenElement("left");
                    _ = ui.OpenElement();
                    using (ui.OpenElement("ok")) { }
                    using var fine = ui.OpenElement("also-ok");
                }
            }
            """;

        ImmutableArray<Diagnostic> diagnostics = await RunAnalyzerAsync(source);

        Diagnostic[] scopes = diagnostics.Where(d => d.Id == UiValueRulesAnalyzer.ElementScopeNotClosedId).ToArray();
        Assert.Equal(2, scopes.Length);
        Assert.Contains("\"left\"", scopes[0].GetMessage(), StringComparison.Ordinal);
        Assert.All(scopes, d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
    }

    [Fact]
    public async Task Analyzer_AllowsReturnedOrStoredScopes()
    {
        const string source = """
            using System;
            using ScratchGround;

            public sealed class Scene
            {
                public IDisposable Panel(UiBuilder ui) => ui.OpenElement("panel");

                public void Describe(UiBuilder ui)
                {
                    IDisposable scope = ui.OpenElement("manual");
                    scope.Dispose();
                    using (Panel(ui)) { }
                }
            }
            """;

        ImmutableArray<Diagnostic> diagnostics = await RunAnalyzerAsync(source);

        Assert.DoesNotContain(diagnostics, d => d.Id == UiValueRulesAnalyzer.ElementScopeNotClosedId);
    }

    [Fact]
    public async Task Analyzer_FlagsLayoutOptionsOutOfRange()
    {
        const string source = """
            using ScratchGround;

            public sealed class Scene
            {
                public void Describe(UiBuilder ui)
                {
                    var half = ElementSize.Percent(1.5f);
                    var mode = new ElementSize(ElementSizeMode.Percent, -0.25f);
                    var limits = ElementSize.Grow with { Min = 100, Max = 50 };
                    var negative = ElementSize.Fit with { Min = -1 };
                    var layout = new ElementLayout { AspectRatio = -2 };
                    var sides = new ElementPadding(1.5f, 0, 0, 0);
                    var all = ElementPadding.All(-3);

                    var fine = ElementSize.Grow with { Min = 50, Max = 0 };
                    var ok = ElementSize.Percent(0.5f);
                    var square = new ElementLayout { AspectRatio = 1, Sides = ElementPadding.Symmetric(8, 4) };
                }
            }
            """;

        ImmutableArray<Diagnostic> diagnostics = await RunAnalyzerAsync(source);

        Diagnostic[] options = diagnostics.Where(d => d.Id == UiValueRulesAnalyzer.InvalidLayoutOptionId).ToArray();
        Assert.Equal(7, options.Length);
        Assert.All(options, d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
        Assert.Contains(options, d => d.GetMessage().Contains("ElementSize.Percent (1.5)", StringComparison.Ordinal));
        Assert.Contains(options, d => d.GetMessage().Contains("not below Min (100)", StringComparison.Ordinal));
        Assert.Contains(options, d => d.GetMessage().Contains("AspectRatio (-2)", StringComparison.Ordinal));
        Assert.Contains(options, d => d.GetMessage().Contains("ElementPadding Left (1.5)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Analyzer_FlagsConstantValuesThatThrowAtRuntime()
    {
        const string source = """
            using ScratchGround;

            public sealed class Scene
            {
                private static readonly DrawColor Ink = new(1, 1, 1, 1);

                public void Describe(UiBuilder ui)
                {
                    var size = ElementSize.Fixed(-4);
                    var size2 = new ElementSize(ElementSizeMode.Fixed, float.NaN);
                    var border = new ElementBorder(Ink, -1, Radius: -2);
                    var border2 = new ElementBorder(Ink) with { Width = float.PositiveInfinity };
                    var hit = new ElementInteraction("open", -3);
                    var clip = new ElementClip(OffsetY: float.NaN);
                    var floating = new ElementFloating(OffsetX: float.NegativeInfinity);
                    var style = new TextStyle("", 0, 1000);
                    var run = new TextRun(-1, 0, Weight: 0);
                    var turn = ElementTransform.Rotate(float.NaN);
                    var moved = ElementTransform.Scale(2).At(0.5f, float.PositiveInfinity);
                    var made = new ElementTransform(System.Numerics.Matrix3x2.Identity, originX: float.NaN);
                }
            }
            """;

        ImmutableArray<Diagnostic> diagnostics = await RunAnalyzerAsync(source);

        string[] messages = diagnostics
            .Where(d => d.Id == UiValueRulesAnalyzer.InvalidConstantValueId)
            .Select(d => d.GetMessage())
            .ToArray();
        Assert.Contains(messages, m => m.StartsWith("ElementSize.Fixed (-4)", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("ElementSize Fixed value (NaN)", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("ElementBorder Width (-1)", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("ElementBorder Radius (-2)", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("ElementBorder Width (infinity)", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("ElementInteraction Radius (-3)", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("ElementClip OffsetY (NaN)", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("ElementFloating OffsetX (negative infinity)", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("TextStyle Family", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("TextStyle Size (0)", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("TextStyle Weight (1000)", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("TextRun Start (-1)", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("TextRun Length (0)", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("TextRun Weight (0)", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("ElementTransform.Rotate degrees (NaN)", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("ElementTransform.At originY (infinity)", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("ElementTransform originX (NaN)", StringComparison.Ordinal));
        Assert.Equal(17, messages.Length);
    }

    [Fact]
    public async Task Analyzer_AllowsValidAndNonConstantValues()
    {
        const string source = """
            using ScratchGround;

            public sealed class Scene
            {
                private static readonly DrawColor Ink = new(1, 1, 1, 1);

                public void Describe(UiBuilder ui, float width, int weight)
                {
                    var a = ElementSize.Fixed(0);
                    var b = ElementSize.Fixed(width);
                    var c = new ElementSize(ElementSizeMode.Fit, -1);
                    var d = new ElementBorder(Ink, 1, 6);
                    var e = new ElementClip(OffsetY: -20);
                    var f = new ElementFloating(OffsetX: -8, OffsetY: 4);
                    var g = new TextStyle("Segoe UI", 14, weight);
                    var h = new TextRun(0, 3, Weight: 700);
                    var i = ElementTransform.Rotate(-30).Then(ElementTransform.Skew(width, 0)).At(0, 1);
                }
            }
            """;

        ImmutableArray<Diagnostic> diagnostics = await RunAnalyzerAsync(source);

        Assert.Empty(diagnostics);
    }

    private static async Task<ImmutableArray<Diagnostic>> RunAnalyzerAsync(string source)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(source);
        CSharpCompilation compilation = CSharpCompilation.Create(
            "ValueRulesProbe",
            [tree],
            References.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        ImmutableArray<Diagnostic> compileErrors = compilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToImmutableArray();
        Assert.Empty(compileErrors);

        CompilationWithAnalyzers withAnalyzers = compilation.WithAnalyzers(
            ImmutableArray.Create<DiagnosticAnalyzer>(new UiValueRulesAnalyzer()));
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
}
