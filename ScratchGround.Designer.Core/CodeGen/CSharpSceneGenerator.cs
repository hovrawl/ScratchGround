using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ScratchGround;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Project;

namespace ScratchGround.Designer.CodeGen;

public sealed record CodeGenOptions(
    string NamespaceName = "MyApp",
    string? ClassName = null,
    bool IncludeWindowWrapper = false,
    bool UsePartialSplit = false,
    ProjectModelDescriptor? ModelSchema = null,
    string? SidecarSourcePath = null,
    bool? EmitAsWindowClass = null,
    bool HandlesOwnInput = false);

public sealed record GeneratedCodeBundle(
    string PrimaryFileName,
    string PrimaryCode,
    string? CompanionFileName = null,
    string? CompanionCode = null);

public static partial class CSharpSceneGenerator
{
    [GeneratedRegex(@"\{([A-Za-z_][A-Za-z0-9_.]*)\}", RegexOptions.CultureInvariant)]
    private static partial Regex BindingTemplateRegex();

    private sealed record RepeaterCodeGenContext(string ItemVar, string IndexVar, int Depth);

    private sealed record ActionsCodeGenContext(
        string DefaultActionsClassName,
        IReadOnlyList<ActionDefinitionSpec> LocalActions,
        Dictionary<string, ActionDefinitionSpec> ByKeyOrName)
    {
        public string ResolveClassName(ActionDefinitionSpec action) =>
            string.IsNullOrWhiteSpace(action.DeclaringType)
                ? DefaultActionsClassName
                : SanitizeTypeName(action.DeclaringType);

        public string ResolveConstRef(ActionDefinitionSpec action) =>
            $"{ResolveClassName(action)}.{SanitizeTypeName(action.Name)}";

        public string ResolveRecordTypeRef(ActionDefinitionSpec action) =>
            $"{ResolveClassName(action)}.{SanitizeTypeName(action.Name)}Args";
    }

