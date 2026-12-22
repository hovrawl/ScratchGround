using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using ScratchGround.Designer.Sync;

namespace ScratchGround.Designer.Source;

/// <summary>A syntax error in a source file: where it is (1-based line and column, and the 0-based character
/// offset) and what the compiler says about it.</summary>
internal sealed record SourceProblem(int Line, int Column, int Position, string Id, string Message);

/// <summary>A C# file as the Designer read it, with how it was stored, so a save writes it back the same way
/// (line endings and a byte order mark) and a diff shows only the lines that changed.</summary>
internal sealed record SourceFileText(string Text, bool CrLf, bool ByteOrderMark)
{
    /// <summary>Reads a file. The text comes back with \n line endings, the form the editor works in.</summary>
    internal static SourceFileText Read(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        string text = new UTF8Encoding(false).GetString(bytes, bom ? 3 : 0, bom ? bytes.Length - 3 : bytes.Length);
        bool crLf = text.Contains("\r\n", StringComparison.Ordinal);
        return new SourceFileText(text.Replace("\r\n", "\n", StringComparison.Ordinal), crLf, bom);
    }

    /// <summary>The text to write for an edited version, in this file's line endings and encoding.</summary>
    internal byte[] Encode(string editedText)
    {
        string normalized = editedText.Replace("\r\n", "\n", StringComparison.Ordinal);
        string stored = CrLf ? normalized.Replace("\n", "\r\n", StringComparison.Ordinal) : normalized;
        return new UTF8Encoding(ByteOrderMark).GetPreamble().Concat(new UTF8Encoding(false).GetBytes(stored)).ToArray();
    }
}

/// <summary>Finds a project's C# files and checks one for syntax errors. Only the parser runs: nothing is
/// compiled, so a check is quick enough to run as the user types, in the browser too.</summary>
internal static class SourceFiles
{
    /// <summary>The largest file the editor opens. Bigger ones are almost always generated.</summary>
    internal const int MaxFileBytes = 256 * 1024;

    /// <summary>The most files listed for a project, so a huge folder doesn't stall the panel.</summary>
    internal const int MaxListed = 2000;

    /// <summary>The most problems reported for one file.</summary>
    internal const int MaxProblems = 100;

    /// <summary>The project's .cs files as paths relative to <paramref name="projectDirectory"/> with forward
    /// slashes, sorted, skipping build output and tool folders (the same folders a working copy skips).</summary>
    internal static IReadOnlyList<string> List(string projectDirectory)
    {
        if (!Directory.Exists(projectDirectory))
        {
            return [];
        }

        var files = new List<string>();
        foreach (string path in Directory.EnumerateFiles(projectDirectory, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(projectDirectory, path).Replace('\\', '/');
            string[] segments = relative.Split('/');
            if (segments[..^1].Any(segment => WorkingCopy.SkippedFolders.Contains(segment, StringComparer.OrdinalIgnoreCase)))
            {
                continue;
            }

            files.Add(relative);
            if (files.Count >= MaxListed)
            {
                break;
            }
        }

        files.Sort(StringComparer.OrdinalIgnoreCase);
        return files;
    }

    /// <summary>The files whose path contains every word of <paramref name="filter"/>, ignoring case.</summary>
    internal static IEnumerable<string> Filter(IEnumerable<string> files, string filter)
    {
        string[] words = filter.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return words.Length == 0
            ? files
            : files.Where(file => words.All(word => file.Contains(word, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>The syntax errors in <paramref name="text"/>, in file order.</summary>
    internal static IReadOnlyList<SourceProblem> Check(string text, string? path = null)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(
            SourceText.From(text),
            new CSharpParseOptions(LanguageVersion.Preview),
            path ?? string.Empty);
        return tree.GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Take(MaxProblems)
            .Select(diagnostic =>
            {
                LinePosition start = diagnostic.Location.GetLineSpan().StartLinePosition;
                return new SourceProblem(
                    start.Line + 1,
                    start.Character + 1,
                    diagnostic.Location.SourceSpan.Start,
                    diagnostic.Id,
                    diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
            })
            .ToList();
    }

    /// <summary>The 1-based line and column of a character offset in \n-separated text.</summary>
    internal static (int Line, int Column) LineColumn(string text, int index)
    {
        index = Math.Clamp(index, 0, text.Length);
        int line = 1;
        int lineStart = 0;
        for (int i = 0; i < index; i++)
        {
            if (text[i] == '\n')
            {
                line++;
                lineStart = i + 1;
            }
        }

        return (line, index - lineStart + 1);
    }

    /// <summary>The spaces and tabs that start the line holding <paramref name="index"/>, for keeping the indent
    /// when Enter starts a new line.</summary>
    internal static string LeadingWhitespace(string text, int index)
    {
        index = Math.Clamp(index, 0, text.Length);
        int lineStart = index == 0 ? 0 : text.LastIndexOf('\n', index - 1) + 1;
        int end = lineStart;
        while (end < index && text[end] is ' ' or '\t')
        {
            end++;
        }

        return text[lineStart..end];
    }
}
