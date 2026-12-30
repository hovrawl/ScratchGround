using System.Globalization;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using ScratchGround.Designer.Widgets;

namespace ScratchGround.Designer.Project;

public enum ModelPropertyKind
{
    String,
    Bool,
    Int,
    Float,
    Double,
    Enum,
    Collection,
    Complex
}

public sealed record ProjectWindowDescriptor(
    string Name,
    string Namespace,
    string FilePath,
    string? ReferencedSceneTypeName,
    float? InitialWidth,
    float? InitialHeight);

public sealed record ProjectSceneDescriptor(
    string Name,
    string Namespace,
    string FilePath,
    string DisplayName,
    string? ModelTypeName,
    string? SidecarJsonPath,
    bool IsPartial,
    bool HasDescribeMethod,
    bool IsAttributeMarked,
    IReadOnlyList<string> ReferencedModelTypeNames,
    bool IsWindow = false);

public sealed record ProjectModelProperty(
    string Name,
    string TypeName,
    bool IsNullable,
    ModelPropertyKind Kind,
    IReadOnlyList<string> EnumValues,
    string DefaultSampleValue);

public sealed record ProjectModelDescriptor(
    string Name,
    string Namespace,
    string FullName,
    string FilePath,
    bool IsRecord,
    bool IsEnum,
    bool IsAttributeMarked,
    IReadOnlyList<ProjectModelProperty> Properties,
    IReadOnlyList<string> EnumValues);

public sealed record ProjectShapeDescriptor(
    string Name,
    string Namespace,
    string FilePath,
    string DisplayName,
    string Category,
    bool ImplementsPaintAspect,
    bool IsAttributeMarked);

public sealed record ProjectAnimationDescriptor(
    string Name,
    string DeclaringTypeName,
    string Namespace,
    string FilePath,
    string DisplayName,
    string Kind,
    bool IsAttributeMarked);

public sealed record ProjectActionArgDescriptor(string Name, string TypeName);

public sealed record ProjectActionDescriptor(
    string Name,
    string ActionKey,
    string DeclaringTypeName,
    string Namespace,
    string FilePath,
    string? PayloadTypeName,
    IReadOnlyList<ProjectActionArgDescriptor> PayloadArgs,
    string Category,
    bool IsAttributeMarked);

public sealed record ProjectWorkspace(
    string ProjectFilePath,
    string ProjectDirectory,
    string ProjectName,
    string RootNamespace,
    string TargetFramework,
    bool ReferencesScratchGroundUi,
    DateTimeOffset LoadedAtUtc,
    IReadOnlyList<ProjectWindowDescriptor> Windows,
    IReadOnlyList<ProjectSceneDescriptor> Scenes,
    IReadOnlyList<ProjectModelDescriptor> Models,
    IReadOnlyList<WidgetDescriptor> Widgets,
    IReadOnlyList<ProjectShapeDescriptor> Shapes,
    IReadOnlyList<ProjectAnimationDescriptor> Animations,
    IReadOnlyList<string> SidecarSceneFiles,
    IReadOnlyList<string> Diagnostics,
    IReadOnlyList<ProjectActionDescriptor>? Actions = null)
{
    /// <summary>Whether the project references ScratchGround.Style, which draws painted elements.</summary>
    internal bool ReferencesScratchGroundStyle { get; init; }

    public IReadOnlyList<ProjectActionDescriptor> EffectiveActions => Actions ?? Array.Empty<ProjectActionDescriptor>();
    public ProjectModelDescriptor? FindModel(string? nameOrFullName)
    {
        if (string.IsNullOrWhiteSpace(nameOrFullName))
        {
            return null;
        }

        string trimmed = nameOrFullName.Trim().TrimEnd('?');
        return Models.FirstOrDefault(m =>
                   string.Equals(m.FullName, trimmed, StringComparison.Ordinal))
               ?? Models.FirstOrDefault(m =>
                   string.Equals(m.Name, trimmed, StringComparison.Ordinal));
    }

    public ProjectSceneDescriptor? FindScene(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        return Scenes.FirstOrDefault(s => string.Equals(s.Name, name.Trim(), StringComparison.Ordinal));
    }

    public ProjectModelDescriptor? ResolveModelForScene(ProjectSceneDescriptor scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        if (!string.IsNullOrWhiteSpace(scene.ModelTypeName))
        {
            ProjectModelDescriptor? explicitModel = FindModel(scene.ModelTypeName);
            if (explicitModel is not null)
            {
                return explicitModel;
            }
        }

        foreach (string referenced in scene.ReferencedModelTypeNames)
        {
            ProjectModelDescriptor? candidate = FindModel(referenced);
            if (candidate is not null && !candidate.IsEnum && candidate.Properties.Count > 0)
            {
                return candidate;
            }
        }

        return null;
    }
}

public static class ProjectWorkspaceLoader
{
    private static readonly HashSet<string> BuiltInPrimitiveTypes = new(StringComparer.Ordinal)
    {
        "string", "String", "System.String",
        "bool", "Boolean", "System.Boolean",
        "int", "Int32", "System.Int32",
        "long", "Int64", "System.Int64",
        "short", "Int16", "System.Int16",
        "byte", "Byte", "System.Byte",
        "float", "Single", "System.Single",
        "double", "Double", "System.Double",
        "decimal", "Decimal", "System.Decimal",
        "object", "Object", "System.Object",
        "void", "Guid", "DateTime", "DateTimeOffset", "TimeSpan"
    };

