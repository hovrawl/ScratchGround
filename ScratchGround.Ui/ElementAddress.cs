namespace ScratchGround;

/// <summary>
/// A named route through parent-local element IDs. Every ancestor must have a named ID;
/// anonymous layout nodes can still be targeted with the path exposed by an arranged frame.
/// </summary>
public sealed class ElementAddress : IEquatable<ElementAddress>
{
    private readonly string[] segments;

    private ElementAddress(string[] segments)
    {
        this.segments = segments;
    }

    /// <summary>Starts an address at a named element in the root description.</summary>
    public static ElementAddress Root(string id)
    {
        ValidateId(id, nameof(id));
        return new([id]);
    }

    /// <summary>Returns a new address for a named child of this element.</summary>
    public ElementAddress Child(string id)
    {
        ValidateId(id, nameof(id));
        string[] childSegments = new string[segments.Length + 1];
        Array.Copy(segments, childSegments, segments.Length);
        childSegments[^1] = id;
        return new(childSegments);
    }

    internal string ToElementPath()
    {
        string path = string.Empty;
        foreach (string segment in segments)
        {
            path = ElementPath.AppendNamed(path, segment);
        }

        return path;
    }

    public bool Equals(ElementAddress? other) =>
        other is not null && segments.SequenceEqual(other.segments, StringComparer.Ordinal);

    public override bool Equals(object? obj) => obj is ElementAddress other && Equals(other);

    public override int GetHashCode()
    {
        HashCode hash = new();
        foreach (string segment in segments)
        {
            hash.Add(segment, StringComparer.Ordinal);
        }

        return hash.ToHashCode();
    }

    private static void ValidateId(string id, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("Element address segments must be non-empty named IDs.", parameterName);
        }
    }
}

internal static class ElementPath
{
    public static string AppendElement(string parentPath, string? id, int index) =>
        id is null ? AppendAnonymous(parentPath, index) : AppendNamed(parentPath, id);

    public static string AppendNamed(string parentPath, string id) => $"{parentPath}/n{id.Length}:{id}";

    private static string AppendAnonymous(string parentPath, int index) => $"{parentPath}/a{index}";
}
