using System.Text.RegularExpressions;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Project;

namespace ScratchGround.Designer.Runtime;

public sealed partial class PreviewRuntimeState
{
    public const string HoverStateName = "$hover";
    public const string PressedStateName = "$pressed";
    public const string ModelStatePrefix = "$model.";

    private readonly Dictionary<string, string> values = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> modelValues = new(StringComparer.Ordinal);

    [GeneratedRegex(@"\{([A-Za-z_][A-Za-z0-9_.]*)\}", RegexOptions.CultureInvariant)]
    private static partial Regex TemplateTokenRegex();

    public string? HoveredElementPath { get; set; }

    public string? PressedElementPath { get; set; }

    /// <summary>Inside a widget, whether the use of it is hovered or pressed; null in a scene, where each element is its
    /// own.</summary>
    public (bool Hovered, bool Pressed)? WidgetPointer { get; set; }

    public PreviewRuntimeState(SceneDocument? document = null)
    {
        if (document is not null)
        {
            ResetToInitial(document);
        }
    }

    public IReadOnlyDictionary<string, string> Values => values;

    public IReadOnlyDictionary<string, string> ModelValues => modelValues;

    public void ResetToInitial(SceneDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        values.Clear();
        modelValues.Clear();
        HoveredElementPath = null;
        PressedElementPath = null;
        foreach (SceneStateVariable state in document.States)
        {
            values[state.Name] = NormalizeValue(state, state.InitialValue);
        }

        if (document.ModelBinding?.SampleValues is { } samples)
        {
            foreach (KeyValuePair<string, string> kvp in samples)
            {
                modelValues[kvp.Key] = kvp.Value ?? string.Empty;
            }
        }
    }

    public void SyncWithDocument(SceneDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        HashSet<string> validNames = new(StringComparer.Ordinal);
        foreach (SceneStateVariable state in document.States)
        {
            validNames.Add(state.Name);
            if (!values.ContainsKey(state.Name))
            {
                values[state.Name] = NormalizeValue(state, state.InitialValue);
            }
        }

        List<string> stale = values.Keys.Where(k => !validNames.Contains(k)).ToList();
        foreach (string key in stale)
        {
            values.Remove(key);
        }

        if (document.ModelBinding?.SampleValues is { } samples)
        {
            foreach (KeyValuePair<string, string> kvp in samples)
            {
                if (!modelValues.ContainsKey(kvp.Key))
                {
                    modelValues[kvp.Key] = kvp.Value ?? string.Empty;
                }
            }
        }
    }

    public void SyncModelSchema(ProjectModelDescriptor? model)
    {
        if (model is null)
        {
            return;
        }

        foreach (ProjectModelProperty prop in model.Properties)
        {
            if (!modelValues.ContainsKey(prop.Name))
            {
                modelValues[prop.Name] = prop.DefaultSampleValue;
            }
        }
    }

    public string? GetModelValue(string propertyName) =>
        modelValues.TryGetValue(propertyName, out string? value) ? value : null;

    public void SetModelValue(string propertyName, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(propertyName);
        modelValues[propertyName] = value ?? string.Empty;
    }

    public string ResolveBoundText(
        string bindingExpression,
        string fallback,
        string? itemVariableName = null,
        IReadOnlyDictionary<string, string>? itemValues = null,
        int? itemIndex = null)
    {
        if (string.IsNullOrWhiteSpace(bindingExpression))
        {
            return fallback;
        }

        string trimmed = bindingExpression.Trim();
        if (trimmed.Contains('{') && trimmed.Contains('}'))
        {
            return TemplateTokenRegex().Replace(trimmed, match =>
            {
                string token = match.Groups[1].Value;
                if (TryResolveToken(token, itemVariableName, itemValues, itemIndex, out string resolved))
                {
                    return resolved;
                }

                return match.Value;
            });
        }

        return TryResolveToken(trimmed, itemVariableName, itemValues, itemIndex, out string directVal)
            ? directVal
            : fallback;
    }

    private bool TryResolveToken(
        string token,
        string? itemVariableName,
        IReadOnlyDictionary<string, string>? itemValues,
        int? itemIndex,
        out string value)
    {
        if (itemIndex.HasValue && string.Equals(token, "index", StringComparison.OrdinalIgnoreCase))
        {
            value = itemIndex.Value.ToString();
            return true;
        }

        if (!string.IsNullOrWhiteSpace(itemVariableName))
        {
            string varName = itemVariableName.Trim();
            if (string.Equals(token, varName, StringComparison.Ordinal))
            {
                if (itemValues is not null && itemValues.TryGetValue(string.Empty, out string? selfVal))
                {
                    value = selfVal;
                    return true;
                }

                if (itemValues is not null && itemValues.TryGetValue("Value", out string? v))
                {
                    value = v;
                    return true;
                }

                if (itemIndex.HasValue)
                {
                    value = $"Item {itemIndex.Value + 1}";
                    return true;
                }
            }
            else if (token.StartsWith(varName + ".", StringComparison.Ordinal))
            {
                string subProp = token[(varName.Length + 1)..];
                if (itemValues is not null && itemValues.TryGetValue(subProp, out string? subVal))
                {
                    value = subVal;
                    return true;
                }

                if (itemIndex.HasValue)
                {
                    value = $"{subProp} {itemIndex.Value + 1}";
                    return true;
                }
            }
        }

        if (modelValues.TryGetValue(token, out string? modelVal))
        {
            value = modelVal;
            return true;
        }

        value = string.Empty;
        return false;
    }

    public string? GetValue(string stateName) =>
        values.TryGetValue(stateName, out string? value) ? value : null;

