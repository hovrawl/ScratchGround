using ScratchGround;

namespace ScratchGround.Designer.Model;

public readonly record struct DrawColorSpec(float R, float G, float B, float A = 1f)
{
    public DrawColor ToDrawColor() => new(
        Math.Clamp(R, 0f, 1f),
        Math.Clamp(G, 0f, 1f),
        Math.Clamp(B, 0f, 1f),
        Math.Clamp(A, 0f, 1f));

    public static DrawColorSpec FromDrawColor(DrawColor color) => new(color.R, color.G, color.B, color.A);
}

public readonly record struct SizeSpec(ElementSizeMode Mode, float Value = 0f)
{
    public static SizeSpec Fit => new(ElementSizeMode.Fit);
    public static SizeSpec Grow => new(ElementSizeMode.Grow);
    public static SizeSpec Fixed(float value) => new(ElementSizeMode.Fixed, Math.Max(0f, value));

    public ElementSize ToElementSize() => Mode switch
    {
        ElementSizeMode.Fixed => ElementSize.Fixed(Math.Max(0f, Value)),
        ElementSizeMode.Grow => ElementSize.Grow,
        _ => ElementSize.Fit
    };
}

public sealed record LayoutSpec
{
    public ElementDirection Direction { get; init; } = ElementDirection.Column;
    public SizeSpec Width { get; init; } = SizeSpec.Fit;
    public SizeSpec Height { get; init; } = SizeSpec.Fit;
    public float Padding { get; init; }
    public float Gap { get; init; }

    public ElementLayout ToElementLayout() => new(
        Direction,
        Math.Max(0f, Padding),
        Math.Max(0f, Gap))
    {
        Width = Width.ToElementSize(),
        Height = Height.ToElementSize()
    };
}

public sealed record BackgroundSpec(DrawColorSpec Color, float Radius = 0f)
{
    public ElementBackground ToElementBackground() => new(Color.ToDrawColor(), Math.Max(0f, Radius));
}

public sealed record BorderSpec(DrawColorSpec Color, float Width = 1f, float Radius = 0f)
{
    public ElementBorder ToElementBorder() => new(Color.ToDrawColor(), Math.Max(0f, Width), Math.Max(0f, Radius));
}

public sealed record TextSpec(
    string Content,
    string FontFamily = "Segoe UI",
    float FontSize = 14f,
    int FontWeight = 400,
    DrawColorSpec Color = default,
    bool Wrap = false)
{
    public ElementText ToElementText()
    {
        string family = string.IsNullOrWhiteSpace(FontFamily) ? "Segoe UI" : FontFamily;
        float size = float.IsFinite(FontSize) && FontSize > 0 ? FontSize : 14f;
        int weight = Math.Clamp(FontWeight, 100, 900);
        return new ElementText(Content ?? string.Empty, new TextStyle(family, size, weight), Color.ToDrawColor(), Wrap);
    }
}

public sealed record InteractionSpec(string Action, float Radius = 0f)
{
    public ElementInteraction? ToElementInteraction() =>
        string.IsNullOrWhiteSpace(Action)
            ? null
            : new ElementInteraction(Action.Trim(), Math.Max(0f, Radius));
}

public enum StateValueKind
{
    Bool,
    Enum
}

public enum StateMutationKind
{
    Toggle,
    Set,
    Cycle
}

public enum OverlayEdge
{
    BottomLeft,
    BottomRight,
    TopLeft,
    Center,
    Fixed
}

public sealed record SceneStateVariable(
    string Name,
    StateValueKind Kind,
    string InitialValue,
    IReadOnlyList<string> AllowedValues);

public sealed record StateCondition(
    string StateName,
    string ExpectedValue,
    bool Negate = false);

public sealed record NodeStateOverride(
    StateCondition When,
    BackgroundSpec? Background = null,
    BorderSpec? Border = null,
    TextSpec? Text = null);

public sealed record OverlayAnchor(
    string? TargetNodeId,
    OverlayEdge Edge = OverlayEdge.BottomLeft,
    float OffsetX = 0f,
    float OffsetY = 4f);

public sealed record SceneOverlay(
    string Id,
    OverlayAnchor Anchor,
    StateCondition? VisibleWhen,
    SceneNode Root);

public sealed record InteractionRule(
    string TriggerAction,
    string TargetStateName,
    StateMutationKind Mutation,
    string? Value = null);

public enum AnimationKind
{
    Translate,
    MapBounds
}

public enum EasingKind
{
    Linear,
    OutCubic,
    InCubic,
    OutBack,
    OutBounce
}

public sealed record AnimationTrackSpec(
    string Id,
    string TargetPath,
    AnimationKind Kind,
    StateCondition? ActiveWhen,
    double DurationSeconds,
    EasingKind Easing,
    float FromX,
    float FromY,
    float ToX,
    float ToY,
    float FromScaleX = 1f,
    float FromScaleY = 1f);

public sealed record SceneNode
{
    public string? Id { get; init; }
    public LayoutSpec Layout { get; init; } = new();
    public BackgroundSpec? Background { get; init; }
    public BorderSpec? Border { get; init; }
    public TextSpec? Text { get; init; }
    public InteractionSpec? Interaction { get; init; }
    public StateCondition? VisibleWhen { get; init; }
    public IReadOnlyList<NodeStateOverride> Overrides { get; init; } = Array.Empty<NodeStateOverride>();
    public IReadOnlyList<SceneNode> Children { get; init; } = Array.Empty<SceneNode>();

    public ElementOptions ToElementOptions() => new()
    {
        Layout = Layout.ToElementLayout(),
        Background = Background?.ToElementBackground(),
        Border = Border?.ToElementBorder(),
        Text = Text?.ToElementText(),
        Interaction = Interaction?.ToElementInteraction()
    };
}

public sealed record ArtboardSpec(float Width, float Height, DrawColorSpec BackgroundColor);

public sealed record SceneDocument
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public string Name { get; init; } = "UntitledScene";
    public ArtboardSpec Artboard { get; init; } = new(640, 420, new DrawColorSpec(0.08f, 0.10f, 0.15f));
    public IReadOnlyList<SceneNode> RootNodes { get; init; } = Array.Empty<SceneNode>();
    public IReadOnlyList<SceneOverlay> Overlays { get; init; } = Array.Empty<SceneOverlay>();
    public IReadOnlyList<SceneStateVariable> States { get; init; } = Array.Empty<SceneStateVariable>();
    public IReadOnlyList<InteractionRule> Rules { get; init; } = Array.Empty<InteractionRule>();
    public IReadOnlyList<AnimationTrackSpec> Animations { get; init; } = Array.Empty<AnimationTrackSpec>();
}
