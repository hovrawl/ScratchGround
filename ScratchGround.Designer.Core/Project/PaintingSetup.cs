using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ScratchGround.Designer.Project;

/// <summary>One file the setup changes.</summary>
/// <param name="Path">The file.</param>
/// <param name="What">What it gets, in words.</param>
/// <param name="Before">Its text when the change was worked out.</param>
/// <param name="After">Its text with the change.</param>
internal sealed record SetupEdit(string Path, string What, string Before, string After);

/// <summary>
/// What a project is missing to draw painted elements: a reference to ScratchGround.Style, and a host whose
/// <c>AspectRenderer</c> is a <c>StyleAspectRenderer</c>. Works out the edits first, so they can be shown and only made
/// when the person says so.
/// </summary>
internal sealed partial record PaintingSetup(IReadOnlyList<SetupEdit> Edits, IReadOnlyList<string> ByHand)
{
    private const string Package = "ScratchGround.Style", Renderer = "StyleAspectRenderer";
    private static readonly string[] Hosts = ["WindowsUiHostOptions", "BrowserUiHostOptions"];

    /// <summary>Whether the project draws painted elements already.</summary>
    internal bool Ready => Edits.Count == 0 && ByHand.Count == 0;

    /// <summary>Looks at a project's own files. A host in another project is only named, never changed.</summary>
    internal static PaintingSetup For(ProjectWorkspace workspace)
    {
        var edits = new List<SetupEdit>();
        var byHand = new List<string>();
        PlanReference(workspace, edits, byHand);
        PlanHosts(workspace, edits, byHand);
        return new PaintingSetup(edits, byHand);
    }

    /// <summary>Makes the edits.</summary>
    /// <exception cref="IOException">A file changed since the edits were worked out; nothing is written.</exception>
    internal void Apply()
    {
        if (Edits.FirstOrDefault(edit => File.ReadAllText(edit.Path) != edit.Before) is { } moved)
        {
            throw new IOException($"{Path.GetFileName(moved.Path)} has changed since. Try again.");
        }

        foreach (SetupEdit edit in Edits)
        {
            // Kept as it was: with a byte order mark or without.
            byte[] start = new byte[3];
            using (FileStream file = File.OpenRead(edit.Path))
            {
                _ = file.ReadAtLeast(start, 3, throwOnEndOfStream: false);
            }

            File.WriteAllText(edit.Path, edit.After, new UTF8Encoding(start is [0xEF, 0xBB, 0xBF]));
        }
    }

    private static void PlanReference(ProjectWorkspace workspace, List<SetupEdit> edits, List<string> byHand)
    {
        string project = workspace.ProjectFilePath;
        if (!File.Exists(project) || References(project, [], 0))
        {
            return;
        }

        string text = File.ReadAllText(project), name = Path.GetFileName(project);
        Match? found = Items(text, "PackageReference|ProjectReference").FirstOrDefault(m => IsScratchGround(m.Groups["include"].Value));
        if (found is null)
        {
            byHand.Add($"Reference {Package} in {name}. It doesn't reference ScratchGround itself, so it isn't clear how.");
            return;
        }

        string include = found.Groups["include"].Value;
        if (found.Groups["kind"].Value == "ProjectReference")
        {
            // Beside the project it references already, as in ScratchGround's repository.
            char slash = include.Contains('\\') ? '\\' : '/';
            string[] parts = include.Split('\\', '/');
            string beside = string.Join(slash, [.. parts[..^2], Package, Package + ".csproj"]);
            string local = Path.Combine([Path.GetDirectoryName(project)!, .. beside.Split('\\', '/')]);
            string known = Path.Combine([Path.GetDirectoryName(project)!, .. parts]);
            if (parts.Length < 2 || (File.Exists(known) && !File.Exists(local)))
            {
                byHand.Add($"Reference {Package} in {name}. The copy of ScratchGround it uses doesn't have that project yet, so update it first.");
                return;
            }

            edits.Add(new SetupEdit(project, $"reference {Package}", text, InsertAfter(text, found, $"<ProjectReference Include=\"{beside}\" />")));
            return;
        }

        string? version = Version(found.Value);
        if (version is not null)
        {
            edits.Add(new SetupEdit(project, $"reference {Package} {version}", text,
                InsertAfter(text, found, $"<PackageReference Include=\"{Package}\" Version=\"{version}\" />")));
            return;
        }

        // Versions kept in one place for every project.
        string? central = Upwards(Path.GetDirectoryName(project)!).Select(folder => Path.Combine(folder, "Directory.Packages.props")).FirstOrDefault(File.Exists);
        string? versions = central is null ? null : File.ReadAllText(central);
        Match? pinned = versions is null ? null : Items(versions, "PackageVersion").FirstOrDefault(m => IsScratchGround(m.Groups["include"].Value));
        edits.Add(new SetupEdit(project, $"reference {Package}", text, InsertAfter(text, found, $"<PackageReference Include=\"{Package}\" />")));
        if (versions is not null && Items(versions, "PackageVersion").Any(m => m.Groups["include"].Value == Package))
        {
            return;
        }

        if (pinned is not null && Version(pinned.Value) is { } shared)
        {
            edits.Add(new SetupEdit(central!, $"give {Package} version {shared}", versions!,
                InsertAfter(versions!, pinned, $"<PackageVersion Include=\"{Package}\" Version=\"{shared}\" />")));
        }
        else
        {
            byHand.Add($"Give {Package} a version in Directory.Packages.props, the same as ScratchGround's others.");
        }
    }