    private sealed record ModelCodeGenContext(
        string PropertyName,
        string? ModelTypeName,
        ProjectModelDescriptor? Schema)
    {
        /// <summary>The method parameters a widget's text can be bound to, with their types.</summary>
        public IReadOnlyDictionary<string, string>? Parameters { get; init; }

        /// <summary>Whether this is a widget's method, which is told of the pointer by its parameters.</summary>
        public bool InWidget { get; init; }

        public ProjectModelProperty? FindProperty(string name) =>
            Schema?.Properties.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
    }
    private static readonly HashSet<string> CSharpKeywords = new(StringComparer.Ordinal)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
        "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
        "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
        "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
        "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
        "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
        "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true",
        "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual",
        "void", "volatile", "while"
    };

    public static string Generate(SceneDocument document, CodeGenOptions? options = null) =>
        GenerateBundle(document, options).PrimaryCode;

    public static GeneratedCodeBundle GenerateBundle(SceneDocument document, CodeGenOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        CodeGenOptions opt = options ?? new CodeGenOptions();

        string ns = SanitizeNamespace(opt.NamespaceName);
        string baseClassName = SanitizeTypeName(string.IsNullOrWhiteSpace(opt.ClassName) ? document.Name : opt.ClassName!);
        bool emitAsWindow = opt.EmitAsWindowClass ?? (document.TargetKind == ViewTargetKind.Window);
        string sceneClassName = baseClassName.EndsWith("Scene", StringComparison.Ordinal)
            ? baseClassName
            : $"{baseClassName}Scene";
        string windowClassName = baseClassName.EndsWith("Window", StringComparison.Ordinal)
            ? baseClassName
            : $"{baseClassName}Window";
        string primaryClassName = emitAsWindow ? windowClassName : sceneClassName;
        string actionsStem = primaryClassName.EndsWith("Window", StringComparison.Ordinal)
            ? primaryClassName[..^"Window".Length]
            : primaryClassName.EndsWith("Scene", StringComparison.Ordinal)
                ? primaryClassName[..^"Scene".Length]
                : primaryClassName;
        if (string.IsNullOrWhiteSpace(actionsStem))
        {
            actionsStem = primaryClassName;
        }
        ActionsCodeGenContext actionsCtx = BuildActionsContext(document, $"{actionsStem}Actions");

        var stateFieldNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var stateTypes = new Dictionary<string, StateValueKind>(StringComparer.Ordinal);
        foreach (SceneStateVariable state in document.States)
        {
            stateFieldNames[state.Name] = SanitizeFieldName(state.Name);
            stateTypes[state.Name] = state.Kind;
        }

        var trackFieldNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var curveFieldNames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (AnimationTrackSpec track in document.Animations)
        {
            trackFieldNames[track.Id] = $"anim_{SanitizeIdentifier(track.Id)}";
            if (track.Keyframes is { Count: > 0 })
            {
                curveFieldNames[track.Id] = $"curve_{SanitizeIdentifier(track.Id)}";
            }
        }

        var customNodeAnims = document.CustomAnimations
            .Where(c => !string.Equals(c.TargetPath, "$window", StringComparison.Ordinal) &&
                        !IsSurfaceAnimationKind(c.Kind))
            .ToArray();
        var customSurfaceAnims = document.CustomAnimations
            .Where(c => string.Equals(c.TargetPath, "$window", StringComparison.Ordinal) ||
                        IsSurfaceAnimationKind(c.Kind))
            .ToArray();
        var customFieldNames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (CustomAnimationAttachmentSpec custom in customNodeAnims)
        {
            customFieldNames[custom.Id] = $"customAnim_{SanitizeIdentifier(custom.Id)}";
        }

        bool usesPointerStates = UsesBuiltInPointerState(document.RootNodes) ||
                                 document.Overlays.Any(o => UsesBuiltInPointerState([o.Root]));

        var sb = new StringBuilder();
        if (opt.UsePartialSplit)
        {
            sb.AppendLine("// <auto-generated>");
            sb.AppendLine("// Generated by ScratchGround.Designer. Re-exporting overwrites this file.");
            sb.AppendLine($"// Place custom domain logic in {primaryClassName}.cs.");
            sb.AppendLine("// </auto-generated>");
            sb.AppendLine();
        }

        sb.AppendLine("using ScratchGround;");
        var extraUsings = new HashSet<string>(CollectWidgetNamespaces(document, ns), StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(document.ModelBinding?.ModelNamespace) &&
            !string.Equals(document.ModelBinding.ModelNamespace, ns, StringComparison.Ordinal))
        {
            extraUsings.Add(document.ModelBinding.ModelNamespace);
        }
        foreach (CustomAnimationAttachmentSpec custom in document.CustomAnimations)
        {
            if (!string.IsNullOrWhiteSpace(custom.Namespace) &&
                !string.Equals(custom.Namespace, ns, StringComparison.Ordinal))
            {
                extraUsings.Add(custom.Namespace);
            }
        }
        foreach (ActionDefinitionSpec action in document.Actions)
        {
            if (!string.IsNullOrWhiteSpace(action.Namespace) &&
                !string.Equals(action.Namespace, ns, StringComparison.Ordinal))
            {
                extraUsings.Add(action.Namespace);
            }
        }
        foreach (string extraNs in extraUsings.OrderBy(u => u, StringComparer.Ordinal))
        {
            sb.AppendLine($"using {extraNs};");
        }
        sb.AppendLine();
        sb.AppendLine($"namespace {ns};");
        sb.AppendLine();

        ModelCodeGenContext? modelCtx = document.ModelBinding is { } binding && !string.IsNullOrWhiteSpace(binding.ModelTypeName)
            ? new ModelCodeGenContext(
                string.IsNullOrWhiteSpace(binding.PropertyName) ? "Model" : SanitizeTypeName(binding.PropertyName),
                binding.ModelTypeName.Trim(),
                opt.ModelSchema)
            : null;

        if (!opt.UsePartialSplit && (emitAsWindow || modelCtx is not null || !string.IsNullOrWhiteSpace(opt.SidecarSourcePath)))
        {
            EmitUiViewOrSceneAttribute(sb, emitAsWindow, document.Name, modelCtx?.ModelTypeName, opt.SidecarSourcePath);
        }

        string partialModifier = opt.UsePartialSplit ? "partial " : string.Empty;
        string baseClause = emitAsWindow ? " : WindowsUiWindow" : string.Empty;
        sb.AppendLine($"public sealed {partialModifier}class {primaryClassName}{baseClause}");
        sb.AppendLine("{");

        if (modelCtx is not null)
        {
            sb.AppendLine("    [UiModel]");
            sb.AppendLine($"    public {modelCtx.ModelTypeName}? {modelCtx.PropertyName} {{ get; set; }}");
            sb.AppendLine();
        }

        if (emitAsWindow)
        {
            if (opt.UsePartialSplit)
            {
                sb.AppendLine($"    public {primaryClassName}() : base(CreateOptions()) => OnInitialize();");
                sb.AppendLine();
                sb.AppendLine("    partial void OnInitialize();");
                sb.AppendLine("    partial void OnAfterActivate(UiAction action, ref bool changed);");
                sb.AppendLine();
            }
            else
            {
                sb.AppendLine($"    public {primaryClassName}() : base(CreateOptions())");
                sb.AppendLine("    {");
                sb.AppendLine("    }");
                sb.AppendLine();
            }
        }
        else if (opt.UsePartialSplit)
        {
            sb.AppendLine($"    public {primaryClassName}() => OnInitialize();");
            sb.AppendLine();
            sb.AppendLine("    partial void OnInitialize();");
            sb.AppendLine("    partial void OnAfterActivate(string? action, ref bool changed);");
            sb.AppendLine();
        }

        // State fields
        foreach (SceneStateVariable state in document.States)
        {
            string field = stateFieldNames[state.Name];
            if (state.Kind == StateValueKind.Bool)
            {
                string literal = string.Equals(state.InitialValue, "true", StringComparison.OrdinalIgnoreCase) ? "true" : "false";
                sb.AppendLine($"    private bool {field} = {literal};");
            }
            else
            {
                sb.AppendLine($"    private string {field} = {Quote(state.InitialValue)};");
            }
        }

        if (usesPointerStates)
        {
            sb.AppendLine("    /// <summary>The id of the clickable element under a mouse or pen, for the looks that follow it.</summary>");
            sb.AppendLine("    public string? HoveredElementId { get; set; }");
            sb.AppendLine("    /// <summary>The id of the clickable element held down.</summary>");
            sb.AppendLine("    public string? PressedElementId { get; set; }");
        }

        // Animation transition fields
        foreach (AnimationTrackSpec track in document.Animations)
        {
            string field = trackFieldNames[track.Id];
            double duration = double.IsFinite(track.DurationSeconds) && track.DurationSeconds > 0 ? track.DurationSeconds : 0.25;
            string easingExpr = FormatEasing(track.Easing);
            sb.AppendLine($"    private readonly ScalarTransition {field} = new(0f, {FormatDouble(duration)}, {easingExpr});");
            if (curveFieldNames.TryGetValue(track.Id, out string? curveField) && track.Keyframes is { Count: > 0 })
            {
                List<string> kfList = [];
                float prevP = 0f;
                foreach (KeyframePointSpec k in track.Keyframes.OrderBy(k => k.Progress))
                {
                    float p = Math.Clamp(k.Progress, 0.001f, 1f);
                    if (p <= prevP)
                    {
                        continue;
                    }
                    kfList.Add($"new ScalarKeyframe({FormatFloat(p)}, {FormatFloat(k.Value)}, {FormatEasing(k.Easing)})");
                    prevP = p;
                }
                if (kfList.Count > 0)
                {
                    if (prevP < 1f)
                    {
                        kfList.Add($"new ScalarKeyframe(1f, 1f, {FormatEasing(track.Easing)})");
                    }
                    sb.AppendLine($"    private readonly ScalarKeyframeCurve {curveField} = new(0f, [{string.Join(", ", kfList)}]);");
                }
                else
                {
                    curveFieldNames.Remove(track.Id);
                }
            }
        }

        // Custom project [UiAnimation] transition fields
        foreach (CustomAnimationAttachmentSpec custom in customNodeAnims)
        {
            string field = customFieldNames[custom.Id];
            double duration = double.IsFinite(custom.DurationSeconds) && custom.DurationSeconds > 0 ? custom.DurationSeconds : 0.28;
            if (string.Equals(custom.Kind, "ScalarTransition", StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(custom.DeclaringType) &&
                !string.IsNullOrWhiteSpace(custom.MemberName) &&
                !string.Equals(custom.DeclaringType, custom.MemberName, StringComparison.Ordinal))
            {
                sb.AppendLine($"    private readonly ScalarTransition {field} = {custom.DeclaringType}.{custom.MemberName}();");
            }
            else
            {
                sb.AppendLine($"    private readonly ScalarTransition {field} = new(0f, {FormatDouble(duration)}, Easing.OutCubic); // [UiAnimation] {custom.DeclaringType}.{custom.MemberName}");
            }
        }

        if (document.States.Count > 0 || document.Animations.Count > 0 || customNodeAnims.Length > 0 || usesPointerStates)
        {
            sb.AppendLine();
        }

        // HasActiveAnimations
        var allAnimFields = document.Animations.Select(t => trackFieldNames[t.Id])
            .Concat(customNodeAnims.Select(c => customFieldNames[c.Id]))
            .ToArray();
        string hasAnimExpr = allAnimFields.Length == 0
            ? "false"
            : string.Join(" || ", allAnimFields.Select(f => $"{f}.IsRunning"));
        if (emitAsWindow)
        {
            sb.AppendLine($"    protected override bool HasActiveAnimations() => {hasAnimExpr};");
        }
        else
        {
            sb.AppendLine($"    public bool HasActiveAnimations => {hasAnimExpr};");
        }

        sb.AppendLine();

        // Describe
        string describeSig = emitAsWindow
            ? "    protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout)"
            : "    public void Describe(UiBuilder ui, ITextLayoutMeasurer layout)";
        sb.AppendLine(describeSig);
        sb.AppendLine("    {");
        Dictionary<string, CustomShapeSpec> shapesById = document.Shapes
            .GroupBy(s => s.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        foreach (SceneNode root in document.RootNodes)
        {
            EmitNodeCode(sb, root, indent: 8, stateFieldNames, stateTypes, shapesById, modelCtx, actionsCtx: actionsCtx);
        }
        sb.AppendLine("    }");

        // Overlays
        foreach (SceneOverlay overlay in document.Overlays)
        {
            string methodName = $"DescribeOverlay_{SanitizeIdentifier(overlay.Id)}";
            sb.AppendLine();
            sb.AppendLine($"    public IReadOnlyList<ElementDescription> {methodName}()");
            sb.AppendLine("    {");
            if (overlay.VisibleWhen is not null)
            {
                string cond = FormatCondition(overlay.VisibleWhen, stateFieldNames, stateTypes, modelCtx: modelCtx);
                sb.AppendLine($"        if (!({cond})) return Array.Empty<ElementDescription>();");
            }
            sb.AppendLine("        var ui = new UiBuilder();");
            EmitNodeCode(sb, overlay.Root, indent: 8, stateFieldNames, stateTypes, shapesById, modelCtx, actionsCtx: actionsCtx);
            sb.AppendLine("        return ui.Complete();");
            sb.AppendLine("    }");
        }

        if (usesPointerStates || !emitAsWindow)
        {
            EmitTrackPointer(sb, usesPointerStates, emitAsWindow && !opt.HandlesOwnInput);
        }

        // Activate / OnActivate
        if (emitAsWindow)
        {
            sb.AppendLine();
            sb.AppendLine("    protected override void OnActivate(ArrangedElement element)");
            sb.AppendLine("    {");
            sb.AppendLine("        if (element.Options.Interaction is { } interaction)");
            sb.AppendLine("        {");
            sb.AppendLine("            Activate(interaction.Command);");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
        }

        sb.AppendLine();
        sb.AppendLine("    public bool Activate(string? action, double nowSeconds = 0) =>");
        sb.AppendLine("        Activate(new UiAction(action ?? string.Empty), nowSeconds);");
        sb.AppendLine();
        sb.AppendLine("    public bool Activate(UiAction action, double nowSeconds = 0)");
        sb.AppendLine("    {");
        sb.AppendLine("        bool changed = false;");
        if (document.Rules.Count > 0)
        {
            sb.AppendLine("        switch (action)");
            sb.AppendLine("        {");
            foreach (IGrouping<string, InteractionRule> group in document.Rules.GroupBy(r => r.TriggerAction, StringComparer.Ordinal))
            {
                string casePattern = FormatActionCasePattern(group.Key, actionsCtx);
                sb.AppendLine($"            case {casePattern}:");
                foreach (InteractionRule rule in group)
                {
                    if (!stateFieldNames.TryGetValue(rule.TargetStateName, out string? field))
                    {
                        continue;
                    }

                    SceneStateVariable state = document.States.First(s => string.Equals(s.Name, rule.TargetStateName, StringComparison.Ordinal));
                    EmitRuleMutation(sb, state, field, rule);
                }
                sb.AppendLine("                changed = true;");
                sb.AppendLine("                break;");
            }
            sb.AppendLine("        }");
        }

        if (document.Animations.Count > 0 || customNodeAnims.Length > 0)
        {
            sb.AppendLine("        if (changed)");
            sb.AppendLine("        {");
            foreach (AnimationTrackSpec track in document.Animations)
            {
                string field = trackFieldNames[track.Id];
                string targetExpr = track.ActiveWhen is null
                    ? "1f"
                    : $"({FormatCondition(track.ActiveWhen, stateFieldNames, stateTypes, modelCtx: modelCtx)} ? 1f : 0f)";
                sb.AppendLine($"            {field}.Retarget({targetExpr}, nowSeconds);");
            }
            foreach (CustomAnimationAttachmentSpec custom in customNodeAnims)
            {
                string field = customFieldNames[custom.Id];
                string targetExpr = custom.ActiveWhen is null
                    ? "1f"
                    : $"({FormatCondition(custom.ActiveWhen, stateFieldNames, stateTypes, modelCtx: modelCtx)} ? 1f : 0f)";
                sb.AppendLine($"            {field}.Retarget({targetExpr}, nowSeconds);");
            }
            sb.AppendLine("        }");
        }

        if (opt.UsePartialSplit)
        {
            sb.AppendLine(emitAsWindow
                ? "        OnAfterActivate(action, ref changed);"
                : "        OnAfterActivate(action.Name, ref changed);");
        }

        sb.AppendLine("        return changed;");
        sb.AppendLine("    }");

        // AdvanceAnimations
        sb.AppendLine();
        sb.AppendLine(emitAsWindow
            ? "    protected override void AdvanceAnimations(double elapsedSeconds, double _)"
            : "    public void AdvanceAnimations(double elapsedSeconds)");
        sb.AppendLine("    {");
        foreach (AnimationTrackSpec track in document.Animations)
        {
            sb.AppendLine($"        {trackFieldNames[track.Id]}.Advance(elapsedSeconds);");
        }
        foreach (CustomAnimationAttachmentSpec custom in customNodeAnims)
        {
            sb.AppendLine($"        {customFieldNames[custom.Id]}.Advance(elapsedSeconds);");
        }
        sb.AppendLine("    }");

        // PresentFrame
        sb.AppendLine();
        sb.AppendLine(emitAsWindow
            ? "    protected override ElementFrame PresentFrame(ElementFrame frame)"
            : "    public ElementFrame PresentFrame(ElementFrame frame)");
        sb.AppendLine("    {");
        if (document.Animations.Count > 0 || customNodeAnims.Length > 0)
        {
            sb.AppendLine("        ElementFrame current = frame;");
            foreach (AnimationTrackSpec track in document.Animations)
            {
                string field = trackFieldNames[track.Id];
                string leafId = track.TargetPath.Split('/').Last();
                sb.AppendLine($"        if (current.Elements.FirstOrDefault(e => e.Id == {Quote(leafId)}) is {{ }} target_{SanitizeIdentifier(track.Id)})");
                sb.AppendLine("        {");
                string progressExpr = curveFieldNames.TryGetValue(track.Id, out string? curveField)
                    ? $"{curveField}.Evaluate(Easing.Clamp01({field}.Value))"
                    : $"{field}.Value";
                sb.AppendLine($"            float p = {progressExpr};");
                sb.AppendLine($"            float ox = Easing.Lerp({FormatFloat(track.FromX)}, {FormatFloat(track.ToX)}, p);");
                sb.AppendLine($"            float oy = Easing.Lerp({FormatFloat(track.FromY)}, {FormatFloat(track.ToY)}, p);");
                if (track.Kind == AnimationKind.Translate)
                {
                    sb.AppendLine($"            if (ox != 0f || oy != 0f) current = ElementPresentation.TranslateSubtree(current, target_{SanitizeIdentifier(track.Id)}.Path, ox, oy);");
                }
                else
                {
                    sb.AppendLine($"            float sx = Math.Max(0.05f, Easing.Lerp({FormatFloat(track.FromScaleX)}, 1f, p));");
                    sb.AppendLine($"            float sy = Math.Max(0.05f, Easing.Lerp({FormatFloat(track.FromScaleY)}, 1f, p));");
                    sb.AppendLine($"            DrawRect src = target_{SanitizeIdentifier(track.Id)}.Bounds;");
                    sb.AppendLine("            if (src.Width > 0f && src.Height > 0f)");
                    sb.AppendLine("            {");
                    sb.AppendLine("                float mw = Math.Max(1f, src.Width * sx);");
                    sb.AppendLine("                float mh = Math.Max(1f, src.Height * sy);");
                    sb.AppendLine("                DrawRect dst = new(src.X + (src.Width - mw) / 2f + ox, src.Y + (src.Height - mh) / 2f + oy, mw, mh);");
                    sb.AppendLine($"                current = ElementPresentation.MapSubtreeToBounds(current, target_{SanitizeIdentifier(track.Id)}.Path, dst);");
                    sb.AppendLine("            }");
                }
                sb.AppendLine("        }");
            }
            foreach (CustomAnimationAttachmentSpec custom in customNodeAnims)
            {
                string field = customFieldNames[custom.Id];
                string safeId = SanitizeIdentifier(custom.Id);
                string leafId = custom.TargetPath.Split('/').Last();
                sb.AppendLine($"        if (current.Elements.FirstOrDefault(e => e.Id == {Quote(leafId)}) is {{ }} ctarget_{safeId})");
                sb.AppendLine("        {");
                string progressExpr = IsKeyframeCurveKind(custom.Kind) &&
                                      !string.IsNullOrWhiteSpace(custom.DeclaringType) &&
                                      !string.IsNullOrWhiteSpace(custom.MemberName)
                    ? $"{custom.DeclaringType}.{custom.MemberName}.Evaluate(Easing.Clamp01({field}.Value))"
                    : $"{field}.Value";
                sb.AppendLine($"            float p = {progressExpr};");
                sb.AppendLine($"            float ox = Easing.Lerp({FormatFloat(custom.FromX)}, {FormatFloat(custom.ToX)}, p);");
                sb.AppendLine($"            float oy = Easing.Lerp({FormatFloat(custom.FromY)}, {FormatFloat(custom.ToY)}, p);");
                sb.AppendLine($"            if (ox != 0f || oy != 0f) current = ElementPresentation.TranslateSubtree(current, ctarget_{safeId}.Path, ox, oy);");
                sb.AppendLine("        }");
            }
            sb.AppendLine("        return current;");
        }
        else
        {
            sb.AppendLine("        return frame;");
        }
        sb.AppendLine("    }");

        foreach (SurfaceAnimationSpec surface in document.SurfaceAnimations)
        {
            EmitSurfaceAnimationFactory(sb, surface);
        }

        foreach (CustomAnimationAttachmentSpec customSurface in customSurfaceAnims)
        {
            string safeId = SanitizeTypeName(customSurface.Id);
            sb.AppendLine();
            sb.AppendLine($"    public static WindowsUiSurfaceAnimation CreateCustomSurface_{safeId}(double startTimeSeconds = 0.0) =>");
            sb.AppendLine($"        {customSurface.DeclaringType}.{customSurface.MemberName}(startTimeSeconds);");
        }

        if (emitAsWindow)
        {
            sb.AppendLine();
            sb.AppendLine("    private static WindowsUiHostOptions CreateOptions()");
            sb.AppendLine("    {");
            sb.AppendLine("        WindowsMonitorInfo monitor = WindowsUiHost.CursorMonitor;");
            sb.AppendLine($"        PixelSize size = WindowsUiGeometry.ToPixels({FormatFloat(document.Artboard.Width)}, {FormatFloat(document.Artboard.Height)}, monitor.Dpi);");
            sb.AppendLine("        ScreenPixelRect bounds = WindowsUiGeometry.CenteredWithin(monitor.WorkArea, size);");
            string painter = PaintedPiecesCode.In(document).Any() ? " { AspectRenderer = new ScratchGround.Style.StyleAspectRenderer() }" : string.Empty;
            sb.AppendLine($"        return new WindowsUiHostOptions({Quote(document.Name)}, bounds, topmost: false, showInTaskbar: true){painter};");
            sb.AppendLine("    }");
        }

        sb.AppendLine("}");

        if (actionsCtx.LocalActions.Count > 0)
        {
            sb.AppendLine();
            EmitActionsClass(sb, actionsCtx);
        }

        if (document.Shapes.Count > 0)
        {
            sb.AppendLine();
            CSharpShapeAspectGenerator.AppendAspectAndRenderer(sb, document.Shapes, $"{primaryClassName}AspectRenderer");
        }

        if (!emitAsWindow && opt.IncludeWindowWrapper && !opt.UsePartialSplit)
        {
            sb.AppendLine();
            EmitWindowWrapper(sb, windowClassName, sceneClassName, document);
        }

        if (!opt.UsePartialSplit)
        {
            return new GeneratedCodeBundle($"{primaryClassName}.cs", sb.ToString());
        }

        string companionCode = EmitPartialCompanion(
            ns,
            primaryClassName,
            windowClassName,
            document,
            emitAsWindow,
            opt.IncludeWindowWrapper && !emitAsWindow,
            modelCtx,
            opt.SidecarSourcePath);
        return new GeneratedCodeBundle(
            $"{primaryClassName}.Designer.cs",
            sb.ToString(),
            $"{primaryClassName}.cs",
            companionCode);
    }

    public static string GenerateDescribeBody(
        SceneDocument document,
        CodeGenOptions? options = null,
        bool usesProvidedBuilder = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        CodeGenOptions opt = options ?? new CodeGenOptions();
        var stateFieldNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var stateTypes = new Dictionary<string, StateValueKind>(StringComparer.Ordinal);
        foreach (SceneStateVariable state in document.States)
        {
            stateFieldNames[state.Name] = SanitizeFieldName(state.Name);
            stateTypes[state.Name] = state.Kind;
        }

        Dictionary<string, CustomShapeSpec> shapesById = document.Shapes
            .GroupBy(s => s.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        ModelCodeGenContext? modelCtx = document.ModelBinding is { } binding && !string.IsNullOrWhiteSpace(binding.ModelTypeName)
            ? new ModelCodeGenContext(
                string.IsNullOrWhiteSpace(binding.PropertyName) ? "Model" : SanitizeTypeName(binding.PropertyName),
                binding.ModelTypeName.Trim(),
                opt.ModelSchema)
            : null;

        string baseClassName = SanitizeTypeName(string.IsNullOrWhiteSpace(opt.ClassName) ? document.Name : opt.ClassName!);
        string actionsStem = baseClassName.EndsWith("Window", StringComparison.Ordinal)
            ? baseClassName[..^"Window".Length]
            : baseClassName.EndsWith("Scene", StringComparison.Ordinal)
                ? baseClassName[..^"Scene".Length]
                : baseClassName;
        ActionsCodeGenContext actionsCtx = BuildActionsContext(document, $"{(string.IsNullOrWhiteSpace(actionsStem) ? baseClassName : actionsStem)}Actions");

        var sb = new StringBuilder();
        if (!usesProvidedBuilder)
        {
            sb.AppendLine("        var ui = new UiBuilder();");
        }
        foreach (SceneNode root in document.RootNodes)
        {
            EmitNodeCode(sb, root, indent: 8, stateFieldNames, stateTypes, shapesById, modelCtx, actionsCtx: actionsCtx);
        }
        if (!usesProvidedBuilder)
        {
            sb.AppendLine("        return ui.Complete();");
        }
        return sb.ToString();
    }

    public static string GenerateWidgetBody(
        SceneDocument document,
        CodeGenOptions? options = null,
        string uiBuilderParameterName = "ui",
        string? modelParameterName = null,
        IReadOnlyDictionary<string, string>? parameters = null,
        string? idParameterName = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        CodeGenOptions opt = options ?? new CodeGenOptions();
        var stateFieldNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var stateTypes = new Dictionary<string, StateValueKind>(StringComparer.Ordinal);
        foreach (SceneStateVariable state in document.States)
        {
            stateFieldNames[state.Name] = SanitizeFieldName(state.Name);
            stateTypes[state.Name] = state.Kind;
        }

        Dictionary<string, CustomShapeSpec> shapesById = document.Shapes
            .GroupBy(s => s.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        ModelCodeGenContext? modelCtx = null;
        if (document.ModelBinding is { } binding && !string.IsNullOrWhiteSpace(binding.ModelTypeName))
        {
            string receiver = !string.IsNullOrWhiteSpace(modelParameterName)
                ? modelParameterName.Trim()
                : (string.IsNullOrWhiteSpace(binding.PropertyName) ? "Model" : SanitizeTypeName(binding.PropertyName));
            modelCtx = new ModelCodeGenContext(receiver, binding.ModelTypeName.Trim(), opt.ModelSchema);
        }

        if (parameters is { Count: > 0 })
        {
            modelCtx = (modelCtx ?? new ModelCodeGenContext("Model", null, null)) with { Parameters = parameters };
        }

        if (UsesBuiltInPointerState(document.RootNodes))
        {
            modelCtx = (modelCtx ?? new ModelCodeGenContext("Model", null, null)) with { InWidget = true };
        }

        string baseClassName = SanitizeTypeName(string.IsNullOrWhiteSpace(opt.ClassName) ? document.Name : opt.ClassName!);
        ActionsCodeGenContext actionsCtx = BuildActionsContext(document, $"{baseClassName}Actions");

        var sb = new StringBuilder();
        foreach (SceneNode root in document.RootNodes)
        {
            EmitNodeCode(sb, root, indent: 8, stateFieldNames, stateTypes, shapesById, modelCtx, actionsCtx: actionsCtx);
        }

        string body = sb.ToString();
        // The caller names the widget's own element.
        if (!string.IsNullOrWhiteSpace(idParameterName) && document.RootNodes is [{ Widget: null } only])
        {
            string literal = $"ui.OpenElement({(string.IsNullOrWhiteSpace(only.Id) ? "null" : Quote(only.Id.Trim()))},";
            int at = body.IndexOf(literal, StringComparison.Ordinal);
            if (at >= 0)
            {
                body = body[..at] + $"ui.OpenElement({idParameterName}," + body[(at + literal.Length)..];
            }
        }

        string safeUiParam = string.IsNullOrWhiteSpace(uiBuilderParameterName) ? "ui" : uiBuilderParameterName.Trim();
        if (!string.Equals(safeUiParam, "ui", StringComparison.Ordinal))
        {
            body = body.Replace("ui.OpenElement(", $"{safeUiParam}.OpenElement(", StringComparison.Ordinal);
            foreach (PaintedSpec painted in PaintedPiecesCode.In(document).Where(p => string.IsNullOrWhiteSpace(p.Code)).Distinct())
            {
                string expression = PaintedPiecesCode.Expression(painted);
                body = body.Replace(expression, expression[..^"ui)".Length] + safeUiParam + ")", StringComparison.Ordinal);
            }
        }

        return body;
    }

    private static ActionsCodeGenContext BuildActionsContext(SceneDocument document, string defaultActionsClassName)
    {
        var local = new List<ActionDefinitionSpec>();
        var byKeyOrName = new Dictionary<string, ActionDefinitionSpec>(StringComparer.Ordinal);
        foreach (ActionDefinitionSpec action in document.Actions)
        {
            if (string.IsNullOrWhiteSpace(action.Name) || string.IsNullOrWhiteSpace(action.ActionKey))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(action.DeclaringType))
            {
                local.Add(action);
            }

            byKeyOrName.TryAdd(action.ActionKey, action);
            byKeyOrName.TryAdd(action.Name, action);
        }

        return new ActionsCodeGenContext(defaultActionsClassName, local, byKeyOrName);
    }

    private static void EmitActionsClass(StringBuilder sb, ActionsCodeGenContext actionsCtx)
    {
        sb.AppendLine($"public static class {actionsCtx.DefaultActionsClassName}");
        sb.AppendLine("{");
        for (int i = 0; i < actionsCtx.LocalActions.Count; i++)
        {
            ActionDefinitionSpec action = actionsCtx.LocalActions[i];
            string constName = SanitizeTypeName(action.Name);
            IReadOnlyList<ActionArgumentSpec> args = action.EffectiveArguments;
            if (args.Count > 0)
            {
                string recordName = $"{constName}Args";
                sb.AppendLine($"    [UiAction(typeof({recordName}))]");
                sb.AppendLine($"    public const string {constName} = {Quote(action.ActionKey)};");
                string paramList = string.Join(", ", args.Select(a =>
                    $"{(string.IsNullOrWhiteSpace(a.TypeName) ? "string" : a.TypeName.Trim())} {SanitizeTypeName(a.Name)}"));
                sb.AppendLine($"    public sealed record {recordName}({paramList});");
            }
            else
            {
                sb.AppendLine("    [UiAction]");
                sb.AppendLine($"    public const string {constName} = {Quote(action.ActionKey)};");
            }

            if (i + 1 < actionsCtx.LocalActions.Count)
            {
                sb.AppendLine();
            }
        }
        sb.AppendLine("}");
    }

    private static string FormatActionCasePattern(string triggerAction, ActionsCodeGenContext actionsCtx)
    {
        if (actionsCtx.ByKeyOrName.TryGetValue(triggerAction, out ActionDefinitionSpec? action))
        {
            string constRef = actionsCtx.ResolveConstRef(action);
            return $"({constRef}, _)";
        }

        return $"({Quote(triggerAction)}, _)";
    }

    private static void EmitUiViewOrSceneAttribute(
        StringBuilder sb,
        bool isWindow,
        string displayName,
        string? modelTypeName,
        string? sidecarPath)
    {
        var args = new List<string> { Quote(displayName) };
        if (!string.IsNullOrWhiteSpace(modelTypeName))
        {
            args.Add($"Model = typeof({modelTypeName})");
        }
        if (!string.IsNullOrWhiteSpace(sidecarPath))
        {
            args.Add($"Source = {Quote(sidecarPath)}");
        }
        string attrName = isWindow ? "UiView" : "UiScene";
        sb.AppendLine($"[{attrName}({string.Join(", ", args)})]");
    }

    private static string EmitPartialCompanion(
        string ns,
        string primaryClassName,
        string windowClassName,
        SceneDocument document,
        bool emitAsWindow,
        bool includeWindowWrapper,
        ModelCodeGenContext? modelCtx,
        string? sidecarSourcePath)
    {
        var sb = new StringBuilder();
        sb.AppendLine("using ScratchGround;");
        if (!string.IsNullOrWhiteSpace(document.ModelBinding?.ModelNamespace) &&
            !string.Equals(document.ModelBinding.ModelNamespace, ns, StringComparison.Ordinal))
        {
            sb.AppendLine($"using {document.ModelBinding.ModelNamespace};");
        }
        sb.AppendLine();
        sb.AppendLine($"namespace {ns};");
        sb.AppendLine();
        if (emitAsWindow || modelCtx is not null || !string.IsNullOrWhiteSpace(sidecarSourcePath))
        {
            EmitUiViewOrSceneAttribute(sb, emitAsWindow, document.Name, modelCtx?.ModelTypeName, sidecarSourcePath);
        }
        sb.AppendLine($"public sealed partial class {primaryClassName}");
        sb.AppendLine("{");
        sb.AppendLine("    partial void OnInitialize()");
        sb.AppendLine("    {");
        sb.AppendLine("        // Initialize domain state or bindings here.");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine(emitAsWindow
            ? "    partial void OnAfterActivate(UiAction action, ref bool changed)"
            : "    partial void OnAfterActivate(string? action, ref bool changed)");
        sb.AppendLine("    {");
        sb.AppendLine("        // Handle application-specific actions here.");
        sb.AppendLine("    }");
        sb.AppendLine("}");

        if (includeWindowWrapper)
        {
            sb.AppendLine();
            EmitWindowWrapper(sb, windowClassName, primaryClassName, document);
        }

        return sb.ToString();
    }

    // The scene follows the pointer for the looks that change with it. The scene class always has the method, so what
    // shows it can pass its input from the start.
    private static void EmitTrackPointer(StringBuilder sb, bool used, bool overrideOnInput)
    {
        sb.AppendLine();
        sb.AppendLine("    /// <summary>Follows the pointer for the looks on hover and when pressed. Pass it every input the window or canvas");
        sb.AppendLine("    /// gets, and draw again when it returns true.</summary>");
        if (!used)
        {
            sb.AppendLine("    public bool TrackPointer(UiInputEvent input) => false;");
            return;
        }

        sb.AppendLine("    public bool TrackPointer(UiInputEvent input)");
        sb.AppendLine("    {");
        sb.AppendLine("        (string? hovered, string? pressed) = (HoveredElementId, PressedElementId);");
        sb.AppendLine("        string? over = input.ElementPath is { } path ? input.PresentedFrame?.FindElement(path)?.Id : null;");
        sb.AppendLine("        // A finger hovers over nothing.");
        sb.AppendLine("        string? hover = input.PointerKind == UiPointerKind.Touch ? null : over;");
        sb.AppendLine("        switch (input.Kind)");
        sb.AppendLine("        {");
        sb.AppendLine("            case UiInputKind.PointerMoved:");
        sb.AppendLine("                HoveredElementId = hover;");
        sb.AppendLine("                break;");
        sb.AppendLine("            case UiInputKind.PointerDown when input.Button == UiPointerButton.Primary:");
        sb.AppendLine("                PressedElementId = over;");
        sb.AppendLine("                break;");
        sb.AppendLine("            case UiInputKind.PointerUp when input.Button == UiPointerButton.Primary:");
        sb.AppendLine("                (HoveredElementId, PressedElementId) = (hover, null);");
        sb.AppendLine("                break;");
        sb.AppendLine("            case UiInputKind.PointerLeft or UiInputKind.PointerCaptureLost or UiInputKind.FocusLost:");
        sb.AppendLine("                (HoveredElementId, PressedElementId) = (null, null);");
        sb.AppendLine("                break;");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        return hovered != HoveredElementId || pressed != PressedElementId;");
        sb.AppendLine("    }");
        if (overrideOnInput)
        {
            sb.AppendLine();
            sb.AppendLine("    protected override bool OnInput(WindowsUiInputEvent input) =>");
            sb.AppendLine("        input.ToUiInputEvent() is { } at && TrackPointer(at);");
        }
    }

    private static void EmitWindowWrapper(
        StringBuilder sb,
        string windowClassName,
        string sceneClassName,
        SceneDocument document)
    {
        sb.AppendLine($"public sealed class {windowClassName} : WindowsUiWindow");
        sb.AppendLine("{");
        sb.AppendLine($"    private readonly {sceneClassName} scene = new();");
        sb.AppendLine();
        sb.AppendLine($"    public {windowClassName}() : base(CreateOptions())");
        sb.AppendLine("    {");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout) =>");
        sb.AppendLine("        scene.Describe(ui, layout);");
        sb.AppendLine();
        sb.AppendLine("    protected override void OnActivate(ArrangedElement element)");
        sb.AppendLine("    {");
        sb.AppendLine("        if (element.Options.Interaction is { } interaction)");
        sb.AppendLine("        {");
        sb.AppendLine("            scene.Activate(interaction.Command);");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    protected override bool OnInput(WindowsUiInputEvent input) =>");
        sb.AppendLine("        input.ToUiInputEvent() is { } at && scene.TrackPointer(at);");
        sb.AppendLine();
        sb.AppendLine("    protected override bool HasActiveAnimations() => scene.HasActiveAnimations;");
        sb.AppendLine();
        sb.AppendLine("    protected override void AdvanceAnimations(double elapsedSeconds, double _) =>");
        sb.AppendLine("        scene.AdvanceAnimations(elapsedSeconds);");
        sb.AppendLine();
        sb.AppendLine("    protected override ElementFrame PresentFrame(ElementFrame arrangedFrame) =>");
        sb.AppendLine("        scene.PresentFrame(arrangedFrame);");
        sb.AppendLine();
        sb.AppendLine("    private static WindowsUiHostOptions CreateOptions()");
        sb.AppendLine("    {");
        sb.AppendLine("        WindowsMonitorInfo monitor = WindowsUiHost.CursorMonitor;");
        sb.AppendLine($"        PixelSize size = WindowsUiGeometry.ToPixels({FormatFloat(document.Artboard.Width)}, {FormatFloat(document.Artboard.Height)}, monitor.Dpi);");
        sb.AppendLine("        ScreenPixelRect bounds = WindowsUiGeometry.CenteredWithin(monitor.WorkArea, size);");
        sb.AppendLine($"        return new WindowsUiHostOptions({Quote(document.Name)}, bounds, topmost: false, showInTaskbar: true);");
        sb.AppendLine("    }");
        sb.AppendLine("}");
    }

    private static void EmitNodeCode(
        StringBuilder sb,
        SceneNode node,
        int indent,
        Dictionary<string, string> stateFieldNames,
        Dictionary<string, StateValueKind> stateTypes,
        Dictionary<string, CustomShapeSpec> shapesById,
        ModelCodeGenContext? modelCtx,
        RepeaterCodeGenContext? repeaterCtx = null,
        ActionsCodeGenContext? actionsCtx = null)
    {
        string pad = new(' ', indent);
        string idExpr = string.IsNullOrWhiteSpace(node.Id)
            ? "null"
            : (repeaterCtx is null
                ? Quote(node.Id.Trim())
                : $"$\"{EscapeInterpolatedLiteral(node.Id.Trim())}-{{{repeaterCtx.IndexVar}}}\"");
        if (node.VisibleWhen is not null)
        {
            string cond = FormatCondition(node.VisibleWhen, stateFieldNames, stateTypes, idExpr, modelCtx);
            sb.AppendLine($"{pad}if ({cond})");
            sb.AppendLine($"{pad}{{");
            indent += 4;
            pad = new(' ', indent);
        }

        if (node.Widget is { } widget)
        {
            var callArgs = new List<string>();
            if (widget.AcceptsUiBuilder)
            {
                callArgs.Add("ui");
            }

            if (widget.AcceptsId)
            {
                callArgs.Add(idExpr);
            }

            if (widget.Arguments is not null)
            {
                foreach (KeyValuePair<string, string> kvp in widget.Arguments)
                {
                    if (!string.IsNullOrWhiteSpace(kvp.Key) && !string.IsNullOrWhiteSpace(kvp.Value))
                    {
                        string value = PointerLooks.IsState(kvp.Value)
                            ? FormatCondition(PointerLooks.When(kvp.Value), stateFieldNames, stateTypes, idExpr, modelCtx)
                            : kvp.Value;
                        callArgs.Add(kvp.Key.StartsWith("$arg", StringComparison.Ordinal)
                            ? value
                            : $"{kvp.Key}: {value}");
                    }
                }
            }

            sb.AppendLine($"{pad}{widget.DeclaringType}.{widget.MethodName}({string.Join(", ", callArgs)});");
            if (node.VisibleWhen is not null)
            {
                string outerPad = new(' ', indent - 4);
                sb.AppendLine($"{outerPad}}}");
            }

            return;
        }

        sb.AppendLine($"{pad}using (ui.OpenElement({idExpr}, new ElementOptions");
        sb.AppendLine($"{pad}{{");
        sb.AppendLine($"{pad}    Layout = {FormatLayout(node.Layout)},");

        string? bgExpr = FormatBackgroundWithOverrides(node, idExpr, stateFieldNames, stateTypes, modelCtx);
        if (bgExpr is not null)
        {
            sb.AppendLine($"{pad}    Background = {bgExpr},");
        }

        string? borderExpr = FormatBorderWithOverrides(node, idExpr, stateFieldNames, stateTypes, modelCtx);
        if (borderExpr is not null)
        {
            sb.AppendLine($"{pad}    Border = {borderExpr},");
        }

        string? textExpr = FormatTextWithOverrides(node, idExpr, stateFieldNames, stateTypes, modelCtx, repeaterCtx);
        if (textExpr is not null)
        {
            sb.AppendLine($"{pad}    Text = {textExpr},");
        }
        else if (node.EditableText is { } ed)
        {
            string display = string.IsNullOrEmpty(ed.InitialValue) ? ed.Placeholder : ed.InitialValue;
            sb.AppendLine($"{pad}    // Bind a TextEditor snapshot here for live editing (placeholder: {Quote(ed.Placeholder)})");
            sb.AppendLine($"{pad}    Text = new ElementText({Quote(display)}, new TextStyle({Quote(ed.FontFamily)}, {FormatFloat(ed.FontSize)}, {ed.FontWeight}), {FormatColor(ed.EffectiveTextColor)}, {(ed.Multiline ? "true" : "false")}),");
        }

        if (node.Image is { } img)
        {
            sb.AppendLine($"{pad}    // Bind ElementImage(PixelImage, {FormatFloat(img.Radius)}) from {Quote(img.SourcePath ?? img.PlaceholderLabel)}");
        }

        if (node.Interaction is not null && !string.IsNullOrWhiteSpace(node.Interaction.Action))
        {
            sb.AppendLine($"{pad}    Interaction = {FormatInteractionExpression(node.Interaction, actionsCtx, modelCtx, repeaterCtx)},");
        }

        List<string> paintAspects = [];
        if (node.Painted is { } painted)
        {
            string expr = PaintedPiecesCode.Expression(painted);
            foreach (NodeStateOverride ov in node.Overrides)
            {
                if (ov.Painted is null) continue;
                string cond = FormatCondition(ov.When, stateFieldNames, stateTypes, idExpr, modelCtx);
                expr = $"({cond} ? {PaintedPiecesCode.Expression(ov.Painted)} : {expr})";
            }

            paintAspects.Add(expr);
        }

        if (!string.IsNullOrWhiteSpace(node.ShapeId) && shapesById.TryGetValue(node.ShapeId, out CustomShapeSpec? attachedShape))
        {
            string aspectName = CSharpShapeAspectGenerator.GenerateAspectClassName(attachedShape);
            paintAspects.Add($"new {aspectName}()");
        }

        if (node.ProjectShape is { } projShape && !string.IsNullOrWhiteSpace(projShape.TypeName))
        {
            paintAspects.Add($"new {projShape.TypeName.Trim()}()");
        }

        if (paintAspects.Count > 0)
        {
            sb.AppendLine($"{pad}    PaintAspects = [{string.Join(", ", paintAspects)}],");
        }

        sb.AppendLine($"{pad}}}))");
        sb.AppendLine($"{pad}{{");
        if (node.Repeat is { } repeater && !string.IsNullOrWhiteSpace(repeater.CollectionProperty))
        {
            int depth = (repeaterCtx?.Depth ?? -1) + 1;
            string innerPad = new(' ', indent + 4);
            string loopPad = new(' ', indent + 8);
            string itemVar = SanitizeFieldName(
                string.IsNullOrWhiteSpace(repeater.ItemVariableName) ? "item" : repeater.ItemVariableName);
            string itemsVar = $"__items_{depth}";
            string idxVar = $"__idx_{depth}";
            string collectionExpr = FormatCollectionExpression(repeater.CollectionProperty, modelCtx, repeaterCtx);
            var childRepeaterCtx = new RepeaterCodeGenContext(itemVar, idxVar, depth);

            sb.AppendLine($"{innerPad}if ({collectionExpr} is {{ }} {itemsVar})");
            sb.AppendLine($"{innerPad}{{");
            sb.AppendLine($"{loopPad}int {idxVar} = 0;");
            sb.AppendLine($"{loopPad}foreach (var {itemVar} in {itemsVar})");
            sb.AppendLine($"{loopPad}{{");
            foreach (SceneNode child in node.Children)
            {
                EmitNodeCode(sb, child, indent + 12, stateFieldNames, stateTypes, shapesById, modelCtx, childRepeaterCtx, actionsCtx);
            }
            sb.AppendLine($"{loopPad}    {idxVar}++;");
            sb.AppendLine($"{loopPad}}}");
            sb.AppendLine($"{innerPad}}}");
        }
        else
        {
            foreach (SceneNode child in node.Children)
            {
                EmitNodeCode(sb, child, indent + 4, stateFieldNames, stateTypes, shapesById, modelCtx, repeaterCtx, actionsCtx);
            }
        }
        sb.AppendLine($"{pad}}}");

        if (node.VisibleWhen is not null)
        {
            string outerPad = new(' ', indent - 4);
            sb.AppendLine($"{outerPad}}}");
        }
    }

    private static string FormatInteractionExpression(
        InteractionSpec interaction,
        ActionsCodeGenContext? actionsCtx,
        ModelCodeGenContext? modelCtx,
        RepeaterCodeGenContext? repeaterCtx)
    {
        string radius = FormatFloat(interaction.Radius);
        if (actionsCtx is not null &&
            actionsCtx.ByKeyOrName.TryGetValue(interaction.Action.Trim(), out ActionDefinitionSpec? action))
        {
            string constRef = actionsCtx.ResolveConstRef(action);
            IReadOnlyList<ActionArgumentSpec> args = action.EffectiveArguments;
            if (args.Count == 0)
            {
                return $"new ElementInteraction({constRef}, {radius})";
            }

            string recordType = actionsCtx.ResolveRecordTypeRef(action);
            var argExprs = new List<string>(args.Count);
            foreach (ActionArgumentSpec arg in args)
            {
                string? raw = null;
                interaction.ArgumentBindings?.TryGetValue(arg.Name, out raw);
                argExprs.Add(FormatActionArgumentValue(raw, arg.TypeName, modelCtx, repeaterCtx));
            }

            return $"new ElementInteraction(new UiAction({constRef}, new {recordType}({string.Join(", ", argExprs)})), {radius})";
        }

        return $"new ElementInteraction({Quote(interaction.Action)}, {radius})";
    }

    private static string FormatActionArgumentValue(
        string? rawValue,
        string typeName,
        ModelCodeGenContext? modelCtx,
        RepeaterCodeGenContext? repeaterCtx)
    {
        string trimmed = rawValue?.Trim() ?? string.Empty;
        string normalizedType = typeName.Trim().TrimEnd('?');

        if (trimmed.StartsWith("$model.", StringComparison.Ordinal) && modelCtx is not null)
        {
            string propPath = trimmed["$model.".Length..];
            return $"{modelCtx.PropertyName} is {{ }} __m ? __m.{propPath} : default!";
        }

        if (repeaterCtx is not null)
        {
            if (string.Equals(trimmed, repeaterCtx.ItemVar, StringComparison.Ordinal))
            {
                return repeaterCtx.ItemVar;
            }
            if (trimmed.StartsWith(repeaterCtx.ItemVar + ".", StringComparison.Ordinal))
            {
                return trimmed;
            }
            if (string.Equals(trimmed, "index", StringComparison.OrdinalIgnoreCase))
            {
                return repeaterCtx.IndexVar;
            }
        }

        return normalizedType switch
        {
            "bool" or "System.Boolean" => string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase) ? "true" : "false",
            "int" or "System.Int32" => int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int iv) ? iv.ToString(CultureInfo.InvariantCulture) : "0",
            "float" or "System.Single" => float.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out float fv) ? FormatFloat(fv) : "0f",
            "double" or "System.Double" => double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double dv) ? FormatDouble(dv) : "0.0",
            "string" or "System.String" => Quote(trimmed),
            _ => string.IsNullOrWhiteSpace(trimmed) ? "default!" : trimmed
        };
    }

    private static string? FormatBackgroundWithOverrides(
        SceneNode node,
        string idExpr,
        Dictionary<string, string> stateFieldNames,
        Dictionary<string, StateValueKind> stateTypes,
        ModelCodeGenContext? modelCtx)
    {
        string? expr = node.Background is null ? null : FormatBackground(node.Background);
        foreach (NodeStateOverride ov in node.Overrides)
        {
            if (ov.Background is null) continue;
            string cond = FormatCondition(ov.When, stateFieldNames, stateTypes, idExpr, modelCtx);
            expr = $"({cond} ? {FormatBackground(ov.Background)} : {expr ?? "null"})";
        }
        return expr;
    }

    private static string? FormatBorderWithOverrides(
        SceneNode node,
        string idExpr,
        Dictionary<string, string> stateFieldNames,
        Dictionary<string, StateValueKind> stateTypes,
        ModelCodeGenContext? modelCtx)
    {
        string? expr = node.Border is null ? null : FormatBorder(node.Border);
        foreach (NodeStateOverride ov in node.Overrides)
        {
            if (ov.Border is null) continue;
            string cond = FormatCondition(ov.When, stateFieldNames, stateTypes, idExpr, modelCtx);
            expr = $"({cond} ? {FormatBorder(ov.Border)} : {expr ?? "null"})";
        }
        return expr;
    }

    private static string? FormatTextWithOverrides(
        SceneNode node,
        string idExpr,
        Dictionary<string, string> stateFieldNames,
        Dictionary<string, StateValueKind> stateTypes,
        ModelCodeGenContext? modelCtx,
        RepeaterCodeGenContext? repeaterCtx = null)
    {
        string? expr;
        if (!string.IsNullOrWhiteSpace(node.TextBindingProperty))
        {
            TextSpec styleSource = node.Text ?? new TextSpec(string.Empty, Color: new DrawColorSpec(0.93f, 0.95f, 0.99f));
            string contentExpr = FormatBoundTextExpression(node.TextBindingProperty, styleSource.Content, modelCtx, repeaterCtx);
            expr = FormatTextWithContentExpr(styleSource, contentExpr);
        }
        else
        {
            expr = node.Text is null ? null : FormatText(node.Text);
        }

        foreach (NodeStateOverride ov in node.Overrides)
        {
            if (ov.Text is null) continue;
            string cond = FormatCondition(ov.When, stateFieldNames, stateTypes, idExpr, modelCtx);
            expr = $"({cond} ? {FormatText(ov.Text)} : {expr ?? "null"})";
        }
        return expr;
    }

    private static string FormatCollectionExpression(
        string collectionProperty,
        ModelCodeGenContext? modelCtx,
        RepeaterCodeGenContext? repeaterCtx)
    {
        string trimmed = collectionProperty.Trim();
        if (repeaterCtx is not null && trimmed.StartsWith(repeaterCtx.ItemVar + ".", StringComparison.Ordinal))
        {
            return trimmed;
        }

        string propOwner = modelCtx?.PropertyName ?? "Model";
        return $"{propOwner}?.{trimmed}";
    }

    private static string EscapeInterpolatedLiteral(string literal) =>
        literal.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("{", "{{").Replace("}", "}}");

    private static string FormatBoundTextExpression(
        string bindingExpression,
        string fallback,
        ModelCodeGenContext? modelCtx,
        RepeaterCodeGenContext? repeaterCtx = null)
    {
        string propOwner = modelCtx?.PropertyName ?? "Model";
        string trimmed = bindingExpression.Trim();
        if (modelCtx?.Parameters?.GetValueOrDefault(trimmed) is { } parameterType)
        {
            return parameterType.TrimEnd('?') == "string" ? trimmed : $"$\"{{{trimmed}}}\"";
        }

        if (trimmed.Contains('{') && trimmed.Contains('}'))
        {
            string escaped = trimmed.Replace("\\", "\\\\").Replace("\"", "\\\"");
            string interpolated = BindingTemplateRegex().Replace(escaped, match =>
            {
                string token = match.Groups[1].Value;
                if (repeaterCtx is not null)
                {
                    if (string.Equals(token, "index", StringComparison.OrdinalIgnoreCase))
                    {
                        return $"{{{repeaterCtx.IndexVar}}}";
                    }

                    if (string.Equals(token, repeaterCtx.ItemVar, StringComparison.Ordinal))
                    {
                        return $"{{{repeaterCtx.ItemVar}}}";
                    }

                    if (token.StartsWith(repeaterCtx.ItemVar + ".", StringComparison.Ordinal))
                    {
                        return $"{{{token}}}";
                    }
                }

                return $"{{{propOwner}?.{token}}}";
            });
            return $"$\"{interpolated}\"";
        }

        if (repeaterCtx is not null)
        {
            if (string.Equals(trimmed, "index", StringComparison.OrdinalIgnoreCase))
            {
                return $"{repeaterCtx.IndexVar}.ToString()";
            }

            if (string.Equals(trimmed, repeaterCtx.ItemVar, StringComparison.Ordinal))
            {
                return $"$\"{{{repeaterCtx.ItemVar}}}\"";
            }

            if (trimmed.StartsWith(repeaterCtx.ItemVar + ".", StringComparison.Ordinal))
            {
                return $"$\"{{{trimmed}}}\"";
            }
        }

        ProjectModelProperty? schemaProp = modelCtx?.FindProperty(trimmed);
        if (schemaProp?.Kind == ModelPropertyKind.String)
        {
            return $"{propOwner}?.{trimmed} ?? {Quote(fallback)}";
        }

        return $"{propOwner}?.{trimmed}?.ToString() ?? {Quote(fallback)}";
    }

    private static string FormatTextWithContentExpr(TextSpec text, string contentExpr) =>
        $"new ElementText({contentExpr}, new TextStyle({Quote(text.FontFamily)}, {FormatFloat(text.FontSize)}, {text.FontWeight}), {FormatColor(text.Color)}, {(text.Wrap ? "true" : "false")})";

    private static void EmitRuleMutation(StringBuilder sb, SceneStateVariable state, string field, InteractionRule rule)
    {
        switch (rule.Mutation)
        {
            case StateMutationKind.Toggle when state.Kind == StateValueKind.Bool:
                sb.AppendLine($"                {field} = !{field};");
                break;

            case StateMutationKind.Set when state.Kind == StateValueKind.Bool:
                string lit = string.Equals(rule.Value, "true", StringComparison.OrdinalIgnoreCase) ? "true" : "false";
                sb.AppendLine($"                {field} = {lit};");
                break;

            case StateMutationKind.Set:
                sb.AppendLine($"                {field} = {Quote(rule.Value ?? state.InitialValue)};");
                break;

            case StateMutationKind.Cycle when state.Kind == StateValueKind.Bool:
                sb.AppendLine($"                {field} = !{field};");
                break;

            case StateMutationKind.Cycle:
                IReadOnlyList<string> allowed = state.AllowedValues.Count > 0 ? state.AllowedValues : [state.InitialValue];
                string cases = string.Join(", ",
                    allowed.Select((val, idx) => $"{Quote(val)} => {Quote(allowed[(idx + 1) % allowed.Count])}"));
                sb.AppendLine($"                {field} = {field} switch {{ {cases}, _ => {Quote(allowed[0])} }};");
                break;
        }
    }

    private static string FormatCondition(
        StateCondition condition,
        Dictionary<string, string> stateFieldNames,
        Dictionary<string, StateValueKind> stateTypes,
        string? idExpr = null,
        ModelCodeGenContext? modelCtx = null)
    {
        if (modelCtx is { InWidget: true } && PointerLooks.IsState(condition.StateName))
        {
            string told = PointerLooks.All.First(look => string.Equals(look.State, condition.StateName, StringComparison.OrdinalIgnoreCase)).Parameter;
            return string.Equals(condition.ExpectedValue, "true", StringComparison.OrdinalIgnoreCase) != condition.Negate ? told : $"!{told}";
        }

        if (string.Equals(condition.StateName, "$hover", StringComparison.OrdinalIgnoreCase))
        {
            bool expectTrue = string.Equals(condition.ExpectedValue, "true", StringComparison.OrdinalIgnoreCase);
            bool effective = condition.Negate ? !expectTrue : expectTrue;
            string op = effective ? "==" : "!=";
            return $"HoveredElementId {op} {idExpr ?? "null"}";
        }

        if (string.Equals(condition.StateName, "$pressed", StringComparison.OrdinalIgnoreCase))
        {
            bool expectTrue = string.Equals(condition.ExpectedValue, "true", StringComparison.OrdinalIgnoreCase);
            bool effective = condition.Negate ? !expectTrue : expectTrue;
            string op = effective ? "==" : "!=";
            return $"PressedElementId {op} {idExpr ?? "null"}";
        }

        if (condition.StateName.StartsWith("$model.", StringComparison.OrdinalIgnoreCase))
        {
            string propName = condition.StateName["$model.".Length..].Trim();
            string owner = modelCtx?.PropertyName ?? "Model";
            ProjectModelProperty? schemaProp = modelCtx?.FindProperty(propName);
            if (schemaProp?.Kind == ModelPropertyKind.Bool ||
                string.Equals(condition.ExpectedValue, "true", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(condition.ExpectedValue, "false", StringComparison.OrdinalIgnoreCase))
            {
                bool expectTrue = string.Equals(condition.ExpectedValue, "true", StringComparison.OrdinalIgnoreCase);
                bool effective = condition.Negate ? !expectTrue : expectTrue;
                string op = effective ? "==" : "!=";
                return $"{owner}?.{propName} {op} true";
            }

            if (schemaProp?.Kind == ModelPropertyKind.Enum)
            {
                string enumType = schemaProp.TypeName.TrimEnd('?');
                string op = condition.Negate ? "!=" : "==";
                return $"{owner}?.{propName} {op} {enumType}.{condition.ExpectedValue}";
            }

            string eq = $"string.Equals({owner}?.{propName}?.ToString(), {Quote(condition.ExpectedValue)}, StringComparison.OrdinalIgnoreCase)";
            return condition.Negate ? $"!{eq}" : eq;
        }

        if (!stateFieldNames.TryGetValue(condition.StateName, out string? field))
        {
            return condition.Negate ? "true" : "false";
        }

        StateValueKind kind = stateTypes[condition.StateName];
        if (kind == StateValueKind.Bool)
        {
            bool expectTrue = string.Equals(condition.ExpectedValue, "true", StringComparison.OrdinalIgnoreCase);
            bool effective = condition.Negate ? !expectTrue : expectTrue;
            return effective ? field : $"!{field}";
        }

        string cmpOp = condition.Negate ? "!=" : "==";
        return $"{field} {cmpOp} {Quote(condition.ExpectedValue)}";
    }

    private static bool UsesBuiltInPointerState(IReadOnlyList<SceneNode> nodes)
    {
        foreach (SceneNode node in nodes)
        {
            if (PointerLooks.UsedIn(node))
            {
                return true;
            }
        }

        return false;
    }

    private static void EmitSurfaceAnimationFactory(StringBuilder sb, SurfaceAnimationSpec surface)
    {
        string methodName = $"CreateSurfaceAnimation_{SanitizeIdentifier(surface.Id)}";
        double duration = double.IsFinite(surface.DurationSeconds) && surface.DurationSeconds > 0 ? surface.DurationSeconds : 0.28;
        sb.AppendLine();
        sb.AppendLine($"    public static WindowsUiSurfaceAnimation {methodName}(double startTimeSeconds = 0.0)");
        sb.AppendLine("    {");
        sb.AppendLine($"        double duration = {FormatDouble(duration)};");
        sb.AppendLine($"        var start = new WindowsUiSurfacePresentation({FormatFloat(surface.FromOffsetX)}, {FormatFloat(surface.FromOffsetY)}, {FormatFloat(Math.Max(0.05f, surface.FromScaleX))}, {FormatFloat(Math.Max(0.05f, surface.FromScaleY))}, {FormatFloat(Math.Clamp(surface.FromOpacity, 0f, 1f))}, isVisible: true, acceptsInput: false);");
        sb.AppendLine($"        var end = new WindowsUiSurfacePresentation({FormatFloat(surface.ToOffsetX)}, {FormatFloat(surface.ToOffsetY)}, {FormatFloat(Math.Max(0.05f, surface.ToScaleX))}, {FormatFloat(Math.Max(0.05f, surface.ToScaleY))}, {FormatFloat(Math.Clamp(surface.ToOpacity, 0f, 1f))}, isVisible: true, acceptsInput: true);");
        sb.AppendLine("        return new WindowsUiSurfaceAnimation(");
        sb.AppendLine("            startTimeSeconds,");
        sb.AppendLine("            start,");
        sb.AppendLine("            end,");
        sb.AppendLine("            new WindowsUiAnimationTrack([new(0.0, start.OffsetXDips), new(duration, end.OffsetXDips)]),");
        sb.AppendLine("            new WindowsUiAnimationTrack([new(0.0, start.OffsetYDips), new(duration, end.OffsetYDips)]),");
        sb.AppendLine("            new WindowsUiAnimationTrack([new(0.0, start.ScaleX), new(duration, end.ScaleX)]),");
        sb.AppendLine("            new WindowsUiAnimationTrack([new(0.0, start.ScaleY), new(duration, end.ScaleY)]),");
        sb.AppendLine("            new WindowsUiAnimationTrack([new(0.0, start.Opacity), new(duration, end.Opacity)]));");
        sb.AppendLine("    }");
    }

    private static string FormatLayout(LayoutSpec layout)
    {
        var options = new StringBuilder();
        options.Append($"Width = {FormatSize(layout.Width)}, Height = {FormatSize(layout.Height)}");
        if (layout.AlignX != ElementAlign.Start)
        {
            options.Append($", AlignX = ElementAlign.{layout.AlignX}");
        }

        if (layout.AlignY != ElementAlign.Start)
        {
            options.Append($", AlignY = ElementAlign.{layout.AlignY}");
        }

        if (layout.Sides is { } sides)
        {
            options.Append($", Sides = new ElementPadding({FormatFloat(sides.Left)}, {FormatFloat(sides.Top)}, {FormatFloat(sides.Right)}, {FormatFloat(sides.Bottom)})");
        }

        if (layout.AspectRatio > 0)
        {
            options.Append($", AspectRatio = {FormatFloat(layout.AspectRatio)}");
        }

        return $"new ElementLayout(ElementDirection.{layout.Direction}, {FormatFloat(layout.Padding)}, {FormatFloat(layout.Gap)}) {{ {options} }}";
    }

    private static string FormatSize(SizeSpec size)
    {
        string basic = size.Mode switch
        {
            ElementSizeMode.Fixed => $"ElementSize.Fixed({FormatFloat(size.Value)})",
            ElementSizeMode.Grow => "ElementSize.Grow",
            ElementSizeMode.Percent => $"ElementSize.Percent({FormatFloat(size.Value)})",
            _ => "ElementSize.Fit"
        };

        if (size.Mode == ElementSizeMode.Fixed || !size.HasLimits)
        {
            return basic;
        }

        var limits = new List<string>(3);
        if (size.Min > 0)
        {
            limits.Add($"Min = {FormatFloat(size.Min)}");
        }

        if (size.Max > 0)
        {
            limits.Add($"Max = {FormatFloat(size.Max)}");
        }

        if (size.Shrink && size.Mode != ElementSizeMode.Percent)
        {
            limits.Add("Shrink = true");
        }

        return limits.Count == 0 ? basic : $"{basic} with {{ {string.Join(", ", limits)} }}";
    }

    private static string FormatBackground(BackgroundSpec bg) =>
        $"new ElementBackground({FormatColor(bg.Color)}, {FormatFloat(bg.Radius)})";

    private static string FormatBorder(BorderSpec border) =>
        $"new ElementBorder({FormatColor(border.Color)}, {FormatFloat(border.Width)}, {FormatFloat(border.Radius)})";

    private static string FormatText(TextSpec text) =>
        $"new ElementText({Quote(text.Content)}, new TextStyle({Quote(text.FontFamily)}, {FormatFloat(text.FontSize)}, {text.FontWeight}), {FormatColor(text.Color)}, {(text.Wrap ? "true" : "false")})";

    private static string FormatColor(DrawColorSpec c) =>
        $"new DrawColor({FormatFloat(c.R)}, {FormatFloat(c.G)}, {FormatFloat(c.B)}, {FormatFloat(c.A)})";

    private static bool IsSurfaceAnimationKind(string? kind) =>
        !string.IsNullOrWhiteSpace(kind) &&
        (kind.Contains("Surface", StringComparison.OrdinalIgnoreCase));

    private static bool IsKeyframeCurveKind(string? kind) =>
        !string.IsNullOrWhiteSpace(kind) &&
        (kind.Contains("KeyframeCurve", StringComparison.OrdinalIgnoreCase));

    private static string FormatEasing(EasingKind kind) => kind switch
    {
        EasingKind.Linear => "Easing.Clamp01",
        EasingKind.OutCubic => "Easing.OutCubic",
        EasingKind.InCubic => "Easing.InCubic",
        EasingKind.OutBack => "t => Easing.OutBack(t)",
        EasingKind.OutBounce => "Easing.OutBounce",
        _ => "Easing.OutCubic"
    };

    private static string FormatFloat(float value) =>
        (float.IsFinite(value) ? value : 0f).ToString("0.###", CultureInfo.InvariantCulture) + "f";

    private static string FormatDouble(double value) =>
        (double.IsFinite(value) ? value : 0.25).ToString("0.###", CultureInfo.InvariantCulture);

    internal static string Quote(string? value)
    {
        string raw = value ?? string.Empty;
        string escaped = raw
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);
        return $"\"{escaped}\"";
    }

    private static IReadOnlyList<string> CollectWidgetNamespaces(SceneDocument document, string currentNamespace)
    {
        var set = new SortedSet<string>(StringComparer.Ordinal);
        void Visit(IReadOnlyList<SceneNode> nodes)
        {
            foreach (SceneNode n in nodes)
            {
                if (n.Widget is { } w &&
                    !string.IsNullOrWhiteSpace(w.Namespace) &&
                    !string.Equals(w.Namespace, "ScratchGround", StringComparison.Ordinal) &&
                    !string.Equals(w.Namespace, currentNamespace, StringComparison.Ordinal))
                {
                    set.Add(w.Namespace);
                }

                if (n.ProjectShape is { } ps &&
                    !string.IsNullOrWhiteSpace(ps.Namespace) &&
                    !string.Equals(ps.Namespace, "ScratchGround", StringComparison.Ordinal) &&
                    !string.Equals(ps.Namespace, currentNamespace, StringComparison.Ordinal))
                {
                    set.Add(ps.Namespace);
                }
                Visit(n.Children);
            }
        }

        Visit(document.RootNodes);
        foreach (SceneOverlay overlay in document.Overlays)
        {
            Visit([overlay.Root]);
        }

        return set.ToArray();
    }

    public static string SanitizeNamespace(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "MyApp";
        }

        string[] parts = raw.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return "MyApp";
        }

        return string.Join(".", parts.Select(SanitizeTypeName));
    }

    public static string SanitizeTypeName(string? raw)
    {
        string ident = SanitizeIdentifier(raw);
        if (ident.Length == 0)
        {
            return "GeneratedScene";
        }

        return char.ToUpperInvariant(ident[0]) + ident[1..];
    }

    public static string SanitizeFieldName(string? raw)
    {
        string ident = SanitizeIdentifier(raw);
        if (ident.Length == 0)
        {
            return "stateValue";
        }

        string camel = char.ToLowerInvariant(ident[0]) + ident[1..];
        return CSharpKeywords.Contains(camel) ? $"@{camel}" : camel;
    }

    public static string SanitizeIdentifier(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "Item";
        }

        var sb = new StringBuilder();
        bool capitalizeNext = false;
        foreach (char ch in raw.Trim())
        {
            if (char.IsLetterOrDigit(ch) || ch == '_')
            {
                if (sb.Length == 0 && char.IsDigit(ch))
                {
                    sb.Append('_');
                }

                sb.Append(capitalizeNext ? char.ToUpperInvariant(ch) : ch);
                capitalizeNext = false;
            }
            else
            {
                capitalizeNext = sb.Length > 0;
            }
        }

        string result = sb.Length == 0 ? "Item" : sb.ToString();
        return CSharpKeywords.Contains(result) ? $"@{result}" : result;
    }
}
