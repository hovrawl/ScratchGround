using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using ScratchGround;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Persistence;

namespace ScratchGround.Designer.Project;

public sealed record SceneImportResult(
    bool Succeeded,
    SceneDocument? Document,
    ProjectModelDescriptor? BoundModel,
    bool LoadedFromSidecar,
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

        MethodDeclarationSyntax describeMethod = sceneType.Members
            .OfType<MethodDeclarationSyntax>()
            .First(m => string.Equals(m.Identifier.Text, "Describe", StringComparison.Ordinal));

        var constants = ExtractClassConstants(sceneType);
        var discoveredStates = new Dictionary<string, SceneStateVariable>(StringComparer.Ordinal);
        ExtractBoolFieldsAsStates(sceneType, discoveredStates);

        var rootNodes = new List<SceneNode>();
        if (describeMethod.Body is not null)
        {
            ExtractNodesFromStatements(describeMethod.Body.Statements, constants, discoveredStates, rootNodes, notes);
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
        StateCondition? inheritedCondition = null)
    {
        foreach (StatementSyntax stmt in statements)
        {
            switch (stmt)
            {
                case UsingStatementSyntax usingStmt:
                {
                    if (TryExtractOpenElement(usingStmt.Expression, constants, out SceneNode? node))
                    {
                        var children = new List<SceneNode>();
                        if (usingStmt.Statement is BlockSyntax block)
                        {
                            ExtractNodesFromStatements(block.Statements, constants, states, children, notes);
                        }
                        else
                        {
                            ExtractNodesFromStatements(new SyntaxList<StatementSyntax>(usingStmt.Statement), constants, states, children, notes);
                        }

                        targetList.Add(node! with
                        {
                            VisibleWhen = inheritedCondition ?? node.VisibleWhen,
                            Children = children
                        });
                    }
                    break;
                }

                case IfStatementSyntax ifStmt:
                {
                    StateCondition? cond = TryExtractCondition(ifStmt.Condition, states);
                    if (ifStmt.Statement is BlockSyntax block)
                    {
                        ExtractNodesFromStatements(block.Statements, constants, states, targetList, notes, cond ?? inheritedCondition);
                    }
                    else
                    {
                        ExtractNodesFromStatements(new SyntaxList<StatementSyntax>(ifStmt.Statement), constants, states, targetList, notes, cond ?? inheritedCondition);
                    }
                    break;
                }

                case BlockSyntax nestedBlock:
                    ExtractNodesFromStatements(nestedBlock.Statements, constants, states, targetList, notes, inheritedCondition);
                    break;

                case ExpressionStatementSyntax exprStmt when exprStmt.Expression is InvocationExpressionSyntax inv:
                {
                    // Detect helper method calls like Label(ui, "title", "Hello", ...) or Button(ui, ...)
                    if (TryExtractHelperInvocation(inv, constants, out SceneNode? helperNode))
                    {
                        targetList.Add(helperNode! with { VisibleWhen = inheritedCondition ?? helperNode.VisibleWhen });
                    }
                    break;
                }
            }
        }
    }

    private static bool TryExtractOpenElement(
        ExpressionSyntax? expression,
        ClassConstants constants,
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
            if (TryEvalStringLiteral(args[0].Expression, out string? s))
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
            TryEvalStringLiteral(args[0].Expression, out elementId);
            optionsExpr = args[1].Expression;
        }

        LayoutSpec layout = new();
        BackgroundSpec? background = null;
        BorderSpec? border = null;
        TextSpec? text = null;
        string? textBinding = null;
        InteractionSpec? interaction = null;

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
                        break;
                    case "Border":
                        border = ParseBorder(assign.Right, constants);
                        break;
                    case "Text":
                        (text, textBinding) = ParseText(assign.Right, constants);
                        break;
                    case "Interaction":
                        interaction = ParseInteraction(assign.Right, constants);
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
            Text = text,
            TextBindingProperty = textBinding,
            Interaction = interaction
        };
        return true;
    }

    private static bool TryExtractHelperInvocation(
        InvocationExpressionSyntax inv,
        ClassConstants constants,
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

        var stringArgs = new List<string>();
        foreach (ArgumentSyntax arg in args)
        {
            if (TryEvalStringLiteral(arg.Expression, out string? s) && !string.IsNullOrWhiteSpace(s))
            {
                stringArgs.Add(s);
            }
        }

        string id = stringArgs.Count > 0 ? stringArgs[0] : name.ToLowerInvariant();
        string label = stringArgs.Count > 1 ? stringArgs[1] : (stringArgs.Count == 1 ? stringArgs[0] : name);

        if (name.Contains("Label", StringComparison.OrdinalIgnoreCase))
        {
            node = new SceneNode
            {
                Id = id,
                Layout = new LayoutSpec { Width = SizeSpec.Fit, Height = SizeSpec.Fit },
                Text = new TextSpec(label, "Segoe UI", 14f, 600, new DrawColorSpec(0.93f, 0.95f, 0.99f))
            };
            return true;
        }

        if (name.Contains("Button", StringComparison.OrdinalIgnoreCase))
        {
            string action = stringArgs.Count > 2 ? stringArgs[2] : id;
            node = new SceneNode
            {
                Id = $"btn-{id}",
                Layout = new LayoutSpec { Direction = ElementDirection.Row, Width = SizeSpec.Fit, Height = SizeSpec.Fixed(34), Padding = 8 },
                Background = new BackgroundSpec(new DrawColorSpec(0.22f, 0.45f, 0.78f), 6),
                Text = new TextSpec(label, "Segoe UI", 13f, 600, new DrawColorSpec(0.96f, 0.98f, 1f)),
                Interaction = new InteractionSpec(action, 6)
            };
            return true;
        }

        // General widget helper call
        string declaringType = inv.Expression is MemberAccessExpressionSyntax mAccess
            ? mAccess.Expression.ToString()
            : "Widgets";

        node = new SceneNode
        {
            Id = id,
            Layout = new LayoutSpec { Direction = ElementDirection.Row, Width = SizeSpec.Fixed(140), Height = SizeSpec.Fixed(34), Padding = 6 },
            Background = new BackgroundSpec(new DrawColorSpec(0.14f, 0.22f, 0.36f, 0.9f), 6),
            Border = new BorderSpec(new DrawColorSpec(0.42f, 0.68f, 1f), 1, 6),
            Widget = new WidgetInvocationSpec(declaringType, name, null, name, AcceptsUiBuilder: true, AcceptsId: stringArgs.Count > 0)
        };
        return true;
    }

    private static LayoutSpec ParseLayout(ExpressionSyntax expr, ClassConstants constants)
    {
        ElementDirection direction = ElementDirection.Column;
        float padding = 0;
        float gap = 0;
        SizeSpec width = SizeSpec.Fit;
        SizeSpec height = SizeSpec.Fit;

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
            Gap = gap
        };
    }

    private static SizeSpec ParseSize(ExpressionSyntax expr, ClassConstants constants)
    {
        string text = expr.ToString();
        if (text.Contains("Grow", StringComparison.Ordinal))
        {
            return SizeSpec.Grow;
        }

        if (expr is InvocationExpressionSyntax inv &&
            inv.Expression.ToString().Contains("Fixed", StringComparison.Ordinal) &&
            inv.ArgumentList.Arguments.Count > 0 &&
            TryEvalFloat(inv.ArgumentList.Arguments[0].Expression, constants, out float v))
        {
            return SizeSpec.Fixed(v);
        }

        return SizeSpec.Fit;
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

    private static (TextSpec? Text, string? Binding) ParseText(ExpressionSyntax expr, ClassConstants constants)
    {
        expr = UnwrapConditionalBranch(expr);
        if (expr is not BaseObjectCreationExpressionSyntax { ArgumentList: not null } create ||
            create.ArgumentList.Arguments.Count == 0)
        {
            return (null, null);
        }

        SeparatedSyntaxList<ArgumentSyntax> args = create.ArgumentList.Arguments;
        (string content, string? binding) = ExtractTextAndBinding(args[0].Expression);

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

    private static (string Content, string? Binding) ExtractTextAndBinding(ExpressionSyntax expr)
    {
        if (TryEvalStringLiteral(expr, out string? lit))
        {
            return (lit ?? string.Empty, null);
        }

        // Model?.Title ?? "Fallback"
        if (expr is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } coalesce)
        {
            string fallback = TryEvalStringLiteral(coalesce.Right, out string? fb) ? (fb ?? string.Empty) : string.Empty;
            string? prop = TryExtractModelPropertyName(coalesce.Left);
            if (!string.IsNullOrWhiteSpace(prop))
            {
                return (fallback, prop);
            }
        }

        // $"Items: {Model?.ItemCount}"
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
                    string? prop = TryExtractModelPropertyName(hole.Expression);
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

        string? directProp = TryExtractModelPropertyName(expr);
        if (!string.IsNullOrWhiteSpace(directProp))
        {
            return (directProp, directProp);
        }

        return (expr.ToString(), null);
    }

    private static string? TryExtractModelPropertyName(ExpressionSyntax expr)
    {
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

        // Model?.Title or model?.Title
        if (expr is ConditionalAccessExpressionSyntax cond)
        {
            string left = cond.Expression.ToString();
            if (left.EndsWith("Model", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(left, "model", StringComparison.OrdinalIgnoreCase))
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

        // Model.Title or model.Title
        if (expr is MemberAccessExpressionSyntax ma)
        {
            string left = ma.Expression.ToString();
            if (left.EndsWith("Model", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(left, "model", StringComparison.OrdinalIgnoreCase))
            {
                return ma.Name.Identifier.Text;
            }
        }

        return null;
    }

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
        Dictionary<string, SceneStateVariable> states)
    {
        if (conditionExpr is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression } notExpr &&
            notExpr.Operand is IdentifierNameSyntax negId &&
            states.ContainsKey(negId.Identifier.Text))
        {
            return new StateCondition(negId.Identifier.Text, "true", Negate: true);
        }

        if (conditionExpr is IdentifierNameSyntax id && states.ContainsKey(id.Identifier.Text))
        {
            return new StateCondition(id.Identifier.Text, "true", Negate: false);
        }

        if (conditionExpr is BinaryExpressionSyntax bin &&
            (bin.IsKind(SyntaxKind.EqualsExpression) || bin.IsKind(SyntaxKind.NotEqualsExpression)))
        {
            bool negate = bin.IsKind(SyntaxKind.NotEqualsExpression);
            string? modelProp = TryExtractModelPropertyName(bin.Left);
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
