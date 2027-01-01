using System.IO.Compression;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using ScratchGround.Ui.Analyzers;

namespace IpadCompile;

/// <summary>The compiler with everything it needs from inside the app: reference assemblies, .NET's source generators
/// and ScratchGround's own build rules. Nothing is downloaded and nothing comes from an SDK.</summary>
public static class Toolchain
{
    public static Compiler Create(bool rules = true, bool withHost = true, bool debuggable = false, Stream? shell = null)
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

        // For a web app to upload, the shell brings what the app is compiled against, so the two always match.
        if (shell is not null)
        {
            host.Clear();
            using var zip = new ZipArchive(shell, ZipArchiveMode.Read, leaveOpen: true);
            foreach (ZipArchiveEntry entry in zip.Entries.Where(entry => entry.Name.StartsWith("ScratchGround.") && entry.Name.EndsWith(".dll")))
            {
                using Stream stream = entry.Open();
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                string name = Path.GetFileNameWithoutExtension(entry.Name);
                host[name[..name.LastIndexOf('.')]] = MetadataReference.CreateFromImage(copy.ToArray());
            }

            shell.Position = 0;
        }

        return new Compiler(framework, host,
            [new System.Text.Json.SourceGeneration.JsonSourceGenerator().AsSourceGenerator(),
             new System.Text.RegularExpressions.Generator.RegexGenerator().AsSourceGenerator()],
            rules ? [new UiLayoutRulesAnalyzer(), new UiValueRulesAnalyzer(), new UiPerformanceRulesAnalyzer()] : []) { Debuggable = debuggable };
    }
}
