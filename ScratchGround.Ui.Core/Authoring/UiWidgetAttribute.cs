namespace ScratchGround;

/// <summary>
/// Marks a reusable <see cref="UiBuilder"/> helper method so visual tooling (such as ScratchGround.Designer)
/// can discover it in a toolbox and emit calls to it in generated scenes.
/// </summary>
/// <remarks>
/// Only tooling reads this attribute; it has no effect at runtime. Tooling works best when the method takes the
/// <see cref="UiBuilder"/> and an element id as parameters.
/// </remarks>
/// <param name="name">The name shown in the toolbox; null uses the method name.</param>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class UiWidgetAttribute(string? name = null) : Attribute
{
    /// <summary>The name shown in the toolbox; null uses the method name.</summary>
    public string? Name { get; } = name;

    /// <summary>The toolbox group the widget is listed under.</summary>
    public string? Category { get; init; }

    /// <summary>A short description shown in the toolbox.</summary>
    public string? Description { get; init; }
}
