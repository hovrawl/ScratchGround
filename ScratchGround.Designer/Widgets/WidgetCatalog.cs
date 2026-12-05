using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using ScratchGround.Designer.Model;

namespace ScratchGround.Designer.Widgets;

public sealed record WidgetParameterDescriptor(
    string Name,
    string TypeName,
    string? DefaultValueLiteral,
    bool IsOptional);

public sealed record WidgetDescriptor(
    string Id,
    string DisplayName,
    string Category,
    string? Description,
    string Namespace,
    string DeclaringTypeName,
    string MethodName,
    bool AcceptsUiBuilder,
    bool AcceptsId,
    IReadOnlyList<WidgetParameterDescriptor> Parameters,
    string? SourceFilePath = null)
{
    public SceneNode CreateSceneNode(string? nodeId = null)
    {
        var args = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (WidgetParameterDescriptor param in Parameters)
        {
            if (!string.IsNullOrWhiteSpace(param.DefaultValueLiteral))
            {
                args[param.Name] = param.DefaultValueLiteral;
            }
            else
            {
                args[param.Name] = DefaultLiteralForType(param.TypeName);
            }
        }

        string safeId = string.IsNullOrWhiteSpace(nodeId)
            ? ToKebabId(MethodName)
            : nodeId.Trim();

        return new SceneNode
        {
            Id = safeId,
            Layout = new LayoutSpec
            {
                Direction = ElementDirection.Row,
                Width = SizeSpec.Fixed(160),
                Height = SizeSpec.Fixed(36),
                Padding = 6
            },
            Background = new BackgroundSpec(new DrawColorSpec(0.14f, 0.22f, 0.36f, 0.90f), 6),
            Border = new BorderSpec(new DrawColorSpec(0.42f, 0.68f, 1.00f, 1f), 1, 6),
            Widget = new WidgetInvocationSpec(
                DeclaringTypeName,
                MethodName,
                string.IsNullOrWhiteSpace(Namespace) ? null : Namespace,
                DisplayName,
                AcceptsUiBuilder,
                AcceptsId,
                args)
        };
    }

    private static string DefaultLiteralForType(string typeName) => typeName.Trim() switch
    {
        "string" or "string?" or "System.String" => "\"\"",
        "bool" or "System.Boolean" => "false",
        "int" or "System.Int32" => "0",
        "float" or "System.Single" => "0f",
        "double" or "System.Double" => "0.0",
        _ => "default!"
    };

    private static string ToKebabId(string methodName)
    {
        if (string.IsNullOrWhiteSpace(methodName))
        {
            return "widget";
        }

        var chars = new List<char>(methodName.Length + 4);
        for (int i = 0; i < methodName.Length; i++)
        {
            char c = methodName[i];
            if (char.IsUpper(c) && i > 0)
            {
                chars.Add('-');
            }

            chars.Add(char.ToLowerInvariant(c));
        }

        return new string(chars.ToArray());
    }
}

