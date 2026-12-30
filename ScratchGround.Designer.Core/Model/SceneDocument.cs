using System.Text.Json.Serialization;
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
    public static SizeSpec Percent(float fraction) => new(ElementSizeMode.Percent, Fraction(fraction));

    /// <summary>The smallest size for Fit, Grow and Percent; 0 sets none. Left out of the scene file when 0.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Min { get; init; }

    /// <summary>The largest size for Fit, Grow and Percent; 0 sets none. Left out of the scene file when 0.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Max { get; init; }

    /// <summary>Lets a Fit or Grow size go below its content. Left out of the scene file when off.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Shrink { get; init; }

    public bool HasLimits => Min > 0 || Max > 0 || Shrink;

    // The preview never throws on a value typed in the inspector: limits are kept in range here.
    public ElementSize ToElementSize()
    {
        float min = float.IsFinite(Min) ? Math.Max(0f, Min) : 0f;
        float max = float.IsFinite(Max) ? Math.Max(0f, Max) : 0f;
        if (max > 0 && max < min)
        {
            max = min;
        }

        return Mode switch
        {
            ElementSizeMode.Fixed => ElementSize.Fixed(float.IsFinite(Value) ? Math.Max(0f, Value) : 0f),
            ElementSizeMode.Grow => ElementSize.Grow with { Min = min, Max = max, Shrink = Shrink },
            ElementSizeMode.Percent => ElementSize.Percent(Fraction(Value)) with { Min = min, Max = max },
            _ => ElementSize.Fit with { Min = min, Max = max, Shrink = Shrink }
        };
    }

    private static float Fraction(float value) => float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 0f;
}

/// <summary>Padding with its own value for each side.</summary>
public readonly record struct PaddingSpec(float Left = 0f, float Top = 0f, float Right = 0f, float Bottom = 0f)
{
    public ElementPadding ToElementPadding() =>
        new(Math.Max(0f, Left), Math.Max(0f, Top), Math.Max(0f, Right), Math.Max(0f, Bottom));
}

public sealed record LayoutSpec
{
    public ElementDirection Direction { get; init; } = ElementDirection.Column;
    public SizeSpec Width { get; init; } = SizeSpec.Fit;
    public SizeSpec Height { get; init; } = SizeSpec.Fit;
    public float Padding { get; init; }
    public float Gap { get; init; }

