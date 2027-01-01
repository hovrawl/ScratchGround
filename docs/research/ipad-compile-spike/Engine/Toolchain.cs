using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using ScratchGround.Ui.Analyzers;

namespace IpadCompile;

/// <summary>The compiler with everything it needs from inside the app: reference assemblies, .NET's source generators
/// and ScratchGround's own build rules. Nothing is downloaded and nothing comes from an SDK.</summary>
public static class Toolchain
{
    public static Compiler Create(bool rules = true, bool withHost = true)
    {
        Assembly here = typeof(Toolchain).Assembly;
        var framework = new List<MetadataReference>();
        var host = new Dictionary<string, MetadataReference>(StringComparer.Ordinal);
        foreach (string name in here.GetManifestResourceNames())
        {
            if (name.StartsWith("ref/", StringComparison.Ordinal))
            {
                using Stream stream = here.GetManifestResourceStream(name)!;
                framework.Add(MetadataReference.CreateFromStream(stream));
            }
            else if (withHost && name.StartsWith("host/", StringComparison.Ordinal))
            {
                using Stream stream = here.GetManifestResourceStream(name)!;
                host[Path.GetFileNameWithoutExtension(name["host/".Length..])] = MetadataReference.CreateFromStream(stream);
            }
        }

        return new Compiler(framework, host,
            [new System.Text.Json.SourceGeneration.JsonSourceGenerator().AsSourceGenerator(),
             new System.Text.RegularExpressions.Generator.RegexGenerator().AsSourceGenerator()],
            rules ? [new UiLayoutRulesAnalyzer(), new UiValueRulesAnalyzer(), new UiPerformanceRulesAnalyzer()] : []);
    }
}
