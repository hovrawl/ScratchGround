namespace ScratchGround;

/// <summary>
/// Optional attribute marking a scene class for visual tooling (such as ScratchGround.Designer),
/// declaring its primary domain model type and optional <c>.sgscene.json</c> design source path.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class UiSceneAttribute(string? name = null) : Attribute
{
    public string? Name { get; } = name;
    public Type? Model { get; init; }
    public string? Source { get; init; }
    public string? Description { get; init; }
}

/// <summary>
/// Optional attribute marking a domain model or view-model type so visual tooling
/// lists it in the model picker even before any scene references it.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class UiModelAttribute(string? name = null) : Attribute
{
    public string? Name { get; } = name;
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
