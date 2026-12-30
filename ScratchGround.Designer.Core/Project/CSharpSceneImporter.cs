using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using ScratchGround;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Persistence;
using ScratchGround.Designer.Widgets;

namespace ScratchGround.Designer.Project;

public sealed record SceneImportResult(
    bool Succeeded,
    SceneDocument? Document,
    ProjectModelDescriptor? BoundModel,
    bool LoadedFromSidecar,
    IReadOnlyList<string> Notes,
    string? Error = null);

public sealed record WidgetImportResult(
    bool Succeeded,
    SceneDocument? Document,
    ProjectModelDescriptor? BoundModel,
    string? ModelParameterName,
    IReadOnlyList<WidgetParameterDescriptor> Parameters,
    IReadOnlyList<string> Notes,
    string? Error = null);

public static class CSharpSceneImporter
{
    public static SceneImportResult ImportScene(ProjectWorkspace workspace, ProjectSceneDescriptor scene)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(scene);

        ProjectModelDescriptor? model = workspace.ResolveModelForScene(scene);
        var notes = new List<string>();

        // 1. Prefer existing .sgscene.json sidecar when present for lossless round-trip.
        if (!string.IsNullOrWhiteSpace(scene.SidecarJsonPath) && File.Exists(scene.SidecarJsonPath))
        {
            SceneLoadResult loaded = SceneJsonSerializer.LoadFromFile(scene.SidecarJsonPath);
            if (loaded.Succeeded && loaded.Document is not null)
            {
                SceneDocument doc = AttachModelSchemaIfMissing(loaded.Document, model);
                if (scene.IsWindow && doc.TargetKind != ViewTargetKind.Window)
                {
                    doc = doc with { TargetKind = ViewTargetKind.Window };
                }
                notes.Add($"Loaded design sidecar '{Path.GetFileName(scene.SidecarJsonPath)}'.");
                return new SceneImportResult(true, doc, model, LoadedFromSidecar: true, notes);
            }

            notes.Add($"Sidecar '{Path.GetFileName(scene.SidecarJsonPath)}' could not be loaded ({loaded.Error}); falling back to C# AST import.");
        }

        // 2. Import from C# Describe(...) method via Roslyn AST.
        string? sourcePath = ResolveDescribeFile(scene);
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
        {
            return new SceneImportResult(false, null, model, false, notes, $"Source file for scene '{scene.Name}' not found.");
        }

