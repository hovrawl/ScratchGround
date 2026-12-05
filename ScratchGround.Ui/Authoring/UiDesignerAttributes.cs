namespace ScratchGround;

/// <summary>
/// Optional attribute marking a scene class or describe method for visual tooling (such as ScratchGround.Designer),
/// declaring its primary domain model type and optional <c>.sgscene.json</c> design source path.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = false)]
public sealed class UiSceneAttribute(string? name = null) : Attribute
{
    public string? Name { get; } = name;
    public Type? Model { get; init; }
    public string? Source { get; init; }
    public string? Description { get; init; }
}

/// <summary>
/// Optional attribute marking a <see cref="WindowsUiWindow"/>, view class, or describe method
/// as an editable view for visual tooling without requiring a separate Scene class.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = false)]
public sealed class UiViewAttribute(string? name = null) : Attribute
{
    public string? Name { get; } = name;
    public Type? Model { get; init; }
    public string? Source { get; init; }
    public string? Description { get; init; }
}

/// <summary>
/// Optional attribute marking a domain model type, or a model field/property on a window or view,
/// so visual tooling lists and binds it automatically.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Field | AttributeTargets.Property, Inherited = false)]
public sealed class UiModelAttribute(string? name = null) : Attribute
{
    public string? Name { get; } = name;
    public string? Description { get; init; }
}

/// <summary>
/// Optional attribute marking an action constant, <see cref="UiAction"/> field, or handler method
/// so visual tooling can list and bind application commands without magic strings.
/// </summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method, Inherited = false)]
public sealed class UiActionAttribute(string? name = null) : Attribute
{
    public UiActionAttribute(Type payloadType, string? name = null)
        : this(name)
    {
        PayloadType = payloadType;
    }

    public string? Name { get; } = name;
    public Type? PayloadType { get; init; }
    public string? Category { get; init; }
    public string? Description { get; init; }
}

/// <summary>
/// Optional attribute marking a custom <see cref="IElementPaintAspect"/> shape or aspect renderer
/// so visual tooling can discover and attach it in the Shape Studio and scene inspector.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class UiShapeAttribute(string? name = null) : Attribute
{
    public string? Name { get; } = name;
    public string? Category { get; init; }
    public string? Description { get; init; }
}

/// <summary>
/// Optional attribute marking a reusable animation type, curve factory method, or property
/// for discovery by visual tooling.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
public sealed class UiAnimationAttribute(string? name = null) : Attribute
{
    public string? Name { get; } = name;
    public string? Category { get; init; }
    public string? Description { get; init; }
}