    private static bool IsScratchGround(string include)
    {
        string name = include.Split('\\', '/')[^1];
        name = name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) ? name[..^".csproj".Length] : name;
        return name is "ScratchGround.Ui" or "ScratchGround.Kit" || name.StartsWith("ScratchGround.Ui.", StringComparison.Ordinal) ||
            name.StartsWith("ScratchGround.Kit.", StringComparison.Ordinal);
    }

    // The project's own reference, or one of the projects it references that can be read here.
    private static bool References(string project, HashSet<string> seen, int depth)
    {
        if (depth > 6 || !File.Exists(project) || !seen.Add(Path.GetFullPath(project)))
        {
            return false;
        }

        try
        {
            foreach (XElement item in XDocument.Load(project).Descendants().Where(e => e.Name.LocalName is "PackageReference" or "ProjectReference"))
            {
                string include = item.Attribute("Include")?.Value ?? string.Empty;
                string[] parts = include.Split('\\', '/');
                if (parts[^1] == Package || parts[^1] == Package + ".csproj" ||
                    (item.Name.LocalName == "ProjectReference" && !include.Contains('$') && References(Path.Combine([Path.GetDirectoryName(project)!, .. parts]), seen, depth + 1)))
                {
                    return true;
                }
            }
        }
        catch (System.Xml.XmlException)
        {
            // Unreadable, so it shows nothing either way.
        }

        return false;
    }

    private static IEnumerable<string> Upwards(string folder)
    {
        for (string? at = folder; at is not null; at = Path.GetDirectoryName(at))
        {
            yield return at;
        }
    }

    // Items of a kind that aren't commented out.
    private static IEnumerable<Match> Items(string text, string kinds)
    {
        (int Start, int End)[] comments = [.. CommentPattern().Matches(text).Select(m => (m.Index, m.Index + m.Length))];
        return Regex.Matches(text, $"""<(?<kind>{kinds})\b[^>]*?\bInclude\s*=\s*"(?<include>[^"]*)"[^>]*?(?:/>|>.*?</\k<kind>\s*>)""", RegexOptions.Singleline)
            .Where(m => !comments.Any(c => m.Index >= c.Start && m.Index < c.End));
    }

    [GeneratedRegex("<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex CommentPattern();

    private static string? Version(string item) =>
        Regex.Match(item, """\b(?:Version|VersionOverride)\s*=\s*"([^"]+)"|<Version>\s*([^<\s]+)\s*</Version>""") is { Success: true } version
            ? version.Groups[1].Success ? version.Groups[1].Value : version.Groups[2].Value
            : null;

    // A line of its own after an item, indented as it is.
    private static string InsertAfter(string text, Match item, string line)
    {
        int start = text.LastIndexOf('\n', item.Index) + 1, end = item.Index + item.Length;
        string indent = text[start..item.Index];
        return text.Insert(end, NewLine(text) + (indent.All(char.IsWhiteSpace) ? indent : string.Empty) + line);
    }

    private static string NewLine(string text) => text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

    private static void PlanHosts(ProjectWorkspace workspace, List<SetupEdit> edits, List<string> byHand)
    {
        var hosts = new List<(string Path, string Text, List<BaseObjectCreationExpressionSyntax> Made)>();
        foreach (string file in SourceFiles(workspace.ProjectDirectory))
        {
            string text = File.ReadAllText(file);
            bool mentions = text.Contains(Renderer, StringComparison.Ordinal);
            if (!mentions && !Hosts.Any(host => text.Contains(host, StringComparison.Ordinal)))
            {
                continue;
            }

            SyntaxNode root = CSharpSyntaxTree.ParseText(text).GetRoot();
            if (mentions && root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.Text == Renderer))
            {
                return;
            }

            List<BaseObjectCreationExpressionSyntax> made = [.. root.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>().Where(MakesHost)];
            // The Designer writes its own files again, with the renderer, when their scene is saved.
            if (made.Count > 0 && !file.EndsWith(".Designer.cs", StringComparison.OrdinalIgnoreCase))
            {
                hosts.Add((file, text, made));
            }
        }

        if (hosts.Count == 0)
        {
            byHand.Add($"Where the app makes its window or canvas, set AspectRenderer = new {Renderer}(). That isn't in this project.");
            return;
        }

        foreach ((string path, string text, List<BaseObjectCreationExpressionSyntax> made) in hosts)
        {
            edits.Add(new SetupEdit(path, "draw painted pieces", text, WithRenderer(text, made)));
        }
    }

    internal static IEnumerable<string> SourceFiles(string folder) =>
        Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories).Where(file =>
            !Path.GetRelativePath(folder, file).Split('\\', '/')[..^1].Any(part => Sync.WorkingCopy.SkippedFolders.Contains(part, StringComparer.OrdinalIgnoreCase)))
            .Order(StringComparer.Ordinal);

    // new WindowsUiHostOptions(...), or new(...) where a method, variable or property says that is what it is.
    private static bool MakesHost(BaseObjectCreationExpressionSyntax made)
    {
        TypeSyntax? type = made is ObjectCreationExpressionSyntax named ? named.Type : made.Parent switch
        {
            ArrowExpressionClauseSyntax { Parent: MethodDeclarationSyntax method } => method.ReturnType,
            ArrowExpressionClauseSyntax { Parent: PropertyDeclarationSyntax property } => property.Type,
            ReturnStatementSyntax back => back.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.ReturnType,
            EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax variable } } => variable.Type,
            EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax property } => property.Type,
            _ => null
        };
        return type is not null && Hosts.Contains(type.ToString().TrimEnd('?').Split('.', ':')[^1], StringComparer.Ordinal);
    }

    private static string WithRenderer(string text, List<BaseObjectCreationExpressionSyntax> made)
    {
        // Last first, so the places of the earlier ones stay as they are.
        foreach (BaseObjectCreationExpressionSyntax host in made.OrderByDescending(host => host.SpanStart))
        {
            AssignmentExpressionSyntax? set = host.Initializer?.Expressions.OfType<AssignmentExpressionSyntax>()
                .FirstOrDefault(e => e.Left.ToString() == "AspectRenderer");
            if (set is not null)
            {
                // Whatever draws the app's own aspects goes on doing so.
                string now = set.Right.ToString();
                text = text[..set.Right.SpanStart] + $"new {Renderer}({(now is "null" ? string.Empty : now)})" + text[set.Right.Span.End..];
            }
            else if (host.Initializer is { } initializer)
            {
                string rest = initializer.Expressions.Count > 0 ? "," : string.Empty;
                text = text.Insert(initializer.OpenBraceToken.Span.End, $" AspectRenderer = new {Renderer}(){rest}");
            }
            else
            {
                text = text.Insert(host.Span.End, $" {{ AspectRenderer = new {Renderer}() }}");
            }
        }

        var root = (CompilationUnitSyntax)CSharpSyntaxTree.ParseText(text).GetRoot();
        const string Space = "ScratchGround.Style";
        if (root.Usings.Any(u => u.Name?.ToString() == Space))
        {
            return text;
        }

        // In its place among the usings when they are in order, otherwise after them.
        if ((root.Usings.LastOrDefault(u => u.Alias is null && string.CompareOrdinal(u.Name?.ToString(), Space) < 0) ?? root.Usings.LastOrDefault()) is { } after)
        {
            return text.Insert(after.Span.End, $"{NewLine(text)}using {Space};");
        }

        int top = root.GetFirstToken(includeZeroWidth: false).SpanStart;
        return text.Insert(top, $"using {Space};{NewLine(text)}{NewLine(text)}");
    }
}
