namespace ScratchGround;

/// <summary>
/// A named route through parent-local element IDs. Every ancestor must have a named ID;
/// anonymous layout nodes can still be targeted with the path exposed by an arranged frame.
/// </summary>
/// <remarks>
/// Use an address to find an element in a frame with <see cref="ElementFrame.FindElement(ElementAddress)"/>, for
/// example to read its bounds. The ids are the ones passed to <see cref="UiBuilder.OpenElement"/>, from the root
/// element down. Addresses compare by their ids (ordinal, case-sensitive).
/// </remarks>
/// <example>
/// <code>
/// ElementAddress list = ElementAddress.Root("panel").Child("results");
/// DrawRect? bounds = frame.FindElement(list)?.Bounds;
/// </code>
/// </example>
public sealed class ElementAddress : IEquatable<ElementAddress>
{
    private readonly string[] segments;

    private ElementAddress(string[] segments)
    {
        this.segments = segments;
    }

    /// <summary>Starts an address at a named element in the root description.</summary>
    /// <param name="id">The root element's id.</param>
    /// <returns>The address of that root element.</returns>
    /// <exception cref="ArgumentException"><paramref name="id"/> is null, empty or white space.</exception>
    public static ElementAddress Root(string id)
    {
        ValidateId(id, nameof(id));
        return new([id]);
    }

    /// <summary>Returns a new address for a named child of this element.</summary>
    /// <param name="id">The child's id.</param>
    /// <returns>The child's address; this address is not changed.</returns>
    /// <exception cref="ArgumentException"><paramref name="id"/> is null, empty or white space.</exception>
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

    /// <summary>Whether another address names the same ids in the same order (ordinal comparison).</summary>
    /// <param name="other">The address to compare with.</param>
    /// <returns>True when both addresses have the same ids.</returns>
    public bool Equals(ElementAddress? other) =>
        other is not null && segments.SequenceEqual(other.segments, StringComparer.Ordinal);

    /// <summary>Whether an object is an <see cref="ElementAddress"/> with the same ids.</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns>True when <paramref name="obj"/> is an equal address.</returns>
    public override bool Equals(object? obj) => obj is ElementAddress other && Equals(other);

    /// <summary>Returns a hash code consistent with <see cref="Equals(ElementAddress)"/>.</summary>
    /// <returns>The hash code.</returns>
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

    /// <summary>
    /// Reads a path built by <see cref="AppendElement"/> from the start and returns the path of its parent: null for
    /// a root element. Ids may contain '/', so the path is read segment by segment using each named id's length.
    /// </summary>
    public static bool TryGetParent(string path, out string? parentPath)
    {
        parentPath = null;
        int position = 0;
        int lastStart = -1;
        while (position < path.Length)
        {
            if (path[position] != '/' || position + 1 >= path.Length)
            {
                return false;
            }

            lastStart = position;
            char kind = path[position + 1];
            int cursor = position + 2;
            int digitsStart = cursor;
            while (cursor < path.Length && char.IsAsciiDigit(path[cursor]))
            {
                cursor++;
            }

            if (cursor == digitsStart)
            {
                return false;
            }

            if (kind == 'a')
            {
                position = cursor;
            }
            else if (kind == 'n' && cursor < path.Length && path[cursor] == ':' &&
                     int.TryParse(path.AsSpan(digitsStart, cursor - digitsStart), out int length) &&
                     cursor + 1 + length <= path.Length)
            {
                position = cursor + 1 + length;
            }
            else
            {
                return false;
            }
        }

        if (lastStart < 0)
        {
            return false;
        }

        parentPath = lastStart == 0 ? null : path[..lastStart];
        return true;
    }
}