        string source = File.ReadAllText(sourcePath);
        return ImportFromSource(source, scene.Name, model, notes);
    }

    public static SceneImportResult ImportFromSource(
        string sourceCode,
        string? targetSceneName = null,
        ProjectModelDescriptor? model = null,
        List<string>? existingNotes = null)
    {
        var notes = existingNotes ?? new List<string>();
        SyntaxTree tree = CSharpSyntaxTree.ParseText(sourceCode);
        if (tree.GetRoot() is not CompilationUnitSyntax root)
        {
            return new SceneImportResult(false, null, model, false, notes, "Could not parse C# syntax tree.");
        }

        TypeDeclarationSyntax? sceneType = root.DescendantNodes()
            .OfType<TypeDeclarationSyntax>()
            .FirstOrDefault(t =>
                (string.IsNullOrWhiteSpace(targetSceneName) ||
                 string.Equals(t.Identifier.Text, targetSceneName, StringComparison.Ordinal)) &&
                t.Members.OfType<MethodDeclarationSyntax>()
                    .Any(m => string.Equals(m.Identifier.Text, "Describe", StringComparison.Ordinal)));

        if (sceneType is null)
        {
            return new SceneImportResult(false, null, model, false, notes, "No class with a Describe(...) method was found.");
        }

        MethodDeclarationSyntax[] describeMethods = sceneType.Members
            .OfType<MethodDeclarationSyntax>()
            .Where(m => string.Equals(m.Identifier.Text, "Describe", StringComparison.Ordinal))
            .ToArray();
        MethodDeclarationSyntax describeMethod =
            describeMethods.FirstOrDefault(m => m.ParameterList.Parameters.Any(p =>
                p.Type is not null && p.Type.ToString().EndsWith("UiBuilder", StringComparison.Ordinal)))
            ?? describeMethods.FirstOrDefault(m => m.DescendantNodes()
                .OfType<InvocationExpressionSyntax>()
                .Any(inv => inv.Expression is MemberAccessExpressionSyntax ma &&
                            string.Equals(ma.Name.Identifier.Text, "OpenElement", StringComparison.Ordinal)))
            ?? describeMethods[0];

        var constants = ExtractClassConstants(sceneType);
        var discoveredStates = new Dictionary<string, SceneStateVariable>(StringComparer.Ordinal);
        ExtractBoolFieldsAsStates(sceneType, discoveredStates);

        var rootNodes = new List<SceneNode>();
        if (describeMethod.Body is not null)
        {
            ExtractNodesFromStatements(
                describeMethod.Body.Statements,
                constants,
                discoveredStates,
                rootNodes,
                notes,
                currentTypeName: sceneType.Identifier.Text);
        }

        if (rootNodes.Count == 0)
        {
            notes.Add("No static UiBuilder.OpenElement calls were extracted; created a starter root container.");
            rootNodes.Add(new SceneNode
            {
                Id = "root",
                Layout = new LayoutSpec
                {
                    Direction = ElementDirection.Column,
                    Width = SizeSpec.Grow,
                    Height = SizeSpec.Grow,
                    Padding = 16,
                    Gap = 10
                },
                Background = new BackgroundSpec(new DrawColorSpec(0.10f, 0.12f, 0.18f), 10)
            });
        }

        float artboardWidth = constants.Floats.TryGetValue("WindowWidth", out float w) && w > 100 ? w : 720f;
        float artboardHeight = constants.Floats.TryGetValue("WindowHeight", out float h) && h > 100 ? h : 480f;
        bool isWindow = sceneType.BaseList?.Types.Any(bt =>
            bt.Type.ToString().Trim().EndsWith("WindowsUiWindow", StringComparison.Ordinal)) == true;

        SceneDocument doc = new()
        {
            Name = sceneType.Identifier.Text,
            Artboard = new ArtboardSpec(artboardWidth, artboardHeight, new DrawColorSpec(0.08f, 0.10f, 0.15f)),
            RootNodes = rootNodes,
            States = discoveredStates.Values.ToArray(),
            TargetKind = isWindow ? ViewTargetKind.Window : ViewTargetKind.Scene
        };

        doc = AttachModelSchemaIfMissing(doc, model);
        notes.Add($"Imported {CountNodes(rootNodes)} element(s) from {sceneType.Identifier.Text}.Describe(...) via Roslyn AST{(isWindow ? " (WindowsUiWindow)" : string.Empty)}.");
        return new SceneImportResult(true, doc, model, LoadedFromSidecar: false, notes);
    }

    public static WidgetImportResult ImportWidget(ProjectWorkspace workspace, WidgetDescriptor widget)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(widget);

        if (string.IsNullOrWhiteSpace(widget.SourceFilePath) || !File.Exists(widget.SourceFilePath))
        {
            return new WidgetImportResult(
                false,
                null,
                null,
                null,
                widget.Parameters,
                Array.Empty<string>(),
                $"Source file for widget '{widget.DisplayName}' not found.");
        }

        string source = File.ReadAllText(widget.SourceFilePath);
        return ImportWidgetFromSource(
            source,
            widget.DeclaringTypeName,
            widget.MethodName,
            workspace.Models,
            widget.Parameters.Count + (widget.AcceptsId ? 1 : 0));
    }

    public static WidgetImportResult ImportWidgetFromSource(
        string sourceCode,
        string? declaringTypeName,
        string methodName,
        IReadOnlyList<ProjectModelDescriptor>? projectModels = null,
        int? expectedNonUiParamCount = null)
    {
        var notes = new List<string>();
        SyntaxTree tree = CSharpSyntaxTree.ParseText(sourceCode);
        if (tree.GetRoot() is not CompilationUnitSyntax root)
        {
            return new WidgetImportResult(false, null, null, null, Array.Empty<WidgetParameterDescriptor>(), notes, "Could not parse C# syntax tree.");
        }

        TypeDeclarationSyntax? declaringType = root.DescendantNodes()
            .OfType<TypeDeclarationSyntax>()
            .FirstOrDefault(t =>
                (string.IsNullOrWhiteSpace(declaringTypeName) ||
                 string.Equals(t.Identifier.Text, declaringTypeName, StringComparison.Ordinal) ||
                 declaringTypeName.EndsWith("." + t.Identifier.Text, StringComparison.Ordinal)) &&
                t.Members.OfType<MethodDeclarationSyntax>()
                    .Any(m => string.Equals(m.Identifier.Text, methodName, StringComparison.Ordinal)));

        if (declaringType is null)
        {
            return new WidgetImportResult(false, null, null, null, Array.Empty<WidgetParameterDescriptor>(), notes, $"Method '{methodName}' was not found.");
        }

        MethodDeclarationSyntax[] matchingMethods = declaringType.Members
            .OfType<MethodDeclarationSyntax>()
            .Where(m => string.Equals(m.Identifier.Text, methodName, StringComparison.Ordinal))
            .ToArray();

        MethodDeclarationSyntax widgetMethod = matchingMethods.FirstOrDefault(m =>
            expectedNonUiParamCount is null ||
            Math.Max(0, m.ParameterList.Parameters.Count - 1) == expectedNonUiParamCount.Value)
            ?? matchingMethods[0];

        var parameters = new List<WidgetParameterDescriptor>();
        var primitiveParamNames = new HashSet<string>(StringComparer.Ordinal);
        ProjectModelDescriptor? boundModel = null;
        string? modelParamName = null;

        SeparatedSyntaxList<ParameterSyntax> paramList = widgetMethod.ParameterList.Parameters;
        for (int i = 0; i < paramList.Count; i++)
        {
            ParameterSyntax p = paramList[i];
            string typeText = p.Type?.ToString().Trim() ?? "object";
            string paramName = p.Identifier.ValueText;

            if (i == 0 && (typeText == "UiBuilder" || typeText.EndsWith(".UiBuilder", StringComparison.Ordinal)))
            {
                continue;
            }

            string? defaultLiteral = p.Default?.Value.ToString().Trim();
            parameters.Add(new WidgetParameterDescriptor(paramName, typeText, defaultLiteral, p.Default is not null));

            string strippedType = typeText.TrimEnd('?');
            int dot = strippedType.LastIndexOf('.');
            string simpleType = dot >= 0 ? strippedType[(dot + 1)..] : strippedType;

            if (boundModel is null && projectModels is not null)
            {
                ProjectModelDescriptor? matchedModel = projectModels.FirstOrDefault(m =>
                    !m.IsEnum &&
                    (string.Equals(m.Name, simpleType, StringComparison.Ordinal) ||
                     string.Equals(m.FullName, strippedType, StringComparison.Ordinal)));
                if (matchedModel is not null)
                {
                    boundModel = matchedModel;
                    modelParamName = paramName;
                    continue;
                }
            }

            primitiveParamNames.Add(paramName);
        }

        if (boundModel is null && parameters.Count > 0)
        {
            var syntheticProps = new List<ProjectModelProperty>();
            foreach (WidgetParameterDescriptor wp in parameters)
            {
                ModelPropertyKind kind = ClassifySimpleType(wp.TypeName);
                string sample = !string.IsNullOrWhiteSpace(wp.DefaultValueLiteral)
                    ? wp.DefaultValueLiteral.Trim('"')
                    : DefaultSampleForParam(wp.Name, kind);
                syntheticProps.Add(new ProjectModelProperty(
                    wp.Name,
                    wp.TypeName,
                    IsNullable: wp.TypeName.EndsWith('?'),
                    kind,
                    EnumValues: Array.Empty<string>(),
                    DefaultSampleValue: sample));
            }

            boundModel = new ProjectModelDescriptor(
                $"{methodName}Params",
                string.Empty,
                $"{methodName}Params",
                string.Empty,
                IsRecord: false,
                IsEnum: false,
                IsAttributeMarked: false,
                syntheticProps,
                Array.Empty<string>());
            notes.Add($"Synthesized parameter model '{boundModel.Name}' ({syntheticProps.Count} param(s)) for live simulation.");
        }
        else if (boundModel is not null)
        {
            notes.Add($"Detected model intent: parameter '{modelParamName}' of type '{boundModel.Name}' ({boundModel.Properties.Count} property/ies).");
        }

        var constants = ExtractClassConstants(declaringType);
        var discoveredStates = new Dictionary<string, SceneStateVariable>(StringComparer.Ordinal);
        ExtractBoolFieldsAsStates(declaringType, discoveredStates);

        var rootNodes = new List<SceneNode>();
        if (widgetMethod.Body is not null)
        {
            ExtractNodesFromStatements(
                widgetMethod.Body.Statements,
                constants,
                discoveredStates,
                rootNodes,
                notes,
                currentTypeName: declaringType.Identifier.Text,
                modelParamName: modelParamName,
                primitiveParamNames: primitiveParamNames);
        }

        // The widget's own element is named by whoever uses it; here it goes by the widget's name, since something
        // clickable needs one.
        if (rootNodes is [{ Id: null, Widget: null } own] && widgetMethod.DescendantNodes().OfType<InvocationExpressionSyntax>()
                .FirstOrDefault(call => call.Expression is MemberAccessExpressionSyntax { Name.Identifier.Text: "OpenElement" }) is
                { ArgumentList.Arguments: [{ Expression: IdentifierNameSyntax { Identifier.Text: "id" or "elementId" } }, ..] })
        {
            rootNodes[0] = own with { Id = ToSafeId(methodName) };
        }

        if (rootNodes.Count == 0)
        {
            notes.Add($"No static UiBuilder elements extracted from '{methodName}'; created starter widget container.");
            rootNodes.Add(new SceneNode
            {
                Id = ToSafeId(methodName),
                Layout = new LayoutSpec
                {
                    Direction = ElementDirection.Column,
                    Width = SizeSpec.Grow,
                    Height = SizeSpec.Grow,
                    Padding = 12,
                    Gap = 8
                },
                Background = new BackgroundSpec(new DrawColorSpec(0.11f, 0.14f, 0.21f), 10),
                Border = new BorderSpec(new DrawColorSpec(0.24f, 0.30f, 0.42f), 1, 10)
            });
        }
        else if (rootNodes.Count > 1)
        {
            rootNodes =
            [
                new SceneNode
                {
                    Id = ToSafeId(methodName),
                    Layout = new LayoutSpec
                    {
                        Direction = ElementDirection.Column,
                        Width = SizeSpec.Grow,
                        Height = SizeSpec.Grow,
                        Padding = 12,
                        Gap = 8
                    },
                    Background = new BackgroundSpec(new DrawColorSpec(0.09f, 0.11f, 0.17f), 10),
                    Children = rootNodes
                }
            ];
        }

        float artboardWidth = 460f;
        float artboardHeight = 340f;
        if (rootNodes.Count == 1)
        {
            SceneNode rootNode = rootNodes[0];
            if (rootNode.Layout.Width.Mode == ElementSizeMode.Fixed && rootNode.Layout.Width.Value > 60f)
            {
                artboardWidth = Math.Clamp(rootNode.Layout.Width.Value + 40f, 320f, 900f);
            }
            if (rootNode.Layout.Height.Mode == ElementSizeMode.Fixed && rootNode.Layout.Height.Value > 60f)
            {
                artboardHeight = Math.Clamp(rootNode.Layout.Height.Value + 40f, 220f, 640f);
            }
        }

        SceneDocument doc = new()
        {
            Name = methodName,
            Artboard = new ArtboardSpec(artboardWidth, artboardHeight, new DrawColorSpec(0.08f, 0.10f, 0.15f)),
            RootNodes = rootNodes,
            States = discoveredStates.Values.ToArray(),
            TargetKind = ViewTargetKind.Scene
        };

        doc = AttachModelSchemaIfMissing(doc, boundModel);
        notes.Add($"Imported {CountNodes(rootNodes)} element(s) from {declaringType.Identifier.Text}.{methodName}(...).");
        return new WidgetImportResult(true, doc, boundModel, modelParamName, parameters, notes);
    }

    private static ModelPropertyKind ClassifySimpleType(string typeName)
    {
        string t = typeName.Trim().TrimEnd('?');
        return t switch
        {
            "bool" or "System.Boolean" => ModelPropertyKind.Bool,
            "int" or "long" or "System.Int32" => ModelPropertyKind.Int,
            "float" or "System.Single" => ModelPropertyKind.Float,
            "double" or "decimal" or "System.Double" => ModelPropertyKind.Double,
            "string" or "System.String" => ModelPropertyKind.String,
            _ => ModelPropertyKind.Complex
        };
    }

    private static string DefaultSampleForParam(string paramName, ModelPropertyKind kind) => kind switch
    {
        ModelPropertyKind.Bool => "true",
        ModelPropertyKind.Int or ModelPropertyKind.Float or ModelPropertyKind.Double => "1",
        _ => $"Sample {paramName}"
    };

    private static string ToSafeId(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "widget-root";
        }

        var sb = new System.Text.StringBuilder(name.Length + 4);
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (char.IsUpper(c) && i > 0)
            {
                sb.Append('-');
            }
            if (char.IsLetterOrDigit(c) || c == '-')
            {
                sb.Append(char.ToLowerInvariant(c));
            }
        }

        return sb.Length > 0 ? sb.ToString() : "widget-root";
    }

    private static string? ResolveDescribeFile(ProjectSceneDescriptor scene)
    {
        if (scene.IsPartial)
        {
            string dir = Path.GetDirectoryName(scene.FilePath) ?? string.Empty;
            string designerFile = Path.Combine(dir, $"{scene.Name}.Designer.cs");
            if (File.Exists(designerFile))
            {
                return designerFile;
            }
        }

        return scene.FilePath;
    }

    private static SceneDocument AttachModelSchemaIfMissing(SceneDocument doc, ProjectModelDescriptor? model)
    {
        if (model is null)
        {
            return doc;
        }

        var samples = new Dictionary<string, string>(StringComparer.Ordinal);
        if (doc.ModelBinding?.SampleValues is { } existing)
        {
            foreach (KeyValuePair<string, string> kvp in existing)
            {
                samples[kvp.Key] = kvp.Value;
            }
        }

        foreach (ProjectModelProperty prop in model.Properties)
        {
            samples.TryAdd(prop.Name, prop.DefaultSampleValue);
        }

        return doc with
        {
            ModelBinding = new SceneModelBindingSpec(
                model.Name,
                string.IsNullOrWhiteSpace(model.Namespace) ? null : model.Namespace,
                doc.ModelBinding?.PropertyName ?? "Model",
                samples)
        };
    }

    private sealed class ClassConstants
    {
        public Dictionary<string, float> Floats { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, DrawColorSpec> Colors { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, (string Family, float Size, int Weight)> TextStyles { get; } = new(StringComparer.Ordinal);
    }

    private static ClassConstants ExtractClassConstants(TypeDeclarationSyntax typeDecl)
    {
        var constants = new ClassConstants();
        foreach (FieldDeclarationSyntax field in typeDecl.Members.OfType<FieldDeclarationSyntax>())
        {
            string fieldType = field.Declaration.Type.ToString();
            foreach (VariableDeclaratorSyntax v in field.Declaration.Variables)
            {
                ExpressionSyntax? init = v.Initializer?.Value;
                if (init is null) continue;

                string name = v.Identifier.Text;
                if (TryEvalFloat(init, constants, out float fVal))
                {
                    constants.Floats[name] = fVal;
                }
                else if (fieldType.Contains("DrawColor", StringComparison.Ordinal) &&
                         TryEvalColor(init, constants, out DrawColorSpec color))
                {
                    constants.Colors[name] = color;
                }
                else if (fieldType.Contains("TextStyle", StringComparison.Ordinal) &&
                         TryEvalTextStyle(init, constants, out var style))
                {
                    constants.TextStyles[name] = style;
                }
            }
        }

        return constants;
    }

    private static void ExtractBoolFieldsAsStates(
        TypeDeclarationSyntax typeDecl,
        Dictionary<string, SceneStateVariable> states)
    {
        foreach (FieldDeclarationSyntax field in typeDecl.Members.OfType<FieldDeclarationSyntax>())
        {
            string fieldType = field.Declaration.Type.ToString().Trim();
            if (fieldType is not ("bool" or "System.Boolean"))
            {
                continue;
            }

            if (field.Modifiers.Any(m => m.IsKind(SyntaxKind.ConstKeyword) || m.IsKind(SyntaxKind.StaticKeyword)))
            {
                continue;
            }

            foreach (VariableDeclaratorSyntax v in field.Declaration.Variables)
            {
                string name = v.Identifier.Text;
                string initial = v.Initializer?.Value.IsKind(SyntaxKind.TrueLiteralExpression) == true ? "true" : "false";
                states.TryAdd(name, new SceneStateVariable(name, StateValueKind.Bool, initial, ["false", "true"]));
            }
        }
    }

    private static void ExtractNodesFromStatements(
        SyntaxList<StatementSyntax> statements,
        ClassConstants constants,
        Dictionary<string, SceneStateVariable> states,
        List<SceneNode> targetList,
        List<string> notes,
        StateCondition? inheritedCondition = null,
        string? currentTypeName = null,
        string? modelParamName = null,
        IReadOnlySet<string>? primitiveParamNames = null)
    {
        foreach (StatementSyntax stmt in statements)
        {
            switch (stmt)
            {
                case UsingStatementSyntax usingStmt:
                {
                    if (TryExtractOpenElement(usingStmt.Expression, constants, modelParamName, primitiveParamNames, out SceneNode? node))
                    {
                        var children = new List<SceneNode>();
                        if (usingStmt.Statement is BlockSyntax block)
                        {
                            ExtractNodesFromStatements(block.Statements, constants, states, children, notes, null, currentTypeName, modelParamName, primitiveParamNames);
                        }
                        else
                        {
                            ExtractNodesFromStatements(new SyntaxList<StatementSyntax>(usingStmt.Statement), constants, states, children, notes, null, currentTypeName, modelParamName, primitiveParamNames);
                        }

                        AddNodeWithUniqueSiblingId(targetList, node! with
                        {
                            VisibleWhen = inheritedCondition ?? node.VisibleWhen,
                            Children = children
                        });
                    }
                    break;
                }

                case IfStatementSyntax ifStmt:
                {
                    StateCondition? cond = TryExtractCondition(ifStmt.Condition, states, modelParamName);
                    if (ifStmt.Statement is BlockSyntax block)
                    {
                        ExtractNodesFromStatements(block.Statements, constants, states, targetList, notes, cond ?? inheritedCondition, currentTypeName, modelParamName, primitiveParamNames);
                    }
                    else
                    {
                        ExtractNodesFromStatements(new SyntaxList<StatementSyntax>(ifStmt.Statement), constants, states, targetList, notes, cond ?? inheritedCondition, currentTypeName, modelParamName, primitiveParamNames);
                    }

                    if (ifStmt.Else is not null)
                    {
                        StateCondition? elseCond = cond is not null ? cond with { Negate = !cond.Negate } : inheritedCondition;
                        if (ifStmt.Else.Statement is BlockSyntax elseBlock)
                        {
                            ExtractNodesFromStatements(elseBlock.Statements, constants, states, targetList, notes, elseCond, currentTypeName, modelParamName, primitiveParamNames);
                        }
                        else
                        {
                            ExtractNodesFromStatements(new SyntaxList<StatementSyntax>(ifStmt.Else.Statement), constants, states, targetList, notes, elseCond, currentTypeName, modelParamName, primitiveParamNames);
                        }
                    }
                    break;
                }

                case ForEachStatementSyntax forEachStmt:
                {
                    if (forEachStmt.Statement is BlockSyntax feBlock)
                    {
                        ExtractNodesFromStatements(feBlock.Statements, constants, states, targetList, notes, inheritedCondition, currentTypeName, modelParamName, primitiveParamNames);
                    }
                    else
                    {
                        ExtractNodesFromStatements(new SyntaxList<StatementSyntax>(forEachStmt.Statement), constants, states, targetList, notes, inheritedCondition, currentTypeName, modelParamName, primitiveParamNames);
                    }
                    break;
                }

                case BlockSyntax nestedBlock:
                    ExtractNodesFromStatements(nestedBlock.Statements, constants, states, targetList, notes, inheritedCondition, currentTypeName, modelParamName, primitiveParamNames);
                    break;

                case ExpressionStatementSyntax exprStmt when exprStmt.Expression is InvocationExpressionSyntax inv:
                {
                    // Detect helper method calls like Label(ui, "title", "Hello", ...) or Button(ui, ...)
                    if (TryExtractHelperInvocation(inv, constants, currentTypeName, modelParamName, primitiveParamNames, out SceneNode? helperNode))
                    {
                        AddNodeWithUniqueSiblingId(targetList, helperNode! with { VisibleWhen = inheritedCondition ?? helperNode.VisibleWhen });
                    }
                    break;
                }
            }
        }
    }

    private static void AddNodeWithUniqueSiblingId(List<SceneNode> targetList, SceneNode node)
    {
        if (string.IsNullOrWhiteSpace(node.Id))
        {
            targetList.Add(node);
            return;
        }

        string candidate = node.Id;
        int suffix = 2;
        while (targetList.Any(existing => string.Equals(existing.Id, candidate, StringComparison.Ordinal)))
        {
            candidate = $"{node.Id}-{suffix++}";
        }

        targetList.Add(string.Equals(candidate, node.Id, StringComparison.Ordinal) ? node : node with { Id = candidate });
    }

    private static bool TryExtractOpenElement(
        ExpressionSyntax? expression,
        ClassConstants constants,
        string? modelParamName,
        IReadOnlySet<string>? primitiveParamNames,
        out SceneNode? node)
    {
        node = null;
        if (expression is not InvocationExpressionSyntax inv)
        {
            return false;
        }

        string methodName = inv.Expression switch
        {
            MemberAccessExpressionSyntax ma => ma.Name.Identifier.Text,
            IdentifierNameSyntax id => id.Identifier.Text,
            _ => string.Empty
        };

        if (!string.Equals(methodName, "OpenElement", StringComparison.Ordinal))
        {
            return false;
        }

        SeparatedSyntaxList<ArgumentSyntax> args = inv.ArgumentList.Arguments;
        string? elementId = null;
        ExpressionSyntax? optionsExpr = null;

        if (args.Count == 1)
        {
            if (TryEvalFriendlyId(args[0].Expression, out string? s))
            {
                elementId = s;
            }
            else
            {
                optionsExpr = args[0].Expression;
            }
        }
        else if (args.Count >= 2)
        {
            TryEvalFriendlyId(args[0].Expression, out elementId);
            optionsExpr = args[1].Expression;
        }

        LayoutSpec layout = new();
        BackgroundSpec? background = null;
        BorderSpec? border = null;
        TextSpec? text = null;
        string? textBinding = null;
        InteractionSpec? interaction = null;
        PaintedSpec? painted = null;
        var looks = new List<NodeStateOverride>();
        // The looks that follow the pointer, each with what it changes.
        void Look(ExpressionSyntax value, Func<NodeStateOverride, ExpressionSyntax, NodeStateOverride> change)
        {
            foreach ((StateCondition when, ExpressionSyntax then) in PointerBranches(value))
            {
                int at = looks.FindIndex(look => look.When == when);
                if (at < 0)
                {
                    looks.Add(new NodeStateOverride(when));
                    at = looks.Count - 1;
                }

                looks[at] = change(looks[at], then);
            }
        }

        if (optionsExpr is BaseObjectCreationExpressionSyntax { Initializer: not null } objCreate)
        {
            foreach (ExpressionSyntax initExpr in objCreate.Initializer.Expressions)
            {
                if (initExpr is not AssignmentExpressionSyntax assign ||
                    assign.Left is not IdentifierNameSyntax propName)
                {
                    continue;
                }

                switch (propName.Identifier.Text)
                {
                    case "Layout":
                        layout = ParseLayout(assign.Right, constants);
                        break;
                    case "Background":
                        background = ParseBackground(assign.Right, constants);
                        Look(assign.Right, (look, then) => look with { Background = ParseBackground(then, constants) });
                        break;
                    case "Border":
                        border = ParseBorder(assign.Right, constants);
                        Look(assign.Right, (look, then) => look with { Border = ParseBorder(then, constants) });
                        break;
                    case "Text":
                        (text, textBinding) = ParseText(assign.Right, constants, modelParamName, primitiveParamNames);
                        Look(assign.Right, (look, then) => look with { Text = ParseText(then, constants, modelParamName, primitiveParamNames).Text });
                        break;
                    case "Interaction":
                        interaction = ParseInteraction(assign.Right, constants);
                        break;
                    case "PaintAspects":
                        painted = ParsePainted(assign.Right);
                        if (assign.Right.DescendantNodesAndSelf().OfType<ConditionalExpressionSyntax>().FirstOrDefault() is { } choice)
                        {
                            Look(choice, (look, then) => look with { Painted = ParsePainted(then) });
                        }

                        break;
                }
            }
        }

        node = new SceneNode
        {
            Id = string.IsNullOrWhiteSpace(elementId) ? null : elementId,
            Layout = layout,
            Background = background,
            Border = border,
            Painted = painted,
            Text = text,
            TextBindingProperty = textBinding,
            Interaction = interaction,
            Overrides = [.. looks.Where(look => look is not { Background: null, Border: null, Text: null, Painted: null })]
        };
        return true;
    }

    // What a value is while the pointer is over or pressing the element, the one that wins last.
    private static IEnumerable<(StateCondition When, ExpressionSyntax Then)> PointerBranches(ExpressionSyntax value)
    {
        while (value is ParenthesizedExpressionSyntax parenthesized)
        {
            value = parenthesized.Expression;
        }

        return value is not ConditionalExpressionSyntax choice ? [] :
            ParsePointer(choice.Condition) is { } when ? PointerBranches(choice.WhenFalse).Append((when, choice.WhenTrue)) :
            PointerBranches(choice.WhenFalse);
    }

    // HoveredElementId == "buy" in a scene, or hovered in a widget; the same for pressed.
    private static StateCondition? ParsePointer(ExpressionSyntax condition)
    {
        bool negate = false;
        while (condition is ParenthesizedExpressionSyntax or PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression })
        {
            negate ^= condition is PrefixUnaryExpressionSyntax;
            condition = condition is PrefixUnaryExpressionSyntax not ? not.Operand : ((ParenthesizedExpressionSyntax)condition).Expression;
        }

        string? asked = condition.ToString();
        if (condition is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.EqualsExpression or (int)SyntaxKind.NotEqualsExpression } compared)
        {
            negate ^= compared.IsKind(SyntaxKind.NotEqualsExpression);
            asked = compared.Left.ToString() is "HoveredElementId" or "PressedElementId" ? compared.Left.ToString() : null;
        }

        string? state = asked switch
        {
            "HoveredElementId" or "hovered" => PointerLooks.Hover,
            "PressedElementId" or "pressed" => PointerLooks.Pressed,
            _ => null
        };
        return state is null ? null : PointerLooks.When(state) with { Negate = negate };
    }

    // GamePieces.Slanted(ui), as the Designer writes it, or new StylePieceAspect(pieces, "slanted", ...) as an app may.
    private static PaintedSpec? ParsePainted(ExpressionSyntax aspects)
    {
        // Of a choice, the piece it has when nothing is happening.
        static bool Chosen(SyntaxNode node) => node.Parent is ConditionalExpressionSyntax choice && node == choice.WhenTrue;
        foreach (ExpressionSyntax aspect in aspects.DescendantNodesAndSelf(node => node == aspects || !Chosen(node)).OfType<ExpressionSyntax>()
            .Where(node => node == aspects || !Chosen(node)))
        {
            if (aspect is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: var owner, Name.Identifier.Text: var piece }, ArgumentList.Arguments.Count: 1 } &&
                owner.ToString().Split('.')[^1] is var pieces && pieces.Length > "Pieces".Length && pieces.EndsWith("Pieces", StringComparison.Ordinal))
            {
                return new PaintedSpec(pieces[..^"Pieces".Length], piece);
            }

            if (aspect is ObjectCreationExpressionSyntax { ArgumentList.Arguments: { Count: >= 2 } arguments } made &&
                made.Type.ToString().Split('.')[^1] == "StylePieceAspect" &&
                arguments[1].Expression is LiteralExpressionSyntax { Token.Value: string name })
            {
                return new PaintedSpec(string.Empty, name, made.ToString());
            }
        }

        return null;
    }

    private static bool TryExtractHelperInvocation(
        InvocationExpressionSyntax inv,
        ClassConstants constants,
        string? currentTypeName,
        string? modelParamName,
        IReadOnlySet<string>? primitiveParamNames,
        out SceneNode? node)
    {
        node = null;
        string name = inv.Expression switch
        {
            MemberAccessExpressionSyntax ma => ma.Name.Identifier.Text,
            IdentifierNameSyntax ident => ident.Identifier.Text,
            _ => string.Empty
        };

        if (string.IsNullOrWhiteSpace(name) ||
            string.Equals(name, "Complete", StringComparison.Ordinal) ||
            string.Equals(name, "OpenElement", StringComparison.Ordinal) ||
            string.Equals(name, "SetLayout", StringComparison.Ordinal))
        {
            return false;
        }

        SeparatedSyntaxList<ArgumentSyntax> args = inv.ArgumentList.Arguments;
        bool takesUi = args.Any(a => string.Equals(a.Expression.ToString(), "ui", StringComparison.Ordinal) ||
                                     string.Equals(a.Expression.ToString(), "builder", StringComparison.Ordinal));
        if (!takesUi)
        {
            return false;
        }

        var positionalArgs = new List<ExpressionSyntax>();
        var namedArgs = new Dictionary<string, ExpressionSyntax>(StringComparer.OrdinalIgnoreCase);
        var stringArgs = new List<string>();
        foreach (ArgumentSyntax arg in args)
        {
            if (arg.NameColon is not null)
            {
                namedArgs[arg.NameColon.Name.Identifier.Text] = arg.Expression;
            }
            else
            {
                positionalArgs.Add(arg.Expression);
            }

            if (TryEvalFriendlyId(arg.Expression, out string? s) && !string.IsNullOrWhiteSpace(s))
            {
                stringArgs.Add(s);
            }
        }

        string id = positionalArgs.Count >= 2 && TryEvalFriendlyId(positionalArgs[1], out string? posId) && !string.IsNullOrWhiteSpace(posId)
            ? posId
            : (stringArgs.Count > 0 ? stringArgs[0] : ToSafeId(name));

        if (name.Contains("Label", StringComparison.OrdinalIgnoreCase))
        {
            string label = stringArgs.Count > 1 ? stringArgs[1] : (stringArgs.Count == 1 ? stringArgs[0] : name);
            string? textBinding = null;
            if (positionalArgs.Count >= 3)
            {
                (string extracted, string? binding) = ExtractTextAndBinding(positionalArgs[2], modelParamName, primitiveParamNames);
                if (!string.IsNullOrWhiteSpace(extracted))
                {
                    label = extracted;
                }
                textBinding = binding;
            }

            bool wrap = namedArgs.TryGetValue("wrap", out ExpressionSyntax? wrapExpr) &&
                        wrapExpr.IsKind(SyntaxKind.TrueLiteralExpression);
            SizeSpec width = SizeSpec.Fit;
            if (namedArgs.TryGetValue("fixedWidth", out ExpressionSyntax? fwExpr) &&
                TryEvalFloat(fwExpr, constants, out float fixedW) && fixedW > 0f)
            {
                width = SizeSpec.Fixed(fixedW);
            }
            else if (wrap)
            {
                width = SizeSpec.Fixed(220f);
            }
            else if (namedArgs.TryGetValue("growWidth", out ExpressionSyntax? gwExpr) &&
                     gwExpr.IsKind(SyntaxKind.TrueLiteralExpression))
            {
                width = SizeSpec.Grow;
            }

            node = new SceneNode
            {
                Id = id,
                Layout = new LayoutSpec { Width = width, Height = SizeSpec.Fit },
                Text = new TextSpec(label, "Segoe UI", 14f, 600, new DrawColorSpec(0.93f, 0.95f, 0.99f), wrap),
                TextBindingProperty = textBinding
            };
            return true;
        }

        if (name.Contains("Button", StringComparison.OrdinalIgnoreCase))
        {
            string label = stringArgs.Count > 1 ? stringArgs[1] : (stringArgs.Count == 1 ? stringArgs[0] : name);
            string? textBinding = null;
            if (positionalArgs.Count >= 3)
            {
                (string extracted, string? binding) = ExtractTextAndBinding(positionalArgs[2], modelParamName, primitiveParamNames);
                if (!string.IsNullOrWhiteSpace(extracted))
                {
                    label = extracted;
                }
                textBinding = binding;
            }

            string action = positionalArgs.Count >= 4 && TryEvalFriendlyId(positionalArgs[3], out string? actId) && !string.IsNullOrWhiteSpace(actId)
                ? actId
                : (stringArgs.Count > 2 ? stringArgs[2] : id);
            node = new SceneNode
            {
                Id = id.StartsWith("btn-", StringComparison.Ordinal) ? id : $"btn-{id}",
                Layout = new LayoutSpec { Direction = ElementDirection.Row, Width = SizeSpec.Fit, Height = SizeSpec.Fixed(34), Padding = 8 },
                Background = new BackgroundSpec(new DrawColorSpec(0.22f, 0.45f, 0.78f), 6),
                Text = new TextSpec(label, "Segoe UI", 13f, 600, new DrawColorSpec(0.96f, 0.98f, 1f)),
                TextBindingProperty = textBinding,
                Interaction = new InteractionSpec(action, 6)
            };
            return true;
        }

        // General widget helper call
        string declaringType = inv.Expression is MemberAccessExpressionSyntax mAccess
            ? mAccess.Expression.ToString()
            : (!string.IsNullOrWhiteSpace(currentTypeName) ? currentTypeName : "Widgets");

        bool hasPositionalId = positionalArgs.Count >= 2 &&
                               TryEvalFriendlyId(positionalArgs[1], out string? posIdCheck) &&
                               !string.IsNullOrWhiteSpace(posIdCheck);
        var capturedArgs = new Dictionary<string, string>(StringComparer.Ordinal);
        int argStart = hasPositionalId ? 2 : 1;
        int capturedPosIdx = 0;
        for (int a = argStart; a < positionalArgs.Count; a++)
        {
            string exprText = ArgumentText(positionalArgs[a]);
            if (!string.IsNullOrWhiteSpace(exprText))
            {
                capturedArgs[$"$arg{capturedPosIdx}"] = exprText;
                capturedPosIdx++;
            }
        }

        foreach (KeyValuePair<string, ExpressionSyntax> kvp in namedArgs)
        {
            if (string.Equals(kvp.Key, "ui", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(kvp.Key, "builder", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(kvp.Key, "id", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string exprText = ArgumentText(kvp.Value);
            if (!string.IsNullOrWhiteSpace(exprText))
            {
                capturedArgs[kvp.Key] = exprText;
            }
        }

        node = new SceneNode
        {
            Id = id,
            Layout = new LayoutSpec { Direction = ElementDirection.Row, Width = SizeSpec.Fixed(140), Height = SizeSpec.Fixed(34), Padding = 6 },
            Background = new BackgroundSpec(new DrawColorSpec(0.14f, 0.22f, 0.36f, 0.9f), 6),
            Border = new BorderSpec(new DrawColorSpec(0.42f, 0.68f, 1f), 1, 6),
            Widget = new WidgetInvocationSpec(
                declaringType,
                name,
                null,
                name,
                AcceptsUiBuilder: true,
                AcceptsId: hasPositionalId || namedArgs.ContainsKey("id"),
                Arguments: capturedArgs.Count > 0 ? capturedArgs : null)
        };
        return true;
    }

    // What a use of a widget passes it; whether the pointer is over or pressing it by the state's name.
    private static string ArgumentText(ExpressionSyntax argument) =>
        ParsePointer(argument) is { Negate: false } when ? when.StateName : argument.ToString().Trim();

    private static bool TryEvalFriendlyId(ExpressionSyntax expr, out string? id)
    {
        if (TryEvalStringLiteral(expr, out id))
        {
            return true;
        }

        // "card-" + book.Key -> "card"
        if (expr is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } add &&
            TryEvalStringLiteral(add.Left, out string? prefix) &&
            !string.IsNullOrWhiteSpace(prefix))
        {
            string trimmed = prefix.Trim().TrimEnd('-', '_', ':');
            if (!string.IsNullOrWhiteSpace(trimmed))
            {
                id = trimmed;
                return true;
            }
        }

        id = null;
        return false;
    }

    private static LayoutSpec ParseLayout(ExpressionSyntax expr, ClassConstants constants)
    {
        ElementDirection direction = ElementDirection.Column;
        float padding = 0;
        float gap = 0;
        SizeSpec width = SizeSpec.Fit;
        SizeSpec height = SizeSpec.Fit;
        ElementAlign alignX = ElementAlign.Start;
        ElementAlign alignY = ElementAlign.Start;
        PaddingSpec? sides = null;
        float aspectRatio = 0;

        if (expr is BaseObjectCreationExpressionSyntax create)
        {
            if (create.ArgumentList is not null)
            {
                var posIndex = 0;
                foreach (ArgumentSyntax arg in create.ArgumentList.Arguments)
                {
                    string? named = arg.NameColon?.Name.Identifier.Text;
                    if (named == "Direction" || (named is null && posIndex == 0))
                    {
                        if (arg.Expression.ToString().Contains("Row", StringComparison.Ordinal))
                        {
                            direction = ElementDirection.Row;
                        }
                    }
                    else if (named == "Padding" || (named is null && posIndex == 1))
                    {
                        if (TryEvalFloat(arg.Expression, constants, out float p)) padding = p;
                    }
                    else if (named == "Gap" || (named is null && posIndex == 2))
                    {
                        if (TryEvalFloat(arg.Expression, constants, out float g)) gap = g;
                    }
                    posIndex++;
                }
            }

            if (create.Initializer is not null)
            {
                foreach (ExpressionSyntax init in create.Initializer.Expressions)
                {
                    if (init is AssignmentExpressionSyntax assign && assign.Left is IdentifierNameSyntax id)
                    {
                        switch (id.Identifier.Text)
                        {
                            case "Direction":
                                if (assign.Right.ToString().Contains("Row", StringComparison.Ordinal)) direction = ElementDirection.Row;
                                break;
                            case "Padding":
                                if (TryEvalFloat(assign.Right, constants, out float p)) padding = p;
                                break;
                            case "Gap":
                                if (TryEvalFloat(assign.Right, constants, out float g)) gap = g;
                                break;
                            case "Width":
                                width = ParseSize(assign.Right, constants);
                                break;
                            case "Height":
                                height = ParseSize(assign.Right, constants);
                                break;
                            case "AlignX":
                                alignX = ParseAlign(assign.Right);
                                break;
                            case "AlignY":
                                alignY = ParseAlign(assign.Right);
                                break;
                            case "Sides":
                                sides = ParseSides(assign.Right, constants);
                                break;
                            case "AspectRatio":
                                if (TryEvalFloat(assign.Right, constants, out float ratio)) aspectRatio = ratio;
                                break;
                        }
                    }
                }
            }
        }

        return new LayoutSpec
        {
            Direction = direction,
            Width = width,
            Height = height,
            Padding = padding,
            Gap = gap,
            AlignX = alignX,
            AlignY = alignY,
            Sides = sides,
            AspectRatio = aspectRatio
        };
    }

    private static SizeSpec ParseSize(ExpressionSyntax expr, ClassConstants constants)
    {
        // ElementSize.Grow with { Min = 120, Max = 480, Shrink = true }
        if (expr is WithExpressionSyntax with)
        {
            SizeSpec size = ParseSize(with.Expression, constants);
            foreach (ExpressionSyntax init in with.Initializer.Expressions)
            {
                if (init is AssignmentExpressionSyntax { Left: IdentifierNameSyntax name } assign)
                {
                    switch (name.Identifier.Text)
                    {
                        case "Min" when TryEvalFloat(assign.Right, constants, out float min):
                            size = size with { Min = min };
                            break;
                        case "Max" when TryEvalFloat(assign.Right, constants, out float max):
                            size = size with { Max = max };
                            break;
                        case "Shrink":
                            size = size with { Shrink = assign.Right.ToString() == "true" };
                            break;
                    }
                }
            }

            return size;
        }

        string text = expr.ToString();
        if (text.Contains("Grow", StringComparison.Ordinal))
        {
            return SizeSpec.Grow;
        }

        if (expr is InvocationExpressionSyntax inv &&
            inv.ArgumentList.Arguments.Count > 0 &&
            TryEvalFloat(inv.ArgumentList.Arguments[0].Expression, constants, out float v))
        {
            string called = inv.Expression.ToString();
            if (called.Contains("Fixed", StringComparison.Ordinal))
            {
                return SizeSpec.Fixed(v);
            }

            if (called.Contains("Percent", StringComparison.Ordinal))
            {
                return SizeSpec.Percent(v);
            }
        }

        return SizeSpec.Fit;
    }

    private static ElementAlign ParseAlign(ExpressionSyntax expr)
    {
        string text = expr.ToString();
        return text.EndsWith("Center", StringComparison.Ordinal) ? ElementAlign.Center
            : text.EndsWith("End", StringComparison.Ordinal) ? ElementAlign.End
            : ElementAlign.Start;
    }

    private static PaddingSpec? ParseSides(ExpressionSyntax expr, ClassConstants constants)
    {
        if (expr is BaseObjectCreationExpressionSyntax { ArgumentList: { } list } && list.Arguments.Count > 0)
        {
            float[] values = new float[4];
            for (int index = 0; index < Math.Min(4, list.Arguments.Count); index++)
            {
                TryEvalFloat(list.Arguments[index].Expression, constants, out values[index]);
            }

            return new PaddingSpec(values[0], values[1], values[2], values[3]);
        }

        if (expr is InvocationExpressionSyntax inv && inv.ArgumentList.Arguments.Count > 0)
        {
            string called = inv.Expression.ToString();
            TryEvalFloat(inv.ArgumentList.Arguments[0].Expression, constants, out float first);
            if (called.EndsWith("All", StringComparison.Ordinal))
            {
                return new PaddingSpec(first, first, first, first);
            }

            if (called.EndsWith("Symmetric", StringComparison.Ordinal) && inv.ArgumentList.Arguments.Count > 1)
            {
                TryEvalFloat(inv.ArgumentList.Arguments[1].Expression, constants, out float second);
                return new PaddingSpec(first, second, first, second);
            }
        }

        return null;
    }

    private static BackgroundSpec? ParseBackground(ExpressionSyntax expr, ClassConstants constants)
    {
        expr = UnwrapConditionalBranch(expr);
        if (expr is BaseObjectCreationExpressionSyntax { ArgumentList: not null } create &&
            create.ArgumentList.Arguments.Count >= 1 &&
            TryEvalColor(create.ArgumentList.Arguments[0].Expression, constants, out DrawColorSpec color))
        {
            float radius = 0;
            if (create.ArgumentList.Arguments.Count >= 2)
            {
                TryEvalFloat(create.ArgumentList.Arguments[1].Expression, constants, out radius);
            }
            return new BackgroundSpec(color, radius);
        }

        return null;
    }

    private static BorderSpec? ParseBorder(ExpressionSyntax expr, ClassConstants constants)
    {
        expr = UnwrapConditionalBranch(expr);
        if (expr is BaseObjectCreationExpressionSyntax { ArgumentList: not null } create &&
            create.ArgumentList.Arguments.Count >= 1 &&
            TryEvalColor(create.ArgumentList.Arguments[0].Expression, constants, out DrawColorSpec color))
        {
            float width = 1;
            float radius = 0;
            if (create.ArgumentList.Arguments.Count >= 2)
            {
                TryEvalFloat(create.ArgumentList.Arguments[1].Expression, constants, out width);
            }
            if (create.ArgumentList.Arguments.Count >= 3)
            {
                TryEvalFloat(create.ArgumentList.Arguments[2].Expression, constants, out radius);
            }
            return new BorderSpec(color, width, radius);
        }

        return null;
    }

    private static (TextSpec? Text, string? Binding) ParseText(
        ExpressionSyntax expr,
        ClassConstants constants,
        string? modelParamName = null,
        IReadOnlySet<string>? primitiveParamNames = null)
    {
        expr = UnwrapConditionalBranch(expr);
        if (expr is not BaseObjectCreationExpressionSyntax { ArgumentList: not null } create ||
            create.ArgumentList.Arguments.Count == 0)
        {
            return (null, null);
        }

        SeparatedSyntaxList<ArgumentSyntax> args = create.ArgumentList.Arguments;
        (string content, string? binding) = ExtractTextAndBinding(args[0].Expression, modelParamName, primitiveParamNames);

        string family = "Segoe UI";
        float size = 14f;
        int weight = 400;
        if (args.Count >= 2 && TryEvalTextStyle(args[1].Expression, constants, out var style))
        {
            (family, size, weight) = style;
        }

        DrawColorSpec color = new(0.93f, 0.95f, 0.99f);
        if (args.Count >= 3 && TryEvalColor(args[2].Expression, constants, out DrawColorSpec parsedColor))
        {
            color = parsedColor;
        }

        bool wrap = args.Count >= 4 && args[3].Expression.IsKind(SyntaxKind.TrueLiteralExpression);
        return (new TextSpec(content, family, size, weight, color, wrap), binding);
    }

    private static (string Content, string? Binding) ExtractTextAndBinding(
        ExpressionSyntax expr,
        string? modelParamName = null,
        IReadOnlySet<string>? primitiveParamNames = null)
    {
        while (expr is ParenthesizedExpressionSyntax paren)
        {
            expr = paren.Expression;
        }

        if (TryEvalStringLiteral(expr, out string? lit))
        {
            return (lit ?? string.Empty, null);
        }

        // Ternary: book.Downloaded ? "Download again" : "Download"
        if (expr is ConditionalExpressionSyntax ternary)
        {
            if (TryEvalStringLiteral(ternary.WhenFalse, out string? whenFalse) && !string.IsNullOrWhiteSpace(whenFalse))
            {
                return (whenFalse, null);
            }
            if (TryEvalStringLiteral(ternary.WhenTrue, out string? whenTrue) && !string.IsNullOrWhiteSpace(whenTrue))
            {
                return (whenTrue, null);
            }
        }

        // Helper wrapper like Shorten(book.Title, 55)
        if (expr is InvocationExpressionSyntax wrapInv && wrapInv.ArgumentList.Arguments.Count >= 1)
        {
            string? innerProp = TryExtractModelPropertyName(wrapInv.ArgumentList.Arguments[0].Expression, modelParamName, primitiveParamNames);
            if (!string.IsNullOrWhiteSpace(innerProp))
            {
                return (innerProp, innerProp);
            }
        }

        // "Author: " + Shorten(book.Authors, 42) or "Group: " + (book.ManualGroup ?? "None")
        if (expr is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } add)
        {
            (string leftContent, string? leftBinding) = ExtractTextAndBinding(add.Left, modelParamName, primitiveParamNames);
            (string rightContent, string? rightBinding) = ExtractTextAndBinding(add.Right, modelParamName, primitiveParamNames);
            if (!string.IsNullOrWhiteSpace(leftBinding) || !string.IsNullOrWhiteSpace(rightBinding))
            {
                string leftPart = string.IsNullOrWhiteSpace(leftBinding) ? leftContent : (leftBinding.Contains('{') ? leftBinding : $"{{{leftBinding}}}");
                string rightPart = string.IsNullOrWhiteSpace(rightBinding) ? rightContent : (rightBinding.Contains('{') ? rightBinding : $"{{{rightBinding}}}");
                string template = leftPart + rightPart;
                return (template, template);
            }
        }

        // Model?.Title ?? "Fallback" or book.ManualGroup ?? "None"
        if (expr is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } coalesce)
        {
            string fallback = TryEvalStringLiteral(coalesce.Right, out string? fb) ? (fb ?? string.Empty) : string.Empty;
            string? prop = TryExtractModelPropertyName(coalesce.Left, modelParamName, primitiveParamNames);
            if (!string.IsNullOrWhiteSpace(prop))
            {
                return (fallback, prop);
            }
        }

        // $"Items: {Model?.ItemCount}" or $"{groupName} · {filtered.Count} books"
        if (expr is InterpolatedStringExpressionSyntax interp)
        {
            var parts = new List<string>();
            bool foundModelProp = false;
            foreach (InterpolatedStringContentSyntax part in interp.Contents)
            {
                if (part is InterpolatedStringTextSyntax textPart)
                {
                    parts.Add(textPart.TextToken.ValueText);
                }
                else if (part is InterpolationSyntax hole)
                {
                    string? prop = TryExtractModelPropertyName(hole.Expression, modelParamName, primitiveParamNames);
                    if (!string.IsNullOrWhiteSpace(prop))
                    {
                        parts.Add($"{{{prop}}}");
                        foundModelProp = true;
                    }
                    else
                    {
                        parts.Add($"{{{hole.Expression}}}");
                    }
                }
            }

            string combined = string.Concat(parts);
            return foundModelProp ? (combined, combined) : (combined, null);
        }

        string? directProp = TryExtractModelPropertyName(expr, modelParamName, primitiveParamNames);
        if (!string.IsNullOrWhiteSpace(directProp))
        {
            return (directProp, directProp);
        }

        return (expr.ToString(), null);
    }

    private static string? TryExtractModelPropertyName(
        ExpressionSyntax expr,
        string? modelParamName = null,
        IReadOnlySet<string>? primitiveParamNames = null)
    {
        while (expr is ParenthesizedExpressionSyntax paren)
        {
            expr = paren.Expression;
        }

        // Strip .ToString()
        if (expr is InvocationExpressionSyntax inv &&
            inv.Expression is MemberAccessExpressionSyntax maToStr &&
            maToStr.Name.Identifier.Text == "ToString")
        {
            expr = maToStr.Expression;
        }
        else if (expr is ConditionalAccessExpressionSyntax condToStr &&
                 condToStr.WhenNotNull is InvocationExpressionSyntax)
        {
            expr = condToStr.Expression;
        }

        // Direct primitive parameter reference (e.g. groupName)
        if (expr is IdentifierNameSyntax directId &&
            primitiveParamNames is not null &&
            primitiveParamNames.Contains(directId.Identifier.Text))
        {
            return directId.Identifier.Text;
        }

        // Model?.Title or model?.Title or book?.Title
        if (expr is ConditionalAccessExpressionSyntax cond)
        {
            string left = cond.Expression.ToString();
            if (IsModelReceiver(left, modelParamName))
            {
                if (cond.WhenNotNull is MemberBindingExpressionSyntax mb)
                {
                    return mb.Name.Identifier.Text;
                }
                if (cond.WhenNotNull is ConditionalAccessExpressionSyntax nested &&
                    nested.Expression is MemberBindingExpressionSyntax nestedMb)
                {
                    return nestedMb.Name.Identifier.Text;
                }
            }
        }

        // Model.Title or model.Title or book.Title
        if (expr is MemberAccessExpressionSyntax ma)
        {
            string left = ma.Expression.ToString();
            if (IsModelReceiver(left, modelParamName))
            {
                return ma.Name.Identifier.Text;
            }
        }

        return null;
    }

    private static bool IsModelReceiver(string receiver, string? modelParamName) =>
        receiver.EndsWith("Model", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(receiver, "model", StringComparison.OrdinalIgnoreCase) ||
        (!string.IsNullOrWhiteSpace(modelParamName) && string.Equals(receiver, modelParamName, StringComparison.Ordinal));

    private static InteractionSpec? ParseInteraction(ExpressionSyntax expr, ClassConstants constants)
    {
        expr = UnwrapConditionalBranch(expr);
        if (expr is BaseObjectCreationExpressionSyntax { ArgumentList: not null } create &&
            create.ArgumentList.Arguments.Count >= 1 &&
            TryEvalStringLiteral(create.ArgumentList.Arguments[0].Expression, out string? action) &&
            !string.IsNullOrWhiteSpace(action))
        {
            float radius = 0;
            if (create.ArgumentList.Arguments.Count >= 2)
            {
                TryEvalFloat(create.ArgumentList.Arguments[1].Expression, constants, out radius);
            }
            return new InteractionSpec(action, radius);
        }

        return null;
    }

    private static StateCondition? TryExtractCondition(
        ExpressionSyntax conditionExpr,
        Dictionary<string, SceneStateVariable> states,
        string? modelParamName = null)
    {
        if (conditionExpr is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression } notExpr)
        {
            if (notExpr.Operand is IdentifierNameSyntax negId && states.ContainsKey(negId.Identifier.Text))
            {
                return new StateCondition(negId.Identifier.Text, "true", Negate: true);
            }

            string? negModelProp = TryExtractModelPropertyName(notExpr.Operand, modelParamName);
            if (!string.IsNullOrWhiteSpace(negModelProp))
            {
                return new StateCondition($"$model.{negModelProp}", "true", Negate: true);
            }
        }

        if (conditionExpr is IdentifierNameSyntax id && states.ContainsKey(id.Identifier.Text))
        {
            return new StateCondition(id.Identifier.Text, "true", Negate: false);
        }

        // Direct bool model property: if (book.Downloaded)
        string? directBoolProp = TryExtractModelPropertyName(conditionExpr, modelParamName);
        if (!string.IsNullOrWhiteSpace(directBoolProp))
        {
            return new StateCondition($"$model.{directBoolProp}", "true", Negate: false);
        }

        // Pattern check: book.Authors is not null / book.Authors is null
        if (conditionExpr is IsPatternExpressionSyntax isPat)
        {
            string? patProp = TryExtractModelPropertyName(isPat.Expression, modelParamName);
            if (!string.IsNullOrWhiteSpace(patProp))
            {
                string patText = isPat.Pattern.ToString().Trim();
                if (string.Equals(patText, "not null", StringComparison.Ordinal))
                {
                    return new StateCondition($"$model.{patProp}", string.Empty, Negate: true);
                }
                if (string.Equals(patText, "null", StringComparison.Ordinal))
                {
                    return new StateCondition($"$model.{patProp}", string.Empty, Negate: false);
                }
            }
        }

        if (conditionExpr is BinaryExpressionSyntax bin &&
            (bin.IsKind(SyntaxKind.EqualsExpression) || bin.IsKind(SyntaxKind.NotEqualsExpression)))
        {
            bool negate = bin.IsKind(SyntaxKind.NotEqualsExpression);
            string? modelProp = TryExtractModelPropertyName(bin.Left, modelParamName);
            if (!string.IsNullOrWhiteSpace(modelProp))
            {
                string rightText = bin.Right.ToString().Trim();
                int dot = rightText.LastIndexOf('.');
                string expected = dot >= 0 ? rightText[(dot + 1)..] : rightText.Trim('"');
                return new StateCondition($"$model.{modelProp}", expected, negate);
            }
        }

        return null;
    }

    private static ExpressionSyntax UnwrapConditionalBranch(ExpressionSyntax expr)
    {
        while (expr is ParenthesizedExpressionSyntax paren)
        {
            expr = paren.Expression;
        }

        if (expr is ConditionalExpressionSyntax ternary)
        {
            return UnwrapConditionalBranch(ternary.WhenFalse);
        }

        return expr;
    }

    private static bool TryEvalTextStyle(
        ExpressionSyntax expr,
        ClassConstants constants,
        out (string Family, float Size, int Weight) style)
    {
        style = ("Segoe UI", 14f, 400);
        if (expr is IdentifierNameSyntax id && constants.TextStyles.TryGetValue(id.Identifier.Text, out style))
        {
            return true;
        }

        if (expr is BaseObjectCreationExpressionSyntax { ArgumentList: not null } create &&
            create.ArgumentList.Arguments.Count >= 2)
        {
            string family = TryEvalStringLiteral(create.ArgumentList.Arguments[0].Expression, out string? f) && !string.IsNullOrWhiteSpace(f)
                ? f
                : "Segoe UI";
            float size = TryEvalFloat(create.ArgumentList.Arguments[1].Expression, constants, out float s) ? s : 14f;
            int weight = create.ArgumentList.Arguments.Count >= 3 &&
                         TryEvalFloat(create.ArgumentList.Arguments[2].Expression, constants, out float w)
                ? (int)Math.Round(w)
                : 400;
            style = (family, size, weight);
            return true;
        }

        return false;
    }

    private static bool TryEvalColor(ExpressionSyntax expr, ClassConstants constants, out DrawColorSpec color)
    {
        color = default;
        if (expr is IdentifierNameSyntax id && constants.Colors.TryGetValue(id.Identifier.Text, out color))
        {
            return true;
        }

        if (expr is BaseObjectCreationExpressionSyntax { ArgumentList: not null } create &&
            create.ArgumentList.Arguments.Count >= 3 &&
            TryEvalFloat(create.ArgumentList.Arguments[0].Expression, constants, out float r) &&
            TryEvalFloat(create.ArgumentList.Arguments[1].Expression, constants, out float g) &&
            TryEvalFloat(create.ArgumentList.Arguments[2].Expression, constants, out float b))
        {
            float a = 1f;
            if (create.ArgumentList.Arguments.Count >= 4)
            {
                TryEvalFloat(create.ArgumentList.Arguments[3].Expression, constants, out a);
            }
            color = new DrawColorSpec(r, g, b, a);
            return true;
        }

        return false;
    }

    private static bool TryEvalFloat(ExpressionSyntax expr, ClassConstants constants, out float value)
    {
        value = 0f;
        if (expr is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.UnaryMinusExpression } neg &&
            TryEvalFloat(neg.Operand, constants, out float inner))
        {
            value = -inner;
            return true;
        }

        if (expr is LiteralExpressionSyntax lit &&
            lit.IsKind(SyntaxKind.NumericLiteralExpression) &&
            float.TryParse(lit.Token.ValueText, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            return true;
        }

        if (expr is IdentifierNameSyntax id && constants.Floats.TryGetValue(id.Identifier.Text, out value))
        {
            return true;
        }

        return false;
    }

    private static bool TryEvalStringLiteral(ExpressionSyntax expr, out string? value)
    {
        value = null;
        if (expr is LiteralExpressionSyntax lit && lit.IsKind(SyntaxKind.StringLiteralExpression))
        {
            value = lit.Token.ValueText;
            return true;
        }

        return false;
    }

    private static int CountNodes(IReadOnlyList<SceneNode> nodes)
    {
        int total = 0;
        foreach (SceneNode n in nodes)
        {
            total += 1 + CountNodes(n.Children);
        }
        return total;
    }
}
