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
    string? SourceFilePath = null,
    bool IsExplicitAttribute = true,
    string UiBuilderParameterName = "ui",
    bool IsStatic = true)
{
    /// <summary>What the method calls the id its caller gives it, or null when it takes none.</summary>
    public string? IdParameterName { get; init; }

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

        // A widget that takes them follows the pointer wherever it is used.
        foreach ((string state, string parameter) in PointerLooks.All)
        {
            if (AcceptsId && args.TryGetValue(parameter, out string? value) && value is "true" or "false")
            {
                args[parameter] = state;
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
    public static IReadOnlyList<WidgetDescriptor> ScanDirectory(string path, bool includeConventionHelpers = true)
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
                if (!source.Contains("UiWidget", StringComparison.Ordinal) &&
                    (!includeConventionHelpers || !source.Contains("UiBuilder", StringComparison.Ordinal)))
                {
                    continue;
                }

                results.AddRange(ScanSource(source, file, includeConventionHelpers));
            }
            catch (IOException)
            {
                // Skip unreadable files during scan.
            }
        }

        return results
            .OrderBy(w => w.IsExplicitAttribute ? 0 : 1)
            .ThenBy(w => w.Category, StringComparer.OrdinalIgnoreCase)
            .ThenBy(w => w.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static IReadOnlyList<WidgetDescriptor> ScanSource(
        string csharpCode,
        string? sourceFilePath = null,
        bool includeConventionHelpers = false)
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
            bool isExplicit = widgetAttr is not null;
            if (!isExplicit)
            {
                if (!includeConventionHelpers || !IsConventionWidgetMethod(method))
                {
                    continue;
                }
            }

            string methodName = method.Identifier.ValueText;
            string declaringType = GetDeclaringTypeChain(method);
            if (string.IsNullOrWhiteSpace(declaringType))
            {
                continue;
            }

            string ns = GetContainingNamespace(method);
            (string? attrName, string? category, string? description) = isExplicit
                ? ParseAttributeMetadata(widgetAttr!)
                : (null, declaringType, null);
            string displayName = string.IsNullOrWhiteSpace(attrName) ? methodName : attrName;

            bool acceptsUiBuilder = false;
            bool acceptsId = false;
            string? idParamName = null;
            string uiBuilderParamName = "ui";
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
                    uiBuilderParamName = paramName;
                    continue;
                }

                if (acceptsUiBuilder && !acceptsId && i == 1 &&
                    (typeText is "string" or "string?" or "System.String") &&
                    (string.Equals(paramName, "id", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(paramName, "elementId", StringComparison.OrdinalIgnoreCase)))
                {
                    acceptsId = true;
                    idParamName = paramName;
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
            bool isStatic = method.Modifiers.Any(m => m.IsKind(SyntaxKind.StaticKeyword));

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
                sourceFilePath,
                isExplicit,
                uiBuilderParamName,
                isStatic) { IdParameterName = idParamName });
        }

        return results;
    }

    private static bool IsConventionWidgetMethod(MethodDeclarationSyntax method)
    {
        string methodName = method.Identifier.ValueText;
        if (string.Equals(methodName, "Describe", StringComparison.Ordinal))
        {
            return false;
        }

        string returnType = method.ReturnType.ToString().Trim();
        if (!string.Equals(returnType, "void", StringComparison.Ordinal))
        {
            return false;
        }

        if (method.ParameterList.Parameters.Count == 0)
        {
            return false;
        }

        ParameterSyntax firstParam = method.ParameterList.Parameters[0];
        string firstType = firstParam.Type?.ToString().Trim() ?? string.Empty;
        if (firstType != "UiBuilder" && !firstType.EndsWith(".UiBuilder", StringComparison.Ordinal))
        {
            return false;
        }

        SyntaxNode? body = (SyntaxNode?)method.Body ?? method.ExpressionBody;
        if (body is null)
        {
            return false;
        }

        string uiParamName = firstParam.Identifier.ValueText;
        return body.DescendantNodes()
            .OfType<IdentifierNameSyntax>()
            .Any(id => string.Equals(id.Identifier.ValueText, uiParamName, StringComparison.Ordinal));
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
