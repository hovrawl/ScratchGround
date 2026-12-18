namespace ScratchGround;

/// <summary>
/// Optional attribute marking a scene class or describe method for visual tooling (such as ScratchGround.Designer),
/// declaring its primary domain model type and optional <c>.sgscene.json</c> design source path.
/// </summary>
/// <remarks>Only tooling reads this attribute; it has no effect at runtime.</remarks>
/// <param name="name">The name tooling shows; null uses the class name.</param>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = false)]
public sealed class UiSceneAttribute(string? name = null) : Attribute
{
    /// <summary>The name tooling shows; null uses the class name.</summary>
    public string? Name { get; } = name;

    /// <summary>The domain model type the scene binds to, if any.</summary>
    public Type? Model { get; init; }

    /// <summary>
    /// Path of the <c>.sgscene.json</c> design file, absolute or relative to the project folder (or to the source
    /// file). Null lets tooling find a design file named after the class.
    /// </summary>
    public string? Source { get; init; }

    /// <summary>A short description shown in tooling.</summary>
    public string? Description { get; init; }
}

/// <summary>
/// Optional attribute marking a <see cref="WindowsUiWindow"/>, view class, or describe method
/// as an editable view for visual tooling without requiring a separate Scene class.
/// </summary>
/// <remarks>Only tooling reads this attribute; it has no effect at runtime.</remarks>
/// <param name="name">The name tooling shows; null uses the class name.</param>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = false)]
public sealed class UiViewAttribute(string? name = null) : Attribute
{
    /// <summary>The name tooling shows; null uses the class name.</summary>
    public string? Name { get; } = name;

    /// <summary>The domain model type the view binds to, if any.</summary>
    public Type? Model { get; init; }

    /// <summary>
    /// Path of the <c>.sgscene.json</c> design file, absolute or relative to the project folder (or to the source
    /// file). Null lets tooling find a design file named after the class.
    /// </summary>
    public string? Source { get; init; }

    /// <summary>A short description shown in tooling.</summary>
    public string? Description { get; init; }
}

/// <summary>
/// Optional attribute marking a domain model type, or a model field/property on a window or view,
/// so visual tooling lists and binds it automatically.
/// </summary>
/// <remarks>Only tooling reads this attribute; it has no effect at runtime.</remarks>
/// <param name="name">The name tooling shows; null uses the type or member name.</param>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Field | AttributeTargets.Property, Inherited = false)]
public sealed class UiModelAttribute(string? name = null) : Attribute
{
    /// <summary>The name tooling shows; null uses the type or member name.</summary>
    public string? Name { get; } = name;

    /// <summary>A short description shown in tooling.</summary>
    public string? Description { get; init; }
}

/// <summary>
/// Optional attribute marking an action constant, <see cref="UiAction"/> field, or handler method
/// so visual tooling can list and bind application commands without magic strings.
/// </summary>
/// <remarks>Only tooling reads this attribute; it has no effect at runtime.</remarks>
/// <param name="name">The action name tooling shows; null uses the member name.</param>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method, Inherited = false)]
public sealed class UiActionAttribute(string? name = null) : Attribute
{
    /// <summary>Marks an action that carries a payload of the given type.</summary>
    /// <param name="payloadType">The type of the action's <see cref="UiAction.Payload"/>.</param>
    /// <param name="name">The action name tooling shows; null uses the member name.</param>
    public UiActionAttribute(Type payloadType, string? name = null)
        : this(name)
    {
        PayloadType = payloadType;
    }

    /// <summary>The action name tooling shows; null uses the member name.</summary>
    public string? Name { get; } = name;

    /// <summary>The type of the action's <see cref="UiAction.Payload"/>, or null when it has none.</summary>
    public Type? PayloadType { get; init; }

    /// <summary>A group name tooling uses to sort actions.</summary>
    public string? Category { get; init; }

    /// <summary>A short description shown in tooling.</summary>
    public string? Description { get; init; }
}

/// <summary>
/// Optional attribute marking a custom <see cref="IElementPaintAspect"/> shape or aspect renderer
/// so visual tooling can discover and attach it in the Shape Studio and scene inspector.
/// </summary>
/// <remarks>Only tooling reads this attribute; it has no effect at runtime.</remarks>
/// <param name="name">The name tooling shows; null uses the type name.</param>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class UiShapeAttribute(string? name = null) : Attribute
{
    /// <summary>The name tooling shows; null uses the type name.</summary>
    public string? Name { get; } = name;

    /// <summary>A group name tooling uses to sort entries.</summary>
    public string? Category { get; init; }

    /// <summary>A short description shown in tooling.</summary>
    public string? Description { get; init; }
}

/// <summary>
/// Optional attribute marking a reusable animation type, curve factory method, or property
/// for discovery by visual tooling.
/// </summary>
/// <remarks>Only tooling reads this attribute; it has no effect at runtime.</remarks>
/// <param name="name">The name tooling shows; null uses the type or member name.</param>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
public sealed class UiAnimationAttribute(string? name = null) : Attribute
{
    /// <summary>The name tooling shows; null uses the type or member name.</summary>
    public string? Name { get; } = name;

    /// <summary>A group name tooling uses to sort entries.</summary>
    public string? Category { get; init; }

    /// <summary>A short description shown in tooling.</summary>
    public string? Description { get; init; }
}