    public void SetValue(string stateName, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateName);
        values[stateName] = value ?? string.Empty;
    }

    public bool EvaluateCondition(StateCondition? condition, string? elementPath = null)
    {
        if (condition is null)
        {
            return true;
        }

        string actual;
        if (string.Equals(condition.StateName, HoverStateName, StringComparison.OrdinalIgnoreCase))
        {
            bool isHovered = WidgetPointer?.Hovered ?? elementPath is not null &&
                             string.Equals(HoveredElementPath, elementPath, StringComparison.Ordinal);
            actual = isHovered ? "true" : "false";
        }
        else if (string.Equals(condition.StateName, PressedStateName, StringComparison.OrdinalIgnoreCase))
        {
            bool isPressed = WidgetPointer?.Pressed ?? elementPath is not null &&
                             string.Equals(PressedElementPath, elementPath, StringComparison.Ordinal);
            actual = isPressed ? "true" : "false";
        }
        else if (condition.StateName.StartsWith(ModelStatePrefix, StringComparison.OrdinalIgnoreCase))
        {
            string propName = condition.StateName[ModelStatePrefix.Length..];
            actual = modelValues.TryGetValue(propName, out string? modelVal) ? modelVal : string.Empty;
        }
        else
        {
            actual = values.TryGetValue(condition.StateName, out string? val) ? val : string.Empty;
        }

        bool matches = string.Equals(actual, condition.ExpectedValue, StringComparison.OrdinalIgnoreCase);
        return condition.Negate ? !matches : matches;
    }

    public bool IsNodeVisible(SceneNode node, string? elementPath = null) =>
        EvaluateCondition(node.VisibleWhen, elementPath);

    public bool IsOverlayVisible(SceneOverlay overlay) => EvaluateCondition(overlay.VisibleWhen);

    public SceneNode ResolveNode(
        SceneNode node,
        string? elementPath = null,
        string? itemVariableName = null,
        IReadOnlyDictionary<string, string>? itemValues = null,
        int? itemIndex = null)
    {
        BackgroundSpec? background = node.Background;
        BorderSpec? border = node.Border;
        TextSpec? text = node.Text;
        PaintedSpec? painted = node.Painted;

        foreach (NodeStateOverride ov in node.Overrides)
        {
            if (!EvaluateCondition(ov.When, elementPath))
            {
                continue;
            }

            if (ov.Background is not null)
            {
                background = ov.Background;
            }

            if (ov.Border is not null)
            {
                border = ov.Border;
            }

            if (ov.Text is not null)
            {
                text = ov.Text;
            }

            // A piece takes the place of the element's own.
            if (ov.Painted is not null && node.Painted is not null)
            {
                painted = ov.Painted;
            }
        }

        if (!string.IsNullOrWhiteSpace(node.TextBindingProperty))
        {
            TextSpec baseText = text ?? new TextSpec(string.Empty, Color: new DrawColorSpec(0.93f, 0.95f, 0.99f));
            string resolved = ResolveBoundText(node.TextBindingProperty, baseText.Content, itemVariableName, itemValues, itemIndex);
            text = baseText with { Content = resolved };
        }

        if (ReferenceEquals(background, node.Background) &&
            ReferenceEquals(border, node.Border) &&
            ReferenceEquals(painted, node.Painted) &&
            ReferenceEquals(text, node.Text))
        {
            return node;
        }

        return node with
        {
            Background = background,
            Border = border,
            Painted = painted,
            Text = text
        };
    }

    public bool Activate(SceneDocument document, string? action)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (string.IsNullOrWhiteSpace(action))
        {
            return false;
        }

        SyncWithDocument(document);
        bool changed = false;
        foreach (InteractionRule rule in document.Rules)
        {
            if (!string.Equals(rule.TriggerAction, action, StringComparison.Ordinal))
            {
                continue;
            }

            SceneStateVariable? state = document.States.FirstOrDefault(s =>
                string.Equals(s.Name, rule.TargetStateName, StringComparison.Ordinal));
            if (state is null)
            {
                continue;
            }

            string current = values.TryGetValue(state.Name, out string? existing)
                ? existing
                : NormalizeValue(state, state.InitialValue);
            string next = ApplyMutation(state, current, rule);
            if (!string.Equals(current, next, StringComparison.Ordinal))
            {
                values[state.Name] = next;
                changed = true;
            }
        }

        return changed;
    }

    private static string ApplyMutation(SceneStateVariable state, string current, InteractionRule rule)
    {
        switch (rule.Mutation)
        {
            case StateMutationKind.Toggle:
                if (state.Kind == StateValueKind.Bool)
                {
                    bool parsed = string.Equals(current, "true", StringComparison.OrdinalIgnoreCase);
                    return parsed ? "false" : "true";
                }
                return CycleValue(state, current);

            case StateMutationKind.Set:
                return NormalizeValue(state, rule.Value ?? state.InitialValue);

            case StateMutationKind.Cycle:
                return CycleValue(state, current);

            default:
                return current;
        }
    }

    private static string CycleValue(SceneStateVariable state, string current)
    {
        IReadOnlyList<string> allowed = state.AllowedValues.Count > 0
            ? state.AllowedValues
            : (state.Kind == StateValueKind.Bool ? ["false", "true"] : [state.InitialValue]);

        int index = -1;
        for (int i = 0; i < allowed.Count; i++)
        {
            if (string.Equals(allowed[i], current, StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        return allowed[(index + 1) % allowed.Count];
    }

    private static string NormalizeValue(SceneStateVariable state, string? value)
    {
        if (state.Kind == StateValueKind.Bool)
        {
            return string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) ? "true" : "false";
        }

        if (!string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        return state.AllowedValues.Count > 0 ? state.AllowedValues[0] : string.Empty;
    }
}