public static class WidgetCatalogScanner
{
    public static IReadOnlyList<WidgetDescriptor> ScanDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return Array.Empty<WidgetDescriptor>();
        }

        string directory = File.Exists(path)
            ? (Path.GetDirectoryName(path) ?? path)
            : path;

        if (!Directory.Exists(directory))
        {
            return Array.Empty<WidgetDescriptor>();
        }

        var results = new List<WidgetDescriptor>();
        foreach (string file in EnumerateCSharpFiles(directory))
        {
            try
            {
                string source = File.ReadAllText(file);
                if (!source.Contains("UiWidget", StringComparison.Ordinal))
                {
                    continue;
                }

                results.AddRange(ScanSource(source, file));
            }
            catch (IOException)
            {
                // Skip unreadable files during scan.
            }
        }

        return results
            .OrderBy(w => w.Category, StringComparer.OrdinalIgnoreCase)
            .ThenBy(w => w.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static IReadOnlyList<WidgetDescriptor> ScanSource(string csharpCode, string? sourceFilePath = null)
    {
        if (string.IsNullOrWhiteSpace(csharpCode))
        {
            return Array.Empty<WidgetDescriptor>();
        }

        SyntaxTree tree = CSharpSyntaxTree.ParseText(csharpCode);
        SyntaxNode root = tree.GetRoot();
        var results = new List<WidgetDescriptor>();

        foreach (MethodDeclarationSyntax method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
        {
            AttributeSyntax? widgetAttr = FindUiWidgetAttribute(method);
            if (widgetAttr is null)
            {
                continue;
            }

            string methodName = method.Identifier.ValueText;
            string declaringType = GetDeclaringTypeChain(method);
            if (string.IsNullOrWhiteSpace(declaringType))
            {
                continue;
            }

            string ns = GetContainingNamespace(method);
            (string? attrName, string? category, string? description) = ParseAttributeMetadata(widgetAttr);
            string displayName = string.IsNullOrWhiteSpace(attrName) ? methodName : attrName;

            bool acceptsUiBuilder = false;
            bool acceptsId = false;
            var parameters = new List<WidgetParameterDescriptor>();

            SeparatedSyntaxList<ParameterSyntax> paramList = method.ParameterList.Parameters;
            for (int i = 0; i < paramList.Count; i++)
            {
                ParameterSyntax p = paramList[i];
                string typeText = p.Type?.ToString().Trim() ?? "object";
                string paramName = p.Identifier.ValueText;

                if (i == 0 && (typeText == "UiBuilder" || typeText.EndsWith(".UiBuilder", StringComparison.Ordinal)))
                {
                    acceptsUiBuilder = true;
                    continue;
                }

                if (acceptsUiBuilder && !acceptsId && i == 1 &&
                    (typeText is "string" or "string?" or "System.String") &&
                    (string.Equals(paramName, "id", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(paramName, "elementId", StringComparison.OrdinalIgnoreCase)))
                {
                    acceptsId = true;
                    continue;
                }

                string? defaultLiteral = p.Default?.Value.ToString().Trim();
                parameters.Add(new WidgetParameterDescriptor(
                    paramName,
                    typeText,
                    defaultLiteral,
                    p.Default is not null));
            }

            string id = string.IsNullOrWhiteSpace(ns)
                ? $"{declaringType}.{methodName}"
                : $"{ns}.{declaringType}.{methodName}";

            results.Add(new WidgetDescriptor(
                id,
                displayName,
                string.IsNullOrWhiteSpace(category) ? "Custom" : category,
                description,
                ns,
                declaringType,
                methodName,
                acceptsUiBuilder,
                acceptsId,
                parameters,
                sourceFilePath));
        }

        return results;
    }

    private static AttributeSyntax? FindUiWidgetAttribute(MethodDeclarationSyntax method)
    {
        foreach (AttributeListSyntax list in method.AttributeLists)
        {
            foreach (AttributeSyntax attr in list.Attributes)
            {
                string name = attr.Name.ToString();
                int lastDot = name.LastIndexOf('.');
                string simple = lastDot >= 0 ? name[(lastDot + 1)..] : name;
                if (string.Equals(simple, "UiWidget", StringComparison.Ordinal) ||
                    string.Equals(simple, "UiWidgetAttribute", StringComparison.Ordinal))
                {
                    return attr;
                }
            }
        }

        return null;
    }

    private static (string? Name, string? Category, string? Description) ParseAttributeMetadata(AttributeSyntax attr)
    {
        string? name = null;
        string? category = null;
        string? description = null;
        if (attr.ArgumentList is null)
        {
            return (name, category, description);
        }

        foreach (AttributeArgumentSyntax arg in attr.ArgumentList.Arguments)
        {
            string? value = ExtractStringLiteral(arg.Expression);
            if (arg.NameEquals is not null)
            {
                string prop = arg.NameEquals.Name.Identifier.ValueText;
                if (string.Equals(prop, "Category", StringComparison.Ordinal))
                {
                    category = value;
                }
                else if (string.Equals(prop, "Description", StringComparison.Ordinal))
                {
                    description = value;
                }
                else if (string.Equals(prop, "Name", StringComparison.Ordinal))
                {
                    name = value;
                }
            }
            else if (name is null)
            {
                name = value;
            }
        }

        return (name, category, description);
    }

    private static string? ExtractStringLiteral(ExpressionSyntax expr) =>
        expr is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression)
            ? literal.Token.ValueText
            : null;

    private static string GetDeclaringTypeChain(SyntaxNode node)
    {
        var names = new List<string>();
        SyntaxNode? current = node.Parent;
        while (current is not null)
        {
            if (current is TypeDeclarationSyntax typeDecl)
            {
                names.Add(typeDecl.Identifier.ValueText);
            }
            current = current.Parent;
        }

        names.Reverse();
        return string.Join(".", names);
    }

    private static string GetContainingNamespace(SyntaxNode node)
    {
        var parts = new List<string>();
        SyntaxNode? current = node.Parent;
        while (current is not null)
        {
            if (current is BaseNamespaceDeclarationSyntax nsDecl)
            {
                parts.Add(nsDecl.Name.ToString());
            }
            current = current.Parent;
        }

        parts.Reverse();
        return string.Join(".", parts);
    }

    private static IEnumerable<string> EnumerateCSharpFiles(string rootDir)
    {
        var stack = new Stack<string>();
        stack.Push(rootDir);
        while (stack.Count > 0)
        {
            string dir = stack.Pop();
            string[] files;
            try
            {
                files = Directory.GetFiles(dir, "*.cs");
            }
            catch (IOException)
            {
                continue;
            }

            foreach (string file in files)
            {
                yield return file;
            }

            string[] subDirs;
            try
            {
                subDirs = Directory.GetDirectories(dir);
            }
            catch (IOException)
            {
                continue;
            }

            foreach (string sub in subDirs)
            {
                string name = Path.GetFileName(sub);
                if (string.Equals(name, "bin", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "obj", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, ".git", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, ".vs", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                stack.Push(sub);
            }
        }
    }
}
