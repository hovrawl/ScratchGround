using System.Globalization;
using System.Text;
using ScratchGround;
using ScratchGround.Designer.Model;

namespace ScratchGround.Designer.CodeGen;

public sealed record CodeGenOptions(
    string NamespaceName = "MyApp",
    string? ClassName = null,
    bool IncludeWindowWrapper = false);

public static class CSharpSceneGenerator
{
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

    public static string Generate(SceneDocument document, CodeGenOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        CodeGenOptions opt = options ?? new CodeGenOptions();

        string ns = SanitizeNamespace(opt.NamespaceName);
        string baseClassName = SanitizeTypeName(string.IsNullOrWhiteSpace(opt.ClassName) ? document.Name : opt.ClassName!);
        string sceneClassName = baseClassName.EndsWith("Scene", StringComparison.Ordinal)
            ? baseClassName
            : $"{baseClassName}Scene";
        string windowClassName = baseClassName.EndsWith("Window", StringComparison.Ordinal)
            ? baseClassName
            : $"{baseClassName}Window";

        var stateFieldNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var stateTypes = new Dictionary<string, StateValueKind>(StringComparer.Ordinal);
        foreach (SceneStateVariable state in document.States)
        {
            stateFieldNames[state.Name] = SanitizeFieldName(state.Name);
            stateTypes[state.Name] = state.Kind;
        }

        var trackFieldNames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (AnimationTrackSpec track in document.Animations)
        {
            trackFieldNames[track.Id] = $"anim_{SanitizeIdentifier(track.Id)}";
        }

        var sb = new StringBuilder();
        sb.AppendLine("using ScratchGround;");
        sb.AppendLine();
        sb.AppendLine($"namespace {ns};");
        sb.AppendLine();
        sb.AppendLine($"public sealed class {sceneClassName}");
        sb.AppendLine("{");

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

        // Animation transition fields
        foreach (AnimationTrackSpec track in document.Animations)
        {
            string field = trackFieldNames[track.Id];
            double duration = double.IsFinite(track.DurationSeconds) && track.DurationSeconds > 0 ? track.DurationSeconds : 0.25;
            string easingExpr = FormatEasing(track.Easing);
            sb.AppendLine($"    private readonly ScalarTransition {field} = new(0f, {FormatDouble(duration)}, {easingExpr});");
        }

        if (document.States.Count > 0 || document.Animations.Count > 0)
        {
            sb.AppendLine();
        }

        // HasActiveAnimations
        if (document.Animations.Count == 0)
        {
            sb.AppendLine("    public bool HasActiveAnimations => false;");
        }
        else
        {
            string expr = string.Join(" || ", document.Animations.Select(t => $"{trackFieldNames[t.Id]}.IsRunning"));
            sb.AppendLine($"    public bool HasActiveAnimations => {expr};");
        }

        sb.AppendLine();

        // Describe
        sb.AppendLine("    public IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout)");
        sb.AppendLine("    {");
        sb.AppendLine("        var ui = new UiBuilder();");
        foreach (SceneNode root in document.RootNodes)
        {
            EmitNodeCode(sb, root, indent: 8, stateFieldNames, stateTypes);
        }
        sb.AppendLine("        return ui.Complete();");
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
                string cond = FormatCondition(overlay.VisibleWhen, stateFieldNames, stateTypes);
                sb.AppendLine($"        if (!({cond})) return Array.Empty<ElementDescription>();");
            }
            sb.AppendLine("        var ui = new UiBuilder();");
            EmitNodeCode(sb, overlay.Root, indent: 8, stateFieldNames, stateTypes);
            sb.AppendLine("        return ui.Complete();");
            sb.AppendLine("    }");
        }

        // Activate
        sb.AppendLine();
        sb.AppendLine("    public bool Activate(string? action, double nowSeconds = 0)");
        sb.AppendLine("    {");
        sb.AppendLine("        bool changed = false;");
        if (document.Rules.Count > 0)
        {
            sb.AppendLine("        switch (action)");
            sb.AppendLine("        {");
            foreach (IGrouping<string, InteractionRule> group in document.Rules.GroupBy(r => r.TriggerAction, StringComparer.Ordinal))
            {
                sb.AppendLine($"            case {Quote(group.Key)}:");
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

        if (document.Animations.Count > 0)
        {
            sb.AppendLine("        if (changed)");
            sb.AppendLine("        {");
            foreach (AnimationTrackSpec track in document.Animations)
            {
                string field = trackFieldNames[track.Id];
                string targetExpr = track.ActiveWhen is null
                    ? "1f"
                    : $"({FormatCondition(track.ActiveWhen, stateFieldNames, stateTypes)} ? 1f : 0f)";
                sb.AppendLine($"            {field}.Retarget({targetExpr}, nowSeconds);");
            }
            sb.AppendLine("        }");
        }

        sb.AppendLine("        return changed;");
        sb.AppendLine("    }");

        // AdvanceAnimations
        sb.AppendLine();
        sb.AppendLine("    public void AdvanceAnimations(double elapsedSeconds)");
        sb.AppendLine("    {");
        foreach (AnimationTrackSpec track in document.Animations)
        {
            sb.AppendLine($"        {trackFieldNames[track.Id]}.Advance(elapsedSeconds);");
        }
        sb.AppendLine("    }");

        // PresentFrame
        sb.AppendLine();
        sb.AppendLine("    public ElementFrame PresentFrame(ElementFrame frame)");
        sb.AppendLine("    {");
        if (document.Animations.Count > 0)
        {
            sb.AppendLine("        ElementFrame current = frame;");
            foreach (AnimationTrackSpec track in document.Animations)
            {
                string field = trackFieldNames[track.Id];
                string leafId = track.TargetPath.Split('/').Last();
                sb.AppendLine($"        if (current.Elements.FirstOrDefault(e => e.Id == {Quote(leafId)}) is {{ }} target_{SanitizeIdentifier(track.Id)})");
                sb.AppendLine("        {");
                sb.AppendLine($"            float p = {field}.Value;");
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
            sb.AppendLine("        return current;");
        }
        else
        {
            sb.AppendLine("        return frame;");
        }
        sb.AppendLine("    }");
        sb.AppendLine("}");

        if (opt.IncludeWindowWrapper)
        {
            sb.AppendLine();
            EmitWindowWrapper(sb, windowClassName, sceneClassName, document);
        }

        return sb.ToString();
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
        sb.AppendLine("    protected override IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout) =>");
        sb.AppendLine("        scene.Describe(layout);");
        sb.AppendLine();
        sb.AppendLine("    protected override void OnActivate(ArrangedElement element) =>");
        sb.AppendLine("        scene.Activate(element.Options.Interaction?.Action);");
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
        Dictionary<string, StateValueKind> stateTypes)
    {
        string pad = new(' ', indent);
        if (node.VisibleWhen is not null)
        {
            string cond = FormatCondition(node.VisibleWhen, stateFieldNames, stateTypes);
            sb.AppendLine($"{pad}if ({cond})");
            sb.AppendLine($"{pad}{{");
            indent += 4;
            pad = new(' ', indent);
        }

        string idExpr = string.IsNullOrWhiteSpace(node.Id) ? "null" : Quote(node.Id.Trim());
        sb.AppendLine($"{pad}using (ui.OpenElement({idExpr}, new ElementOptions");
        sb.AppendLine($"{pad}{{");
        sb.AppendLine($"{pad}    Layout = {FormatLayout(node.Layout)},");

        string? bgExpr = FormatBackgroundWithOverrides(node, stateFieldNames, stateTypes);
        if (bgExpr is not null)
        {
            sb.AppendLine($"{pad}    Background = {bgExpr},");
        }

        string? borderExpr = FormatBorderWithOverrides(node, stateFieldNames, stateTypes);
        if (borderExpr is not null)
        {
            sb.AppendLine($"{pad}    Border = {borderExpr},");
        }

        string? textExpr = FormatTextWithOverrides(node, stateFieldNames, stateTypes);
        if (textExpr is not null)
        {
            sb.AppendLine($"{pad}    Text = {textExpr},");
        }

        if (node.Interaction is not null && !string.IsNullOrWhiteSpace(node.Interaction.Action))
        {
            sb.AppendLine($"{pad}    Interaction = new ElementInteraction({Quote(node.Interaction.Action)}, {FormatFloat(node.Interaction.Radius)}),");
        }

        sb.AppendLine($"{pad}}}))");
        sb.AppendLine($"{pad}{{");
        foreach (SceneNode child in node.Children)
        {
            EmitNodeCode(sb, child, indent + 4, stateFieldNames, stateTypes);
        }
        sb.AppendLine($"{pad}}}");

        if (node.VisibleWhen is not null)
        {
            string outerPad = new(' ', indent - 4);
            sb.AppendLine($"{outerPad}}}");
        }
    }

    private static string? FormatBackgroundWithOverrides(
        SceneNode node,
        Dictionary<string, string> stateFieldNames,
        Dictionary<string, StateValueKind> stateTypes)
    {
        string? expr = node.Background is null ? null : FormatBackground(node.Background);
        foreach (NodeStateOverride ov in node.Overrides)
        {
            if (ov.Background is null) continue;
            string cond = FormatCondition(ov.When, stateFieldNames, stateTypes);
            expr = $"({cond} ? {FormatBackground(ov.Background)} : {expr ?? "null"})";
        }
        return expr;
    }

    private static string? FormatBorderWithOverrides(
        SceneNode node,
        Dictionary<string, string> stateFieldNames,
        Dictionary<string, StateValueKind> stateTypes)
    {
        string? expr = node.Border is null ? null : FormatBorder(node.Border);
        foreach (NodeStateOverride ov in node.Overrides)
        {
            if (ov.Border is null) continue;
            string cond = FormatCondition(ov.When, stateFieldNames, stateTypes);
            expr = $"({cond} ? {FormatBorder(ov.Border)} : {expr ?? "null"})";
        }
        return expr;
    }

    private static string? FormatTextWithOverrides(
        SceneNode node,
        Dictionary<string, string> stateFieldNames,
        Dictionary<string, StateValueKind> stateTypes)
    {
        string? expr = node.Text is null ? null : FormatText(node.Text);
        foreach (NodeStateOverride ov in node.Overrides)
        {
            if (ov.Text is null) continue;
            string cond = FormatCondition(ov.When, stateFieldNames, stateTypes);
            expr = $"({cond} ? {FormatText(ov.Text)} : {expr ?? "null"})";
        }
        return expr;
    }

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
        Dictionary<string, StateValueKind> stateTypes)
    {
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

        string op = condition.Negate ? "!=" : "==";
        return $"{field} {op} {Quote(condition.ExpectedValue)}";
    }

    private static string FormatLayout(LayoutSpec layout) =>
        $"new ElementLayout(ElementDirection.{layout.Direction}, {FormatFloat(layout.Padding)}, {FormatFloat(layout.Gap)}) {{ Width = {FormatSize(layout.Width)}, Height = {FormatSize(layout.Height)} }}";

    private static string FormatSize(SizeSpec size) => size.Mode switch
    {
        ElementSizeMode.Fixed => $"ElementSize.Fixed({FormatFloat(size.Value)})",
        ElementSizeMode.Grow => "ElementSize.Grow",
        _ => "ElementSize.Fit"
    };

    private static string FormatBackground(BackgroundSpec bg) =>
        $"new ElementBackground({FormatColor(bg.Color)}, {FormatFloat(bg.Radius)})";

    private static string FormatBorder(BorderSpec border) =>
        $"new ElementBorder({FormatColor(border.Color)}, {FormatFloat(border.Width)}, {FormatFloat(border.Radius)})";

    private static string FormatText(TextSpec text) =>
        $"new ElementText({Quote(text.Content)}, new TextStyle({Quote(text.FontFamily)}, {FormatFloat(text.FontSize)}, {text.FontWeight}), {FormatColor(text.Color)}, {(text.Wrap ? "true" : "false")})";

    private static string FormatColor(DrawColorSpec c) =>
        $"new DrawColor({FormatFloat(c.R)}, {FormatFloat(c.G)}, {FormatFloat(c.B)}, {FormatFloat(c.A)})";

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

    private static string Quote(string? value)
    {
        string raw = value ?? string.Empty;
        string escaped = raw
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);
        return $"\"{escaped}\"";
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
