namespace ScratchGround.Designer.Model;

/// <summary>The looks an element has while the pointer is over it or pressing it, kept among its
/// <see cref="SceneNode.Overrides"/> under two built-in states.</summary>
internal static class PointerLooks
{
    /// <summary>The state an element is in while a mouse or pen is over it.</summary>
    internal const string Hover = "$hover";

    /// <summary>The state an element is in while it is held down.</summary>
    internal const string Pressed = "$pressed";

    /// <summary>Each state, with the parameter that tells a widget about it.</summary>
    internal static readonly IReadOnlyList<(string State, string Parameter)> All = [(Hover, "hovered"), (Pressed, "pressed")];

    /// <summary>Whether a state's name is one of the two.</summary>
    internal static bool IsState(string? name) =>
        string.Equals(name, Hover, StringComparison.OrdinalIgnoreCase) || string.Equals(name, Pressed, StringComparison.OrdinalIgnoreCase);

    /// <summary>What it means to be in a state.</summary>
    internal static StateCondition When(string state) => new(state, "true");

    /// <summary>An element's look in a state, or null.</summary>
    internal static NodeStateOverride? Of(SceneNode node, string state) => node.Overrides.LastOrDefault(look => Is(look, state));

    /// <summary>Whether an element itself changes with the pointer: its look, whether it shows, or what its widget is
    /// told.</summary>
    /// <param name="node">The element.</param>
    /// <param name="state">One of the states, or null for either.</param>
    internal static bool Uses(SceneNode node, string? state = null)
    {
        bool Asks(string? name) => IsState(name) && (state is null || string.Equals(name, state, StringComparison.OrdinalIgnoreCase));
        return Asks(node.VisibleWhen?.StateName) || node.Overrides.Any(look => Asks(look.When.StateName)) ||
            node.Widget?.Arguments?.Values.Any(Asks) == true;
    }

    /// <summary>Whether an element or anything in it changes with the pointer.</summary>
    internal static bool UsedIn(SceneNode node, string? state = null) => Uses(node, state) || node.Children.Any(child => UsedIn(child, state));

    /// <summary>Whether anything in a scene changes with the pointer.</summary>
    internal static bool UsedIn(SceneDocument document, string? state = null) =>
        document.RootNodes.Any(node => UsedIn(node, state)) || document.Overlays.Any(overlay => UsedIn(overlay.Root, state));

    /// <summary>The element with another look in a state, or none.</summary>
    /// <param name="node">The element.</param>
    /// <param name="state">One of the states.</param>
    /// <param name="look">The look; null takes it off.</param>
    internal static SceneNode With(SceneNode node, string state, NodeStateOverride? look)
    {
        List<NodeStateOverride> looks = [.. node.Overrides.Where(other => !Is(other, state))];
        if (look is not null)
        {
            // The last one that applies shows, and what is pressed is hovered too.
            int at = state == Hover ? looks.FindIndex(other => Is(other, Pressed)) : -1;
            looks.Insert(at < 0 ? looks.Count : at, look with { When = When(state) });
        }

        return node with { Overrides = looks };
    }

    private static bool Is(NodeStateOverride look, string state) => !look.When.Negate &&
        string.Equals(look.When.StateName, state, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(look.When.ExpectedValue, "true", StringComparison.OrdinalIgnoreCase);
}
