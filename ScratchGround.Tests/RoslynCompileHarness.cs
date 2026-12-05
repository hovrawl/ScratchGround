using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using ScratchGround;

namespace ScratchGround.Tests;

internal sealed class CompiledAssemblyHandle : IDisposable
{
    private readonly CollectibleLoadContext loadContext;

    public CompiledAssemblyHandle(CollectibleLoadContext loadContext, Assembly assembly, IReadOnlyList<Diagnostic> diagnostics)
    {
        this.loadContext = loadContext;
        Assembly = assembly;
        Diagnostics = diagnostics;
    }

    public Assembly Assembly { get; }

    public IReadOnlyList<Diagnostic> Diagnostics { get; }

    public Type GetRequiredType(string fullName) =>
        Assembly.GetType(fullName, throwOnError: true, ignoreCase: false)!;

    public void Dispose()
    {
        loadContext.Unload();
    }

    internal sealed class CollectibleLoadContext() : AssemblyLoadContext(isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName assemblyName) => null;
    }
}

internal static class RoslynCompileHarness
{
    private const string ImplicitUsingsSource = """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Threading;
        global using System.Threading.Tasks;
        """;

    private static readonly Lazy<IReadOnlyList<MetadataReference>> DefaultReferences = new(BuildDefaultReferences);

    public static byte[] CompileToBytes(
        string assemblyName,
        params (string FileName, string Source)[] sources)
    {
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
        var trees = new List<SyntaxTree>(sources.Length + 1)
        {
            CSharpSyntaxTree.ParseText(ImplicitUsingsSource, parseOptions, path: "__GlobalUsings.g.cs")
        };

        foreach ((string fileName, string source) in sources)
        {
            trees.Add(CSharpSyntaxTree.ParseText(source, parseOptions, path: fileName));
        }

        var compilation = CSharpCompilation.Create(
            assemblyName,
            trees,
            DefaultReferences.Value,
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable,
                optimizationLevel: OptimizationLevel.Debug));

        using var peStream = new MemoryStream();
        EmitResult result = compilation.Emit(peStream);
        Diagnostic[] errors = result.Diagnostics
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToArray();

        if (!result.Success || errors.Length > 0)
        {
            string formatted = string.Join(
                Environment.NewLine,
                errors.Select(e => $"{e.Location.GetLineSpan().Path}({e.Location.GetLineSpan().StartLinePosition.Line + 1},{e.Location.GetLineSpan().StartLinePosition.Character + 1}): {e.Id}: {e.GetMessage()}"));
            string dump = string.Join(
                Environment.NewLine + "----" + Environment.NewLine,
                sources.Select(s => $"// {s.FileName}{Environment.NewLine}{s.Source}"));
            throw new Xunit.Sdk.XunitException($"Roslyn compilation failed with {errors.Length} error(s):{Environment.NewLine}{formatted}{Environment.NewLine}{Environment.NewLine}Sources:{Environment.NewLine}{dump}");
        }

        return peStream.ToArray();
    }

    public static CompiledAssemblyHandle CompileAndLoad(
        string assemblyName,
        params (string FileName, string Source)[] sources)
    {
        byte[] peBytes = CompileToBytes(assemblyName, sources);
        using var peStream = new MemoryStream(peBytes, writable: false);
        var context = new CompiledAssemblyHandle.CollectibleLoadContext();
        Assembly loaded = context.LoadFromStream(peStream);
        return new CompiledAssemblyHandle(context, loaded, Array.Empty<Diagnostic>());
    }

    private static IReadOnlyList<MetadataReference> BuildDefaultReferences()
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

        string uiPath = typeof(UiBuilder).Assembly.Location;
        if (File.Exists(uiPath) && seen.Add(uiPath))
        {
            refs.Add(MetadataReference.CreateFromFile(uiPath));
        }

        return refs;
    }

    internal sealed class StubTextMeasurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style)
        {
            float width = string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f;
            float height = style.Size * 1.35f;
            return new TextSize(width, height);
        }

        public TextSize Measure(string text, TextStyle style, TextShape shape)
        {
            if (string.IsNullOrEmpty(text))
            {
                return new TextSize(0f, style.Size * 1.35f);
            }

            float rawWidth = text.Length * style.Size * 0.55f;
            if (!shape.Wrap || !float.IsFinite(shape.MaxWidth) || shape.MaxWidth <= 0f)
            {
                return new TextSize(rawWidth, style.Size * 1.35f);
            }

            int lines = Math.Max(1, (int)Math.Ceiling(rawWidth / shape.MaxWidth));
            return new TextSize(Math.Min(rawWidth, shape.MaxWidth), lines * style.Size * 1.35f);
        }
    }
}