    /// <summary>Padding per side; null uses <see cref="Padding"/> all round.</summary>
    public PaddingSpec? Sides { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ElementAlign AlignX { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ElementAlign AlignY { get; init; }

    /// <summary>Width divided by height to keep; 0 keeps none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float AspectRatio { get; init; }

    public ElementLayout ToElementLayout() => new(
        Direction,
        Math.Max(0f, Padding),
        Math.Max(0f, Gap))
    {
        Width = Width.ToElementSize(),
        Height = Height.ToElementSize(),
        Sides = Sides?.ToElementPadding(),
        AlignX = Enum.IsDefined(AlignX) ? AlignX : ElementAlign.Start,
        AlignY = Enum.IsDefined(AlignY) ? AlignY : ElementAlign.Start,
        AspectRatio = float.IsFinite(AspectRatio) ? Math.Max(0f, AspectRatio) : 0f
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

public sealed record ActionArgumentSpec(string Name, string TypeName = "string");

public sealed record ActionDefinitionSpec(
    string Name,
    string ActionKey,
    IReadOnlyList<ActionArgumentSpec>? Arguments = null,
    string? DeclaringType = null,
    string? Namespace = null,
    string? Category = null)
{
    public IReadOnlyList<ActionArgumentSpec> EffectiveArguments => Arguments ?? Array.Empty<ActionArgumentSpec>();
    public string PayloadRecordName => $"{Name}Args";
}

public enum ViewTargetKind
{
    Scene,
    Window
}

public sealed record InteractionSpec(
    string Action,
    float Radius = 0f,
    IReadOnlyDictionary<string, string>? ArgumentBindings = null)
{
    public ElementInteraction? ToElementInteraction() =>
        string.IsNullOrWhiteSpace(Action)
            ? null
            : new ElementInteraction(Action.Trim(), Math.Max(0f, Radius));
}

public sealed record EditableTextSpec(
    string Placeholder = "Enter text...",
    string InitialValue = "",
    string FontFamily = "Segoe UI",
    float FontSize = 13f,
    int FontWeight = 400,
    DrawColorSpec? TextColor = null,
    DrawColorSpec? CaretColor = null,
    DrawColorSpec? SelectionColor = null,
    bool Multiline = false)
{
    public DrawColorSpec EffectiveTextColor => TextColor ?? new DrawColorSpec(0.93f, 0.95f, 0.99f);
    public DrawColorSpec EffectiveCaretColor => CaretColor ?? new DrawColorSpec(0.36f, 0.68f, 1.00f);
    public DrawColorSpec EffectiveSelectionColor => SelectionColor ?? new DrawColorSpec(0.22f, 0.44f, 0.78f, 0.45f);
}

public sealed record ImageSpec(
    string? SourcePath = null,
    float Radius = 6f,
    string PlaceholderLabel = "Image");

public sealed record WidgetInvocationSpec(
    string DeclaringType,
    string MethodName,
    string? Namespace = null,
    string DisplayName = "",
    bool AcceptsUiBuilder = true,
    bool AcceptsId = true,
    IReadOnlyDictionary<string, string>? Arguments = null,
    IReadOnlyDictionary<string, string>? MockValues = null);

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
    TextSpec? Text = null,
    PaintedSpec? Painted = null);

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

public sealed record KeyframePointSpec(
    float Progress,
    float Value,
    EasingKind Easing = EasingKind.OutCubic);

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
    float FromScaleY = 1f,
    IReadOnlyList<KeyframePointSpec>? Keyframes = null);

public sealed record SurfaceAnimationSpec(
    string Id,
    double DurationSeconds = 0.28,
    EasingKind Easing = EasingKind.OutCubic,
    float FromOffsetX = 0f,
    float FromOffsetY = 18f,
    float FromScaleX = 0.94f,
    float FromScaleY = 0.94f,
    float FromOpacity = 0f,
    float ToOffsetX = 0f,
    float ToOffsetY = 0f,
    float ToScaleX = 1f,
    float ToScaleY = 1f,
    float ToOpacity = 1f);

public sealed record CustomAnimationAttachmentSpec(
    string Id,
    string TargetPath,
    string DeclaringType,
    string MemberName,
    string? Namespace = null,
    string Kind = "Custom",
    string DisplayName = "",
    StateCondition? ActiveWhen = null,
    double DurationSeconds = 0.28,
    float FromX = 0f,
    float FromY = 12f,
    float ToX = 0f,
    float ToY = 0f);

public sealed record SceneModelBindingSpec(
    string ModelTypeName,
    string? ModelNamespace = null,
    string PropertyName = "Model",
    IReadOnlyDictionary<string, string>? SampleValues = null);

public sealed record RepeaterBindingSpec(
    string CollectionProperty,
    string ItemVariableName = "item",
    int PreviewCount = 3,
    IReadOnlyList<IReadOnlyDictionary<string, string>>? SampleItems = null);

public sealed record ProjectShapeAttachmentSpec(
    string TypeName,
    string? Namespace = null,
    string DisplayName = "");

/// <summary>One of a style's pieces, drawn behind an element (docs/style.md).</summary>
/// <param name="Style">The style's name, <c>game</c> for <c>game.sgstyle.json</c>; empty for any that has the piece.</param>
/// <param name="Piece">The piece's name.</param>
/// <param name="Code">The C# it was read from, when the Designer didn't write it, to write back as it was.</param>
public sealed record PaintedSpec(string Style, string Piece, string? Code = null);

/// <summary>Carries a scene's painted element to the preview, whose renderer looks its piece up.</summary>
internal sealed record PaintedSpecAspect(PaintedSpec Painted) : IElementPaintAspect;

public sealed record SceneNode
{
    public string? Id { get; init; }
    public LayoutSpec Layout { get; init; } = new();
    public BackgroundSpec? Background { get; init; }
    public BorderSpec? Border { get; init; }
    public PaintedSpec? Painted { get; init; }
    public TextSpec? Text { get; init; }
    public string? TextBindingProperty { get; init; }
    public RepeaterBindingSpec? Repeat { get; init; }
    public EditableTextSpec? EditableText { get; init; }
    public ImageSpec? Image { get; init; }
    public string? ShapeId { get; init; }
    public ProjectShapeAttachmentSpec? ProjectShape { get; init; }
    public WidgetInvocationSpec? Widget { get; init; }
    public InteractionSpec? Interaction { get; init; }
    public StateCondition? VisibleWhen { get; init; }
    public IReadOnlyList<NodeStateOverride> Overrides { get; init; } = Array.Empty<NodeStateOverride>();
    public IReadOnlyList<SceneNode> Children { get; init; } = Array.Empty<SceneNode>();

    public ElementOptions ToElementOptions() => new()
    {
        Layout = Layout.ToElementLayout(),
        Background = Background?.ToElementBackground(),
        Border = Border?.ToElementBorder(),
        Text = ResolveDisplayText(),
        Interaction = Interaction?.ToElementInteraction(),
        PaintAspects = Painted is null ? [] : [new PaintedSpecAspect(Painted)]
    };

    private ElementText? ResolveDisplayText()
    {
        if (Text is not null)
        {
            return Text.ToElementText();
        }

        if (EditableText is not null)
        {
            bool hasValue = !string.IsNullOrEmpty(EditableText.InitialValue);
            string display = hasValue ? EditableText.InitialValue : EditableText.Placeholder;
            DrawColorSpec color = hasValue
                ? EditableText.EffectiveTextColor
                : new DrawColorSpec(0.56f, 0.63f, 0.75f);
            string family = string.IsNullOrWhiteSpace(EditableText.FontFamily) ? "Segoe UI" : EditableText.FontFamily;
            float size = float.IsFinite(EditableText.FontSize) && EditableText.FontSize > 0 ? EditableText.FontSize : 13f;
            int weight = Math.Clamp(EditableText.FontWeight, 100, 900);
            return new ElementText(display, new TextStyle(family, size, weight), color.ToDrawColor(), EditableText.Multiline);
        }

        return null;
    }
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
    public IReadOnlyList<SurfaceAnimationSpec> SurfaceAnimations { get; init; } = Array.Empty<SurfaceAnimationSpec>();
    public IReadOnlyList<CustomAnimationAttachmentSpec> CustomAnimations { get; init; } = Array.Empty<CustomAnimationAttachmentSpec>();
    public IReadOnlyList<CustomShapeSpec> Shapes { get; init; } = Array.Empty<CustomShapeSpec>();
    public SceneModelBindingSpec? ModelBinding { get; init; }
    public ViewTargetKind TargetKind { get; init; } = ViewTargetKind.Scene;
    public IReadOnlyList<ActionDefinitionSpec> Actions { get; init; } = Array.Empty<ActionDefinitionSpec>();
}
