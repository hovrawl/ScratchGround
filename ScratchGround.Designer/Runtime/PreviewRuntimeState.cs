using ScratchGround.Designer.Model;

namespace ScratchGround.Designer.Runtime;

public sealed class PreviewRuntimeState
{
    public const string HoverStateName = "$hover";
    public const string PressedStateName = "$pressed";

    private readonly Dictionary<string, string> values = new(StringComparer.Ordinal);

    public string? HoveredElementPath { get; set; }

    public string? PressedElementPath { get; set; }

    public PreviewRuntimeState(SceneDocument? document = null)
    {
        if (document is not null)
        {
            ResetToInitial(document);
        }
    }

    public IReadOnlyDictionary<string, string> Values => values;

    public void ResetToInitial(SceneDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        values.Clear();
        HoveredElementPath = null;
        PressedElementPath = null;
        foreach (SceneStateVariable state in document.States)
        {
            values[state.Name] = NormalizeValue(state, state.InitialValue);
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
            bool isHovered = elementPath is not null &&
                             string.Equals(HoveredElementPath, elementPath, StringComparison.Ordinal);
            actual = isHovered ? "true" : "false";
        }
        else if (string.Equals(condition.StateName, PressedStateName, StringComparison.OrdinalIgnoreCase))
        {
            bool isPressed = elementPath is not null &&
                             string.Equals(PressedElementPath, elementPath, StringComparison.Ordinal);
            actual = isPressed ? "true" : "false";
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

    public SceneNode ResolveNode(SceneNode node, string? elementPath = null)
    {
        if (node.Overrides.Count == 0)
        {
            return node;
        }

        BackgroundSpec? background = node.Background;
        BorderSpec? border = node.Border;
        TextSpec? text = node.Text;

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
        }

        return node with
        {
            Background = background,
            Border = border,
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
