using System.Diagnostics;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.Text;

namespace IpadCompile;

/// <summary>One problem, as the compiler tells it: where, which rule, what.</summary>
public sealed record Problem(string Severity, string Id, string File, int Line, int Column, string Message)
{
    public override string ToString() => $"{File}({Line},{Column}): {Severity} {Id}: {Message}";
}

/// <summary>A compiled assembly. <paramref name="Reused"/> says nothing it depends on had changed.</summary>
public sealed record CompiledAssembly(string Name, byte[] Pe, byte[] Pdb, bool Reused);

public sealed record BuildResult(
    bool Succeeded, IReadOnlyList<CompiledAssembly> Assemblies, IReadOnlyList<Problem> Problems,
    IReadOnlyList<string> Unsupported, IReadOnlyDictionary<string, double> Milliseconds);

/// <summary>
/// C# projects to assemblies with Roslyn in this process: source generators, analyzers, and only the projects that an
/// edit reaches. Keeps the last compilation of each project, so an edit parses one file again and not all of them.
/// </summary>
/// <param name="framework">The .NET reference assemblies.</param>
/// <param name="host">The assemblies the previewing app already runs (ScratchGround.Ui.Core and so on), by name.</param>
public sealed class Compiler(
    IReadOnlyList<MetadataReference> framework,
    IReadOnlyDictionary<string, MetadataReference> host,
    IReadOnlyList<ISourceGenerator> generators,
    IReadOnlyList<DiagnosticAnalyzer> analyzers)
{
    private const string Usings =
        """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Net.Http;
        global using System.Threading;
        global using System.Threading.Tasks;
        """;

    private sealed class State
    {
        public required ProjectModel Model;
        public required CSharpCompilation Compilation;
        public readonly Dictionary<string, (string Text, SyntaxTree Tree)> Trees = new(StringComparer.Ordinal);
        public GeneratorDriver? Driver;
        public CompiledAssembly? Output;
        public byte[]? Surface;
        public MetadataReference? Reference;
        public IReadOnlyList<Problem> Problems = [];
    }

    /// <summary>Builds the app with a place to stop before each statement. See <see cref="DebugWeaver"/>.</summary>
    public bool Debuggable { get; init; }

    /// <summary>Every place the last debuggable build can stop at.</summary>
    public List<(string File, int Line)> Places { get; } = [];

    private readonly Dictionary<string, State> states = new(StringComparer.Ordinal);

    public async Task<BuildResult> BuildAsync(Workspace workspace, string project)
    {
        var times = new Dictionary<string, double>();
        var problems = new List<Problem>();
        var unsupported = new List<string>();
        var outputs = new List<CompiledAssembly>();
        var total = Stopwatch.StartNew();
        if (Debuggable)
        {
            // Places are numbered across the whole app, so all of it is compiled each time.
            Places.Clear();
            states.Clear();
        }

        bool succeeded = true;
        foreach (string path in Order(workspace, project, unsupported))
        {
            if (!await BuildOneAsync(workspace, path, outputs, problems, times))
            {
                succeeded = false;
                break;
            }
        }

        times["total"] = total.Elapsed.TotalMilliseconds;
        return new BuildResult(succeeded, outputs, problems, unsupported, times);
    }

    private readonly Dictionary<string, ProjectModel> models = new(StringComparer.Ordinal);

    private List<string> Order(Workspace workspace, string project, List<string> unsupported)
    {
        var order = new List<string>();
        void Visit(string path)
        {
            if (order.Contains(path))
            {
                return;
            }

            ProjectModel model = models[path] = ProjectReader.Read(workspace, path, host.ContainsKey);
            unsupported.AddRange(model.Unsupported);
            foreach (string reference in model.Projects)
            {
                Visit(reference);
            }

            order.Add(path);
        }

        Visit(project);
        return order;
    }

    /// <summary>A project's own references and, as MSBuild does, theirs.</summary>
    private IEnumerable<string> Reach(string path) => models[path].Projects.SelectMany(next => Reach(next).Prepend(next)).Distinct();

    private async Task<bool> BuildOneAsync(
        Workspace workspace, string path, List<CompiledAssembly> outputs, List<Problem> problems, Dictionary<string, double> times)
    {
        ProjectModel model = models[path];
        var clock = Stopwatch.StartNew();
        void Lap(string what)
        {
            times[$"{model.Name}: {what}"] = clock.Elapsed.TotalMilliseconds;
            clock.Restart();
        }

        CSharpParseOptions parse = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest)
            .WithPreprocessorSymbols((string[])[.. model.Defines, "TRACE", "NET", "NET11_0", "NET11_0_OR_GREATER", "NET10_0_OR_GREATER", "NET9_0_OR_GREATER", "NET8_0_OR_GREATER"])
            .WithFeatures([new("InterceptorsNamespaces", "System.Text.Json.SourceGeneration")]);
        MetadataReference[] references = [.. framework, .. host.Values, .. Reach(path).Select(reference => states[reference].Reference!)];

        if (!states.TryGetValue(path, out State? state) || !SameShape(state.Model, model))
        {
            // One thread in the browser, and an iPad's interpreter gains little from more; Roslyn also waits on other
            // threads where the browser can't.
            var options = new CSharpCompilationOptions(model.IsProgram ? OutputKind.ConsoleApplication : OutputKind.DynamicallyLinkedLibrary, concurrentBuild: false,
                optimizationLevel: OptimizationLevel.Release, allowUnsafe: model.Unsafe, deterministic: true,
                nullableContextOptions: model.Nullable ? NullableContextOptions.Enable : NullableContextOptions.Disable,
                reportSuppressedDiagnostics: false);
            CSharpCompilation fresh = CSharpCompilation.Create(model.Name, options: options);
            string extra = (model.ImplicitUsings ? Usings : "") +
                           "\n[assembly: System.Runtime.Versioning.TargetFramework(\".NETCoreApp,Version=v11.0\")]\n" +
                           string.Concat(model.Friends.Select(friend => $"[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"{friend}\")]\n"));
            fresh = fresh.AddSyntaxTrees(CSharpSyntaxTree.ParseText(extra, parse, $"{model.Name}.Usings.g.cs", Encoding.UTF8));
            states[path] = state = new State { Model = model, Compilation = fresh };
        }

        bool changed = state.Output is null;
        CSharpCompilation compilation = state.Compilation;
        foreach (string gone in state.Trees.Keys.Where(file => !workspace.Files.ContainsKey(file)).ToArray())
        {
            compilation = compilation.RemoveSyntaxTrees(state.Trees[gone].Tree);
            state.Trees.Remove(gone);
            changed = true;
        }

        foreach (string file in model.Sources)
        {
            string text = workspace.Files[file];
            bool known = state.Trees.TryGetValue(file, out (string Text, SyntaxTree Tree) old);
            if (known && ReferenceEquals(old.Text, text))
            {
                continue;
            }

            SyntaxTree tree = known
                ? old.Tree.WithChangedText(SourceText.From(text, Encoding.UTF8))
                : CSharpSyntaxTree.ParseText(SourceText.From(text, Encoding.UTF8), parse, file);
            compilation = known ? compilation.ReplaceSyntaxTree(old.Tree, tree) : compilation.AddSyntaxTrees(tree);
            state.Trees[file] = (text, tree);
            changed = true;
        }

        if (!compilation.References.SequenceEqual(references))
        {
            compilation = compilation.WithReferences(references);
            changed = true;
        }

        state.Compilation = compilation;
        Lap("parse");
        if (!changed)
        {
            outputs.Add(state.Output! with { Reused = true });
            problems.AddRange(state.Problems);
            return true;
        }

        Compilation complete = compilation;
        if (generators.Count > 0)
        {
            state.Driver ??= CSharpGeneratorDriver.Create(generators, parseOptions: parse);
            state.Driver = state.Driver.RunGeneratorsAndUpdateCompilation(compilation, out complete, out _);
            Lap("generate");
        }

        if (Debuggable)
        {
            complete = DebugWeaver.Weave((CSharpCompilation)complete, state.Trees.Values.Select(file => file.Tree).ToHashSet(), Places);
            Lap("stops");
        }

        using var pe = new MemoryStream();
        using var pdb = new MemoryStream();
        using var surface = new MemoryStream();
        // Roslyn hashes each source file for the symbols on another thread and waits for it, which the browser can't. So
        // there, a crash in the app names its method but not its line.
        EmitResult emitted = complete.Emit(pe, OperatingSystem.IsBrowser() ? null : pdb, metadataPEStream: surface,
            options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb, includePrivateMembers: false));
        Lap("emit");
        List<Problem> found = [.. emitted.Diagnostics.Where(Shown).Select(Tell)];
        if (emitted.Success && analyzers.Count > 0 && !Debuggable)
        {
            var with = new CompilationWithAnalyzers(complete, [.. analyzers],
                new CompilationWithAnalyzersOptions(new AnalyzerOptions([]), null, concurrentAnalysis: false, logAnalyzerExecutionTime: false));
            found.AddRange((await with.GetAnalyzerDiagnosticsAsync()).Where(Shown).Select(Tell));
            Lap("rules");
        }

        problems.AddRange(found);
        if (!emitted.Success || found.Any(problem => problem.Severity == "error"))
        {
            state.Output = null;
            return false;
        }

        // Projects that use this one only need compiling again when what they can see of it changed.
        byte[] now = surface.ToArray();
        if (state.Surface is null || !now.AsSpan().SequenceEqual(state.Surface))
        {
            state.Surface = now;
            state.Reference = MetadataReference.CreateFromImage(now);
        }

        state.Problems = found;
        state.Output = new CompiledAssembly(model.Name, pe.ToArray(), pdb.ToArray(), Reused: false);
        outputs.Add(state.Output);
        return true;
    }

    private static bool SameShape(ProjectModel a, ProjectModel b) =>
        a.Name == b.Name && a.ImplicitUsings == b.ImplicitUsings && a.Nullable == b.Nullable && a.Unsafe == b.Unsafe &&
        a.Defines.SequenceEqual(b.Defines) && a.Friends.SequenceEqual(b.Friends);

    private static bool Shown(Diagnostic diagnostic) =>
        !diagnostic.IsSuppressed && diagnostic.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning;

    private static Problem Tell(Diagnostic diagnostic)
    {
        FileLinePositionSpan at = diagnostic.Location.GetLineSpan();
        return new Problem(diagnostic.Severity == DiagnosticSeverity.Error ? "error" : "warning", diagnostic.Id, at.Path ?? "",
            at.StartLinePosition.Line + 1, at.StartLinePosition.Character + 1, diagnostic.GetMessage());
    }
}
