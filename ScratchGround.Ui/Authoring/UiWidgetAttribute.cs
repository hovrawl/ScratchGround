namespace ScratchGround;

/// <summary>
/// Marks a reusable <see cref="UiBuilder"/> helper method so visual tooling (such as ScratchGround.Designer)
/// can discover it in a toolbox and emit calls to it in generated scenes.
/// </summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class UiWidgetAttribute(string? name = null) : Attribute
{
    public string? Name { get; } = name;
    public string? Category { get; init; }
    public string? Description { get; init; }
}