    private static readonly HashSet<string> UiInfrastructureTypes = new(StringComparer.Ordinal)
    {
        "UiBuilder", "ElementDescription", "ElementOptions", "ElementLayout", "ElementSize",
        "ElementBackground", "ElementBorder", "ElementText", "ElementImage", "ElementInteraction",
        "ElementFrame", "ArrangedElement", "DrawColor", "DrawRect", "DrawPoint", "TextStyle",
        "TextEditor", "ITextMeasurer", "ITextLayoutMeasurer", "ITextEditorLayout", "ITextClipboard",
        "WindowsTextClipboard", "WindowsUiWindow", "WindowsUiHost", "WindowsUiHostOptions",
        "WindowsUiInputEvent", "WindowsUiSurfaceAnimation", "WindowsUiSurfacePresentation",
        "UiLayout", "ElementAspectRenderer", "IElementPaintAspect",
        "ScalarTransition", "BoundsTransition", "ScalarKeyframeCurve", "ScalarKeyframe",
        "PixelImage", "PixelSize", "ScreenPixelRect"
    };

    public static ProjectWorkspace LoadFromProjectFile(string csprojPath)
    {
        if (string.IsNullOrWhiteSpace(csprojPath))
        {
            throw new ArgumentException("Project file path is required.", nameof(csprojPath));
        }

        string fullPath = Path.GetFullPath(csprojPath);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"Project file '{fullPath}' was not found.", fullPath);
        }

        string projectDir = Path.GetDirectoryName(fullPath)
                            ?? throw new InvalidOperationException($"Cannot determine directory for '{fullPath}'.");
        string projectName = Path.GetFileNameWithoutExtension(fullPath);
        string rootNamespace = projectName;
        string targetFramework = "net11.0-windows";
        bool referencesUi = false, referencesStyle = false;
        var diagnostics = new List<string>();

        try
        {
            XDocument doc = XDocument.Load(fullPath);
            XElement? root = doc.Root;
            if (root is not null)
            {
                string? assemblyName = root.Descendants("AssemblyName").FirstOrDefault()?.Value?.Trim();
                if (!string.IsNullOrWhiteSpace(assemblyName))
                {
                    projectName = assemblyName;
                }

                string? ns = root.Descendants("RootNamespace").FirstOrDefault()?.Value?.Trim();
                rootNamespace = !string.IsNullOrWhiteSpace(ns) ? ns : projectName;

                string? tfm = root.Descendants("TargetFramework").FirstOrDefault()?.Value?.Trim()
                              ?? root.Descendants("TargetFrameworks").FirstOrDefault()?.Value?.Trim();
                if (!string.IsNullOrWhiteSpace(tfm))
                {
                    targetFramework = tfm;
                }

                referencesStyle = root.Descendants()
                    .Any(el => el.Name.LocalName is "ProjectReference" or "PackageReference" &&
                               el.Attribute("Include")?.Value.Contains("ScratchGround.Style", StringComparison.OrdinalIgnoreCase) == true);
                referencesUi = root.Descendants("ProjectReference")
                    .Concat(root.Descendants("PackageReference"))
                    .Any(el =>
                    {
                        string? include = el.Attribute("Include")?.Value;
                        return include is not null &&
                               include.Contains("ScratchGround.Ui", StringComparison.OrdinalIgnoreCase);
                    });
            }
        }
        catch (Exception ex)
        {
            diagnostics.Add($"Could not fully parse project XML: {ex.Message}");
        }

        return ScanProjectDirectory(
            fullPath,
            projectDir,
            projectName,
            rootNamespace,
            targetFramework,
            referencesUi,
            diagnostics) with { ReferencesScratchGroundStyle = referencesStyle };
    }

    public static ProjectWorkspace LoadFromDirectory(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath))
        {
            throw new ArgumentException("Directory path is required.", nameof(directoryPath));
        }

        string fullDir = Path.GetFullPath(directoryPath);
        if (File.Exists(fullDir) && fullDir.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            return LoadFromProjectFile(fullDir);
        }

        if (!Directory.Exists(fullDir))
        {
            throw new DirectoryNotFoundException($"Directory '{fullDir}' was not found.");
        }

        string? csproj = Directory.EnumerateFiles(fullDir, "*.csproj", SearchOption.TopDirectoryOnly)
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
        if (csproj is not null)
        {
            return LoadFromProjectFile(csproj);
        }

        string name = new DirectoryInfo(fullDir).Name;
        return ScanProjectDirectory(
            string.Empty,
            fullDir,
            name,
            name,
            "net11.0-windows",
            referencesScratchGroundUi: false,
            diagnostics: ["No .csproj file found in directory; scanned C# files directly."]);
    }

    private static ProjectWorkspace ScanProjectDirectory(
        string projectFilePath,
        string projectDir,
        string projectName,
        string rootNamespace,
        string targetFramework,
        bool referencesScratchGroundUi,
        List<string> diagnostics)
    {
        List<string> csFiles = EnumerateProjectFiles(projectDir, "*.cs");
        List<string> sidecarFiles = EnumerateProjectFiles(projectDir, "*.sgscene.json");
        var sidecarByStem = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string sidecar in sidecarFiles)
        {
            string fileName = Path.GetFileName(sidecar);
            string stem = fileName.EndsWith(".sgscene.json", StringComparison.OrdinalIgnoreCase)
                ? fileName[..^".sgscene.json".Length]
                : Path.GetFileNameWithoutExtension(sidecar);
            sidecarByStem.TryAdd(stem, sidecar);
        }

        var parsedTrees = new List<(string FilePath, CompilationUnitSyntax Root)>(csFiles.Count);
        foreach (string file in csFiles)
        {
            try
            {
                string source = File.ReadAllText(file);
                SyntaxTree tree = CSharpSyntaxTree.ParseText(source, path: file);
                if (tree.GetRoot() is CompilationUnitSyntax unit)
                {
                    parsedTrees.Add((file, unit));
                }
            }
            catch (Exception ex)
            {
                diagnostics.Add($"Failed to read '{Path.GetFileName(file)}': {ex.Message}");
            }
        }

        // Pass 1: collect enums and record parameter lists so model properties and action payload records resolve cleanly.
        var enumLookup = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var recordArgsLookup = new Dictionary<string, IReadOnlyList<ProjectActionArgDescriptor>>(StringComparer.Ordinal);
        var models = new List<ProjectModelDescriptor>();
        foreach ((string filePath, CompilationUnitSyntax unit) in parsedTrees)
        {
            foreach (EnumDeclarationSyntax enumDecl in unit.DescendantNodes().OfType<EnumDeclarationSyntax>())
            {
                string name = enumDecl.Identifier.Text;
                string ns = GetNamespace(enumDecl);
                string fullName = string.IsNullOrWhiteSpace(ns) ? name : $"{ns}.{name}";
                string[] values = enumDecl.Members.Select(m => m.Identifier.Text).ToArray();
                enumLookup[name] = values;
                enumLookup[fullName] = values;
                models.Add(new ProjectModelDescriptor(
                    name,
                    ns,
                    fullName,
                    filePath,
                    IsRecord: false,
                    IsEnum: true,
                    IsAttributeMarked: FindAttribute(enumDecl.AttributeLists, "UiModel") is not null,
                    Properties: Array.Empty<ProjectModelProperty>(),
                    EnumValues: values));
            }

            foreach (RecordDeclarationSyntax recDecl in unit.DescendantNodes().OfType<RecordDeclarationSyntax>())
            {
                if (recDecl.ParameterList is { Parameters.Count: > 0 })
                {
                    var args = recDecl.ParameterList.Parameters
                        .Select(p => new ProjectActionArgDescriptor(
                            p.Identifier.Text,
                            p.Type?.ToString().Trim() ?? "string"))
                        .ToArray();
                    string recName = recDecl.Identifier.Text;
                    string ns = GetNamespace(recDecl);
                    recordArgsLookup[recName] = args;
                    if (!string.IsNullOrWhiteSpace(ns))
                    {
                        recordArgsLookup[$"{ns}.{recName}"] = args;
                    }
                }
            }
        }

        // Pass 2: collect windows, scenes/views, shapes, animations, widgets, actions, and candidate models.
        var windows = new List<ProjectWindowDescriptor>();
        var scenesByName = new Dictionary<string, ProjectSceneDescriptor>(StringComparer.Ordinal);
        var shapes = new List<ProjectShapeDescriptor>();
        var animations = new List<ProjectAnimationDescriptor>();
        var actions = new List<ProjectActionDescriptor>();
        var widgets = new List<WidgetDescriptor>();
        var sceneAndInfraNames = new HashSet<string>(StringComparer.Ordinal);

        foreach ((string filePath, CompilationUnitSyntax unit) in parsedTrees)
        {
            widgets.AddRange(WidgetCatalogScanner.ScanSource(unit.ToFullString(), filePath, includeConventionHelpers: true));

            foreach (TypeDeclarationSyntax typeDecl in unit.DescendantNodes().OfType<TypeDeclarationSyntax>())
            {
                string typeName = typeDecl.Identifier.Text;
                string ns = GetNamespace(typeDecl);
                bool isPartial = typeDecl.Modifiers.Any(m => m.IsKind(SyntaxKind.PartialKeyword));

                // 1. WindowsUiWindow subclasses
                if (DerivesFrom(typeDecl, "WindowsUiWindow"))
                {
                    sceneAndInfraNames.Add(typeName);
                    windows.Add(ExtractWindow(typeDecl, ns, filePath));
                }

                // 2. Shapes (IElementPaintAspect, ElementAspectRenderer, or [UiShape])
                AttributeSyntax? shapeAttr = FindAttribute(typeDecl.AttributeLists, "UiShape");
                bool implementsAspect = DerivesFrom(typeDecl, "IElementPaintAspect");
                bool isAspectRenderer = DerivesFrom(typeDecl, "ElementAspectRenderer");
                if (shapeAttr is not null || implementsAspect || isAspectRenderer)
                {
                    sceneAndInfraNames.Add(typeName);
                    string displayName = ExtractAttributePrimaryString(shapeAttr) ?? typeName;
                    string category = ExtractAttributeNamedString(shapeAttr, "Category")
                                      ?? (isAspectRenderer ? "Renderer" : "Shape");
                    shapes.Add(new ProjectShapeDescriptor(
                        typeName,
                        ns,
                        filePath,
                        displayName,
                        category,
                        implementsAspect,
                        shapeAttr is not null));
                }

                // 3. Scenes / Views ([UiView], [UiScene], or Describe method returning ElementDescription — including inline WindowsUiWindow views)
                AttributeSyntax? viewAttr = FindViewOrSceneAttribute(typeDecl);
                bool hasDescribe = HasDescribeMethod(typeDecl);
                bool isWindow = DerivesFrom(typeDecl, "WindowsUiWindow");
                bool describesInlineUi = isWindow && HasInlineUiBuilderDescribe(typeDecl);
                if (viewAttr is not null || (hasDescribe && (!isWindow || describesInlineUi)))
                {
                    sceneAndInfraNames.Add(typeName);
                    ProjectSceneDescriptor sceneDesc = ExtractScene(
                        typeDecl, ns, filePath, isPartial, hasDescribe, viewAttr, projectDir, sidecarByStem, isWindow);

                    if (scenesByName.TryGetValue(typeName, out ProjectSceneDescriptor? existing))
                    {
                        scenesByName[typeName] = MergePartialScenes(existing, sceneDesc);
                    }
                    else
                    {
                        scenesByName[typeName] = sceneDesc;
                    }
                }

                // 4. Animations ([UiAnimation] on type/member, or transition/curve/surface animation members)
                ExtractAnimations(typeDecl, ns, filePath, animations);

                // 5. Actions ([UiAction] constants/fields/methods or static readonly UiAction members)
                ExtractActions(typeDecl, ns, filePath, actions, recordArgsLookup);
            }
        }

        // Pass 3: collect domain models (records, classes, structs with properties or [UiModel]).
        var seenModelNames = new HashSet<string>(models.Select(m => m.FullName), StringComparer.Ordinal);
        foreach ((string filePath, CompilationUnitSyntax unit) in parsedTrees)
        {
            foreach (TypeDeclarationSyntax typeDecl in unit.DescendantNodes().OfType<TypeDeclarationSyntax>())
            {
                if (typeDecl is InterfaceDeclarationSyntax)
                {
                    continue;
                }

                string typeName = typeDecl.Identifier.Text;
                string ns = GetNamespace(typeDecl);
                string fullName = string.IsNullOrWhiteSpace(ns) ? typeName : $"{ns}.{typeName}";
                AttributeSyntax? modelAttr = FindAttribute(typeDecl.AttributeLists, "UiModel");

                if (modelAttr is null && sceneAndInfraNames.Contains(typeName))
                {
                    continue;
                }

                if (typeDecl.Modifiers.Any(m => m.IsKind(SyntaxKind.StaticKeyword)))
                {
                    continue;
                }

                IReadOnlyList<ProjectModelProperty> props = ExtractModelProperties(typeDecl, enumLookup);
                if (props.Count == 0 && modelAttr is null)
                {
                    continue;
                }

                if (!seenModelNames.Add(fullName))
                {
                    continue;
                }

                bool isRecord = typeDecl is RecordDeclarationSyntax;
                models.Add(new ProjectModelDescriptor(
                    typeName,
                    ns,
                    fullName,
                    filePath,
                    isRecord,
                    IsEnum: false,
                    IsAttributeMarked: modelAttr is not null,
                    Properties: props,
                    EnumValues: Array.Empty<string>()));
            }
        }

        return new ProjectWorkspace(
            projectFilePath,
            projectDir,
            projectName,
            rootNamespace,
            targetFramework,
            referencesScratchGroundUi,
            DateTimeOffset.UtcNow,
            windows.OrderBy(w => w.Name, StringComparer.OrdinalIgnoreCase).ToArray(),
            scenesByName.Values.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToArray(),
            models.OrderBy(m => m.IsEnum ? 1 : 0).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToArray(),
            widgets.OrderBy(w => w.IsExplicitAttribute ? 0 : 1)
                .ThenBy(w => w.Category, StringComparer.OrdinalIgnoreCase)
                .ThenBy(w => w.DisplayName, StringComparer.OrdinalIgnoreCase).ToArray(),
            shapes.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToArray(),
            animations.OrderBy(a => a.DisplayName, StringComparer.OrdinalIgnoreCase).ToArray(),
            sidecarFiles.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray(),
            diagnostics,
            actions.OrderBy(a => a.DeclaringTypeName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToArray());
    }

    private static ProjectWindowDescriptor ExtractWindow(TypeDeclarationSyntax typeDecl, string ns, string filePath)
    {
        string? sceneFieldType = null;
        float? width = null;
        float? height = null;

        foreach (FieldDeclarationSyntax field in typeDecl.Members.OfType<FieldDeclarationSyntax>())
        {
            string fieldType = UnwrapTypeName(field.Declaration.Type.ToString());
            foreach (VariableDeclaratorSyntax variable in field.Declaration.Variables)
            {
                string varName = variable.Identifier.Text;
                if (sceneFieldType is null &&
                    (varName.Contains("scene", StringComparison.OrdinalIgnoreCase) ||
                     fieldType.EndsWith("Scene", StringComparison.Ordinal)))
                {
                    sceneFieldType = fieldType;
                }

                if (varName.Equals("WindowWidth", StringComparison.OrdinalIgnoreCase) &&
                    TryParseNumericLiteral(variable.Initializer?.Value, out float w))
                {
                    width = w;
                }

                if (varName.Equals("WindowHeight", StringComparison.OrdinalIgnoreCase) &&
                    TryParseNumericLiteral(variable.Initializer?.Value, out float h))
                {
                    height = h;
                }
            }
        }

        return new ProjectWindowDescriptor(
            typeDecl.Identifier.Text,
            ns,
            filePath,
            sceneFieldType,
            width,
            height);
    }

    private static ProjectSceneDescriptor ExtractScene(
        TypeDeclarationSyntax typeDecl,
        string ns,
        string filePath,
        bool isPartial,
        bool hasDescribe,
        AttributeSyntax? sceneAttr,
        string projectDir,
        Dictionary<string, string> sidecarByStem,
        bool isWindow)
    {
        string typeName = typeDecl.Identifier.Text;
        string displayName = ExtractAttributePrimaryString(sceneAttr) ?? typeName;
        string? explicitModel = ExtractAttributeTypeOf(sceneAttr, "Model");
        string? explicitSource = ExtractAttributeNamedString(sceneAttr, "Source");

        string? sidecarPath = null;
        if (!string.IsNullOrWhiteSpace(explicitSource))
        {
            string candidate = Path.IsPathRooted(explicitSource)
                ? explicitSource
                : Path.GetFullPath(Path.Combine(projectDir, explicitSource));
            if (File.Exists(candidate))
            {
                sidecarPath = candidate;
            }
            else
            {
                string relToFile = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(filePath) ?? projectDir, explicitSource));
                sidecarPath = File.Exists(relToFile) ? relToFile : candidate;
            }
        }
        else if (sidecarByStem.TryGetValue(typeName, out string? matchedSidecar))
        {
            sidecarPath = matchedSidecar;
        }

        var referencedTypes = new List<string>();
        if (!string.IsNullOrWhiteSpace(explicitModel))
        {
            referencedTypes.Add(explicitModel);
        }

        void AddCandidateType(TypeSyntax? typeSyntax)
        {
            if (typeSyntax is null)
            {
                return;
            }

            string raw = UnwrapTypeName(typeSyntax.ToString());
            if (!string.IsNullOrWhiteSpace(raw) &&
                !BuiltInPrimitiveTypes.Contains(raw) &&
                !UiInfrastructureTypes.Contains(raw) &&
                !string.Equals(raw, typeName, StringComparison.Ordinal) &&
                !referencedTypes.Contains(raw, StringComparer.Ordinal))
            {
                referencedTypes.Add(raw);
            }
        }

        foreach (FieldDeclarationSyntax field in typeDecl.Members.OfType<FieldDeclarationSyntax>())
        {
            if (explicitModel is null && FindAttribute(field.AttributeLists, "UiModel") is not null)
            {
                string markedType = UnwrapTypeName(field.Declaration.Type.ToString());
                if (!string.IsNullOrWhiteSpace(markedType))
                {
                    explicitModel = markedType;
                }
            }
            AddCandidateType(field.Declaration.Type);
        }

        foreach (PropertyDeclarationSyntax prop in typeDecl.Members.OfType<PropertyDeclarationSyntax>())
        {
            if (explicitModel is null && FindAttribute(prop.AttributeLists, "UiModel") is not null)
            {
                string markedType = UnwrapTypeName(prop.Type.ToString());
                if (!string.IsNullOrWhiteSpace(markedType))
                {
                    explicitModel = markedType;
                }
            }
            AddCandidateType(prop.Type);
        }

        foreach (ConstructorDeclarationSyntax ctor in typeDecl.Members.OfType<ConstructorDeclarationSyntax>())
        {
            foreach (ParameterSyntax p in ctor.ParameterList.Parameters)
            {
                AddCandidateType(p.Type);
            }
        }

        if (typeDecl.ParameterList is not null)
        {
            foreach (ParameterSyntax p in typeDecl.ParameterList.Parameters)
            {
                AddCandidateType(p.Type);
            }
        }

        foreach (MethodDeclarationSyntax method in typeDecl.Members.OfType<MethodDeclarationSyntax>())
        {
            if (string.Equals(method.Identifier.Text, "Describe", StringComparison.Ordinal))
            {
                foreach (ParameterSyntax p in method.ParameterList.Parameters)
                {
                    AddCandidateType(p.Type);
                }
            }
        }

        return new ProjectSceneDescriptor(
            typeName,
            ns,
            filePath,
            displayName,
            explicitModel,
            sidecarPath,
            isPartial,
            hasDescribe,
            sceneAttr is not null,
            referencedTypes,
            isWindow);
    }

    private static ProjectSceneDescriptor MergePartialScenes(
        ProjectSceneDescriptor existing,
        ProjectSceneDescriptor incoming)
    {
        bool preferIncomingFile = existing.FilePath.EndsWith(".Designer.cs", StringComparison.OrdinalIgnoreCase) &&
                                  !incoming.FilePath.EndsWith(".Designer.cs", StringComparison.OrdinalIgnoreCase);

        var mergedRefs = existing.ReferencedModelTypeNames
            .Concat(incoming.ReferencedModelTypeNames)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return existing with
        {
            FilePath = preferIncomingFile ? incoming.FilePath : existing.FilePath,
            DisplayName = existing.IsAttributeMarked ? existing.DisplayName : incoming.DisplayName,
            ModelTypeName = existing.ModelTypeName ?? incoming.ModelTypeName,
            SidecarJsonPath = existing.SidecarJsonPath ?? incoming.SidecarJsonPath,
            IsPartial = existing.IsPartial || incoming.IsPartial,
            HasDescribeMethod = existing.HasDescribeMethod || incoming.HasDescribeMethod,
            IsAttributeMarked = existing.IsAttributeMarked || incoming.IsAttributeMarked,
            ReferencedModelTypeNames = mergedRefs,
            IsWindow = existing.IsWindow || incoming.IsWindow
        };
    }

    private static AttributeSyntax? FindViewOrSceneAttribute(TypeDeclarationSyntax typeDecl)
    {
        AttributeSyntax? onType = FindAttribute(typeDecl.AttributeLists, "UiView")
                                  ?? FindAttribute(typeDecl.AttributeLists, "UiScene");
        if (onType is not null)
        {
            return onType;
        }

        foreach (MethodDeclarationSyntax method in typeDecl.Members.OfType<MethodDeclarationSyntax>())
        {
            if (string.Equals(method.Identifier.Text, "Describe", StringComparison.Ordinal))
            {
                AttributeSyntax? onMethod = FindAttribute(method.AttributeLists, "UiView")
                                            ?? FindAttribute(method.AttributeLists, "UiScene");
                if (onMethod is not null)
                {
                    return onMethod;
                }
            }
        }

        return null;
    }

    private static bool HasInlineUiBuilderDescribe(TypeDeclarationSyntax typeDecl)
    {
        foreach (MethodDeclarationSyntax method in typeDecl.Members.OfType<MethodDeclarationSyntax>())
        {
            if (!string.Equals(method.Identifier.Text, "Describe", StringComparison.Ordinal))
            {
                continue;
            }

            SyntaxNode? body = (SyntaxNode?)method.Body ?? method.ExpressionBody;
            if (body is null)
            {
                continue;
            }

            bool createsUiBuilder = body.DescendantNodes()
                .OfType<ObjectCreationExpressionSyntax>()
                .Any(c => c.Type.ToString().EndsWith("UiBuilder", StringComparison.Ordinal));
            if (createsUiBuilder)
            {
                return true;
            }

            bool callsOpenElement = body.DescendantNodes()
                .OfType<InvocationExpressionSyntax>()
                .Any(inv => inv.Expression is MemberAccessExpressionSyntax ma &&
                            string.Equals(ma.Name.Identifier.Text, "OpenElement", StringComparison.Ordinal));
            if (callsOpenElement)
            {
                return true;
            }
        }

        return false;
    }

    private static void ExtractActions(
        TypeDeclarationSyntax typeDecl,
        string ns,
        string filePath,
        List<ProjectActionDescriptor> actions,
        Dictionary<string, IReadOnlyList<ProjectActionArgDescriptor>> recordArgsLookup)
    {
        string typeName = typeDecl.Identifier.Text;

        foreach (FieldDeclarationSyntax field in typeDecl.Members.OfType<FieldDeclarationSyntax>())
        {
            AttributeSyntax? attr = FindAttribute(field.AttributeLists, "UiAction");
            string fieldType = field.Declaration.Type.ToString().Trim();
            bool isUiActionField = fieldType.EndsWith("UiAction", StringComparison.Ordinal);
            if (attr is null && !isUiActionField)
            {
                continue;
            }

            string? payloadType = ExtractAttributeTypeOf(attr, "PayloadType")
                                  ?? ExtractAttributePrimaryTypeOf(attr);
            string category = ExtractAttributeNamedString(attr, "Category") ?? "Action";

            foreach (VariableDeclaratorSyntax variable in field.Declaration.Variables)
            {
                string memberName = variable.Identifier.Text;
                string actionKey = ExtractActionKeyFromInitializer(variable.Initializer?.Value)
                                   ?? ExtractAttributePrimaryString(attr)
                                   ?? ToKebabCase(memberName);
                IReadOnlyList<ProjectActionArgDescriptor> payloadArgs = ResolvePayloadArgs(payloadType, recordArgsLookup);
                actions.Add(new ProjectActionDescriptor(
                    memberName,
                    actionKey,
                    typeName,
                    ns,
                    filePath,
                    payloadType,
                    payloadArgs,
                    category,
                    IsAttributeMarked: attr is not null));
            }
        }

        foreach (PropertyDeclarationSyntax prop in typeDecl.Members.OfType<PropertyDeclarationSyntax>())
        {
            AttributeSyntax? attr = FindAttribute(prop.AttributeLists, "UiAction");
            string propType = prop.Type.ToString().Trim();
            bool isUiActionProp = propType.EndsWith("UiAction", StringComparison.Ordinal);
            if (attr is null && !isUiActionProp)
            {
                continue;
            }

            string memberName = prop.Identifier.Text;
            string? payloadType = ExtractAttributeTypeOf(attr, "PayloadType")
                                  ?? ExtractAttributePrimaryTypeOf(attr);
            string category = ExtractAttributeNamedString(attr, "Category") ?? "Action";
            string actionKey = ExtractActionKeyFromInitializer(prop.Initializer?.Value ?? prop.ExpressionBody?.Expression)
                               ?? ExtractAttributePrimaryString(attr)
                               ?? ToKebabCase(memberName);
            IReadOnlyList<ProjectActionArgDescriptor> payloadArgs = ResolvePayloadArgs(payloadType, recordArgsLookup);
            actions.Add(new ProjectActionDescriptor(
                memberName,
                actionKey,
                typeName,
                ns,
                filePath,
                payloadType,
                payloadArgs,
                category,
                IsAttributeMarked: attr is not null));
        }

        foreach (MethodDeclarationSyntax method in typeDecl.Members.OfType<MethodDeclarationSyntax>())
        {
            AttributeSyntax? attr = FindAttribute(method.AttributeLists, "UiAction");
            if (attr is null)
            {
                continue;
            }

            string memberName = method.Identifier.Text;
            string actionKey = ExtractAttributePrimaryString(attr) ?? ToKebabCase(memberName);
            string category = ExtractAttributeNamedString(attr, "Category") ?? "Handler";
            ProjectActionArgDescriptor[] methodArgs = method.ParameterList.Parameters
                .Select(p => new ProjectActionArgDescriptor(
                    p.Identifier.Text,
                    p.Type?.ToString().Trim() ?? "string"))
                .ToArray();
            string? payloadType = ExtractAttributeTypeOf(attr, "PayloadType")
                                  ?? ExtractAttributePrimaryTypeOf(attr)
                                  ?? (methodArgs.Length == 1 ? methodArgs[0].TypeName : null);
            actions.Add(new ProjectActionDescriptor(
                memberName,
                actionKey,
                typeName,
                ns,
                filePath,
                payloadType,
                methodArgs,
                category,
                IsAttributeMarked: true));
        }
    }

    private static string? ExtractAttributePrimaryTypeOf(AttributeSyntax? attr)
    {
        if (attr?.ArgumentList is null || attr.ArgumentList.Arguments.Count == 0)
        {
            return null;
        }

        AttributeArgumentSyntax first = attr.ArgumentList.Arguments[0];
        if (first.NameEquals is null && first.Expression is TypeOfExpressionSyntax typeOfExpr)
        {
            return UnwrapTypeName(typeOfExpr.Type.ToString());
        }

        return null;
    }

    private static string? ExtractActionKeyFromInitializer(ExpressionSyntax? expr)
    {
        if (expr is LiteralExpressionSyntax lit && lit.IsKind(SyntaxKind.StringLiteralExpression))
        {
            return lit.Token.ValueText;
        }

        if (expr is BaseObjectCreationExpressionSyntax creation &&
            creation.ArgumentList is { Arguments.Count: > 0 } &&
            creation.ArgumentList.Arguments[0].Expression is LiteralExpressionSyntax firstLit &&
            firstLit.IsKind(SyntaxKind.StringLiteralExpression))
        {
            return firstLit.Token.ValueText;
        }

        return null;
    }

    private static IReadOnlyList<ProjectActionArgDescriptor> ResolvePayloadArgs(
        string? payloadType,
        Dictionary<string, IReadOnlyList<ProjectActionArgDescriptor>> recordArgsLookup)
    {
        if (string.IsNullOrWhiteSpace(payloadType))
        {
            return Array.Empty<ProjectActionArgDescriptor>();
        }

        string trimmed = payloadType.Trim();
        if (recordArgsLookup.TryGetValue(trimmed, out IReadOnlyList<ProjectActionArgDescriptor>? args))
        {
            return args;
        }

        int lastDot = trimmed.LastIndexOf('.');
        if (lastDot >= 0 && recordArgsLookup.TryGetValue(trimmed[(lastDot + 1)..], out args))
        {
            return args;
        }

        return [new ProjectActionArgDescriptor("value", trimmed)];
    }

    private static string ToKebabCase(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "action";
        }

        var chars = new List<char>(name.Length + 4);
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (char.IsUpper(c))
            {
                if (i > 0 && chars[^1] != '-')
                {
                    chars.Add('-');
                }
                chars.Add(char.ToLowerInvariant(c));
            }
            else if (c == '_')
            {
                if (chars.Count > 0 && chars[^1] != '-')
                {
                    chars.Add('-');
                }
            }
            else
            {
                chars.Add(c);
            }
        }

        return new string(chars.ToArray());
    }

    private static void ExtractAnimations(
        TypeDeclarationSyntax typeDecl,
        string ns,
        string filePath,
        List<ProjectAnimationDescriptor> animations)
    {
        string typeName = typeDecl.Identifier.Text;
        AttributeSyntax? typeAttr = FindAttribute(typeDecl.AttributeLists, "UiAnimation");
        if (typeAttr is not null)
        {
            animations.Add(new ProjectAnimationDescriptor(
                typeName,
                typeName,
                ns,
                filePath,
                ExtractAttributePrimaryString(typeAttr) ?? typeName,
                "Type",
                IsAttributeMarked: true));
        }

        foreach (MethodDeclarationSyntax method in typeDecl.Members.OfType<MethodDeclarationSyntax>())
        {
            AttributeSyntax? attr = FindAttribute(method.AttributeLists, "UiAnimation");
            string returnType = method.ReturnType.ToString();
            bool returnsAnim = returnType.Contains("WindowsUiSurfaceAnimation", StringComparison.Ordinal) ||
                               returnType.Contains("ScalarKeyframeCurve", StringComparison.Ordinal) ||
                               returnType.Contains("ScalarTransition", StringComparison.Ordinal) ||
                               returnType.Contains("BoundsTransition", StringComparison.Ordinal);

            if (attr is not null || returnsAnim)
            {
                string kind = returnType.Contains("SurfaceAnimation", StringComparison.Ordinal) ? "Surface"
                    : returnType.Contains("KeyframeCurve", StringComparison.Ordinal) ? "KeyframeCurve"
                    : returnType.Contains("BoundsTransition", StringComparison.Ordinal) ? "BoundsTransition"
                    : "ScalarTransition";

                animations.Add(new ProjectAnimationDescriptor(
                    method.Identifier.Text,
                    typeName,
                    ns,
                    filePath,
                    ExtractAttributePrimaryString(attr) ?? $"{typeName}.{method.Identifier.Text}",
                    kind,
                    IsAttributeMarked: attr is not null));
            }
        }

        foreach (FieldDeclarationSyntax field in typeDecl.Members.OfType<FieldDeclarationSyntax>())
        {
            string fieldType = field.Declaration.Type.ToString();
            string? kind = fieldType.Contains("BoundsTransition", StringComparison.Ordinal) ? "BoundsTransition"
                : fieldType.Contains("ScalarTransition", StringComparison.Ordinal) ? "ScalarTransition"
                : fieldType.Contains("ScalarKeyframeCurve", StringComparison.Ordinal) ? "KeyframeCurve"
                : fieldType.Contains("WindowsUiSurfaceAnimation", StringComparison.Ordinal) ? "Surface"
                : null;
            if (kind is null)
            {
                continue;
            }

            foreach (VariableDeclaratorSyntax v in field.Declaration.Variables)
            {
                animations.Add(new ProjectAnimationDescriptor(
                    v.Identifier.Text,
                    typeName,
                    ns,
                    filePath,
                    $"{typeName}.{v.Identifier.Text}",
                    kind,
                    IsAttributeMarked: false));
            }
        }
    }

    private static IReadOnlyList<ProjectModelProperty> ExtractModelProperties(
        TypeDeclarationSyntax typeDecl,
        Dictionary<string, IReadOnlyList<string>> enumLookup)
    {
        var props = new List<ProjectModelProperty>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        if (typeDecl.ParameterList is not null)
        {
            foreach (ParameterSyntax param in typeDecl.ParameterList.Parameters)
            {
                if (param.Type is null)
                {
                    continue;
                }

                string name = param.Identifier.Text;
                if (!seen.Add(name))
                {
                    continue;
                }

                props.Add(BuildModelProperty(name, param.Type.ToString(), enumLookup));
            }
        }

        foreach (PropertyDeclarationSyntax prop in typeDecl.Members.OfType<PropertyDeclarationSyntax>())
        {
            if (prop.Modifiers.Any(m => m.IsKind(SyntaxKind.StaticKeyword)))
            {
                continue;
            }

            string name = prop.Identifier.Text;
            if (!seen.Add(name))
            {
                continue;
            }

            props.Add(BuildModelProperty(name, prop.Type.ToString(), enumLookup));
        }

        return props;
    }

    private static ProjectModelProperty BuildModelProperty(
        string name,
        string rawTypeName,
        Dictionary<string, IReadOnlyList<string>> enumLookup)
    {
        string trimmed = rawTypeName.Trim();
        bool isNullable = trimmed.EndsWith('?');
        string coreType = trimmed.TrimEnd('?');

        if (enumLookup.TryGetValue(coreType, out IReadOnlyList<string>? enumValues) && enumValues.Count > 0)
        {
            return new ProjectModelProperty(
                name,
                trimmed,
                isNullable,
                ModelPropertyKind.Enum,
                enumValues,
                enumValues[0]);
        }

        ModelPropertyKind kind = coreType switch
        {
            "string" or "String" or "System.String" => ModelPropertyKind.String,
            "bool" or "Boolean" or "System.Boolean" => ModelPropertyKind.Bool,
            "int" or "Int32" or "System.Int32" or "long" or "Int64" or "short" or "byte" => ModelPropertyKind.Int,
            "float" or "Single" or "System.Single" => ModelPropertyKind.Float,
            "double" or "Double" or "System.Double" or "decimal" => ModelPropertyKind.Double,
            _ when coreType.StartsWith("IReadOnlyList<", StringComparison.Ordinal) ||
                   coreType.StartsWith("List<", StringComparison.Ordinal) ||
                   coreType.StartsWith("IEnumerable<", StringComparison.Ordinal) ||
                   coreType.EndsWith("[]", StringComparison.Ordinal) => ModelPropertyKind.Collection,
            _ => ModelPropertyKind.Complex
        };

        string sample = kind switch
        {
            ModelPropertyKind.String => name,
            ModelPropertyKind.Bool => "false",
            ModelPropertyKind.Int => "0",
            ModelPropertyKind.Float => "0",
            ModelPropertyKind.Double => "0",
            ModelPropertyKind.Collection => "[]",
            _ => $"({coreType})"
        };

        return new ProjectModelProperty(
            name,
            trimmed,
            isNullable,
            kind,
            Array.Empty<string>(),
            sample);
    }

    private static bool HasDescribeMethod(TypeDeclarationSyntax typeDecl) =>
        typeDecl.Members
            .OfType<MethodDeclarationSyntax>()
            .Any(m => string.Equals(m.Identifier.Text, "Describe", StringComparison.Ordinal) &&
                      (m.ReturnType.ToString().Contains("ElementDescription", StringComparison.Ordinal) ||
                       m.ParameterList.Parameters.Any(p =>
                           p.Type is not null && p.Type.ToString().EndsWith("UiBuilder", StringComparison.Ordinal))));

    private static bool DerivesFrom(TypeDeclarationSyntax typeDecl, string baseName)
    {
        if (typeDecl.BaseList is null)
        {
            return false;
        }

        foreach (BaseTypeSyntax baseType in typeDecl.BaseList.Types)
        {
            string text = baseType.Type.ToString();
            int dot = text.LastIndexOf('.');
            string simple = dot >= 0 ? text[(dot + 1)..] : text;
            if (string.Equals(simple, baseName, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static AttributeSyntax? FindAttribute(SyntaxList<AttributeListSyntax> lists, string shortName)
    {
        string fullName = shortName + "Attribute";
        foreach (AttributeListSyntax list in lists)
        {
            foreach (AttributeSyntax attr in list.Attributes)
            {
                string raw = attr.Name.ToString();
                int dot = raw.LastIndexOf('.');
                string simple = dot >= 0 ? raw[(dot + 1)..] : raw;
                if (string.Equals(simple, shortName, StringComparison.Ordinal) ||
                    string.Equals(simple, fullName, StringComparison.Ordinal))
                {
                    return attr;
                }
            }
        }

        return null;
    }

    private static string? ExtractAttributePrimaryString(AttributeSyntax? attr)
    {
        if (attr?.ArgumentList is null)
        {
            return null;
        }

        foreach (AttributeArgumentSyntax arg in attr.ArgumentList.Arguments)
        {
            if (arg.NameEquals is null && arg.NameColon is null &&
                arg.Expression is LiteralExpressionSyntax literal &&
                literal.IsKind(SyntaxKind.StringLiteralExpression))
            {
                return literal.Token.ValueText;
            }
        }

        return null;
    }

    private static string? ExtractAttributeNamedString(AttributeSyntax? attr, string propertyName)
    {
        if (attr?.ArgumentList is null)
        {
            return null;
        }

        foreach (AttributeArgumentSyntax arg in attr.ArgumentList.Arguments)
        {
            if (string.Equals(arg.NameEquals?.Name.Identifier.Text, propertyName, StringComparison.Ordinal) &&
                arg.Expression is LiteralExpressionSyntax literal &&
                literal.IsKind(SyntaxKind.StringLiteralExpression))
            {
                return literal.Token.ValueText;
            }
        }

        return null;
    }

    private static string? ExtractAttributeTypeOf(AttributeSyntax? attr, string propertyName)
    {
        if (attr?.ArgumentList is null)
        {
            return null;
        }

        foreach (AttributeArgumentSyntax arg in attr.ArgumentList.Arguments)
        {
            if (string.Equals(arg.NameEquals?.Name.Identifier.Text, propertyName, StringComparison.Ordinal) &&
                arg.Expression is TypeOfExpressionSyntax typeOfExpr)
            {
                return UnwrapTypeName(typeOfExpr.Type.ToString());
            }
        }

        return null;
    }

    private static bool TryParseNumericLiteral(ExpressionSyntax? expr, out float value)
    {
        value = 0;
        if (expr is LiteralExpressionSyntax literal &&
            literal.IsKind(SyntaxKind.NumericLiteralExpression) &&
            float.TryParse(literal.Token.ValueText, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            return true;
        }

        return false;
    }

    private static string UnwrapTypeName(string typeText)
    {
        string trimmed = typeText.Trim().TrimEnd('?');
        int genericIndex = trimmed.IndexOf('<');
        if (genericIndex >= 0)
        {
            trimmed = trimmed[..genericIndex];
        }

        int dot = trimmed.LastIndexOf('.');
        return dot >= 0 ? trimmed[(dot + 1)..] : trimmed;
    }

    private static string GetNamespace(SyntaxNode node)
    {
        for (SyntaxNode? current = node.Parent; current is not null; current = current.Parent)
        {
            if (current is BaseNamespaceDeclarationSyntax ns)
            {
                return ns.Name.ToString();
            }
        }

        return string.Empty;
    }

    private static List<string> EnumerateProjectFiles(string rootDir, string pattern)
    {
        var results = new List<string>();
        var stack = new Stack<string>();
        stack.Push(rootDir);

        while (stack.Count > 0)
        {
            string dir = stack.Pop();
            string name = Path.GetFileName(dir);
            if (string.Equals(name, "bin", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "obj", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, ".git", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, ".vs", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                results.AddRange(Directory.EnumerateFiles(dir, pattern, SearchOption.TopDirectoryOnly));
                foreach (string sub in Directory.EnumerateDirectories(dir))
                {
                    stack.Push(sub);
                }
            }
            catch (UnauthorizedAccessException)
            {
            }
            catch (IOException)
            {
            }
        }

        return results;
    }
}
