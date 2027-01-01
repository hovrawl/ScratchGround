using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using ScratchGround.Kit;
using ScratchGround.Kit.Analyzers;

namespace ScratchGround.Tests;

public sealed class KitUxAnalyzerTests
{
    private static readonly Lazy<IReadOnlyList<MetadataReference>> References = new(BuildReferences);

    [Fact]
    public async Task Sgkit001_FlagsCyclingPillsAndEnumToStringLabels()
    {
        const string source = """
            using ScratchGround;
            using ScratchGround.Kit;

            public enum ExecMode { WorktreeSafe, Direct }

            public sealed class Scene
            {
                public void Describe(UiBuilder ui, KitTheme theme, ExecMode mode)
                {
                    KitButtons.Pill(ui, "cycle-agent", "agy", "cycle-agent", false, theme);
                    KitButtons.Pill(ui, "mode", mode.ToString(), "toggle-mode", false, theme);
                    KitButtons.Pill(ui, "filter-unread", "Unread", "filter:unread", true, theme);
                }
            }
            """;

        ImmutableArray<Diagnostic> diagnostics = await RunAnalyzerAsync(source);
        Diagnostic[] rules = diagnostics.Where(d => d.Id == KitUxRulesAnalyzer.AvoidCyclingChoiceButtonId).ToArray();
        Assert.Equal(2, rules.Length);
        Assert.All(rules, d => Assert.Equal(DiagnosticSeverity.Warning, d.Severity));
    }

    [Fact]
    public async Task Sgkit002_FlagsIconOnlyButtonWithoutNameAndAllowsNamedOrLabelled()
    {
        const string source = """
            using ScratchGround;
            using ScratchGround.Kit;

            public sealed class Scene
            {
                public void Describe(UiBuilder ui, KitTheme theme)
                {
                    KitButtons.Describe(ui, "bad", new KitButton("search") { Icon = KitIcons.Search }, theme);
                    KitButtons.Describe(ui, "good1", new KitButton("search") { Icon = KitIcons.Search, Name = "Search" }, theme);
                    KitButtons.Describe(ui, "good2", new KitButton("add") { Icon = KitIcons.Plus, Label = "Add" }, theme);
                }
            }
            """;

        ImmutableArray<Diagnostic> diagnostics = await RunAnalyzerAsync(source);
        Diagnostic[] rules = diagnostics.Where(d => d.Id == KitUxRulesAnalyzer.IconOnlyButtonNeedsNameId).ToArray();
        Assert.Single(rules);
        Assert.Equal(DiagnosticSeverity.Warning, rules[0].Severity);
    }

    [Fact]
    public async Task Sgkit003_FlagsStatefulKitObjectsCreatedInDescribe()
    {
        const string source = """
            using ScratchGround;
            using ScratchGround.Kit;

            public sealed class Scene
            {
                private readonly KitOverlays kept = new();

                public void Describe(UiBuilder ui, KitTheme theme)
                {
                    var bad = new KitOverlays();
                    bad.Describe(ui, theme);
                    kept.Describe(ui, theme);
                }
            }
            """;

        ImmutableArray<Diagnostic> diagnostics = await RunAnalyzerAsync(source);
        Diagnostic[] rules = diagnostics.Where(d => d.Id == KitUxRulesAnalyzer.StatefulKitObjectInDescribeId).ToArray();
        Assert.Single(rules);
        Assert.Contains("KitOverlays", rules[0].GetMessage(), StringComparison.Ordinal);
    }

    private static async Task<ImmutableArray<Diagnostic>> RunAnalyzerAsync(string source)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(source);
        CSharpCompilation compilation = CSharpCompilation.Create(
            "KitAnalyzerTest",
            [tree],
            References.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        CompilationWithAnalyzers withAnalyzers = compilation.WithAnalyzers(
            ImmutableArray.Create<DiagnosticAnalyzer>(new KitUxRulesAnalyzer()));
        return await withAnalyzers.GetAnalyzerDiagnosticsAsync();
    }

    private static IReadOnlyList<MetadataReference> BuildReferences()
    {
        var refs = new List<MetadataReference>();
        foreach (string path in ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator))
        {
            refs.Add(MetadataReference.CreateFromFile(path));
        }

        refs.Add(MetadataReference.CreateFromFile(typeof(UiBuilder).Assembly.Location));
        refs.Add(MetadataReference.CreateFromFile(typeof(KitTheme).Assembly.Location));
        return refs;
    }
}
