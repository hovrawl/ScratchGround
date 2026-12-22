using System.Globalization;
using ScratchGround;

namespace ScratchGround.Designer.Model;

public enum NodeDropPosition
{
    Before,
    Inside,
    After
}

public sealed record MutationResult(
    bool Succeeded,
    SceneDocument Document,
    string? SelectedPath,
    string? Error = null)
{
    public static MutationResult Ok(SceneDocument document, string? selectedPath) =>
        new(true, document, selectedPath);

    public static MutationResult Fail(SceneDocument document, string? selectedPath, string error) =>
        new(false, document, selectedPath, error);
}

public static class SceneDocumentMutations
{
    public static SceneNode? FindNodeByPath(SceneDocument document, string? path)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        return FindRecursive(document.RootNodes, string.Empty, path);
    }

    public static string GetSegment(SceneNode node, int siblingIndex) =>
        string.IsNullOrWhiteSpace(node.Id) ? siblingIndex.ToString(CultureInfo.InvariantCulture) : node.Id.Trim();

    public static string CombinePath(string parentPath, string segment) =>
        string.IsNullOrEmpty(parentPath) ? segment : $"{parentPath}/{segment}";

    public static MutationResult AddChild(SceneDocument document, string? parentPath, SceneNode? template = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        SceneNode rawNode = template ?? CreateDefaultNode();

        if (string.IsNullOrWhiteSpace(parentPath))
        {
            string uniqueId = EnsureUniqueSiblingId(document.RootNodes, rawNode.Id ?? "node");
            SceneNode nodeToAdd = rawNode with { Id = uniqueId };
            List<SceneNode> updatedRoots = [.. document.RootNodes, nodeToAdd];
            return MutationResult.Ok(document with { RootNodes = updatedRoots }, uniqueId);
        }

        if (!TryLocateParentAndIndex(document.RootNodes, parentPath, out _))
        {
            return MutationResult.Fail(document, parentPath, $"Parent node '{parentPath}' was not found.");
        }

        string? addedPath = null;
        IReadOnlyList<SceneNode> updated = RewriteNodes(
            document.RootNodes,
            string.Empty,
            (node, currentPath) =>
            {
                if (!string.Equals(currentPath, parentPath, StringComparison.Ordinal))
                {
                    return node;
                }

                string uniqueId = EnsureUniqueSiblingId(node.Children, rawNode.Id ?? "node");
                SceneNode childToAdd = rawNode with { Id = uniqueId };
                addedPath = CombinePath(currentPath, uniqueId);
                return node with { Children = [.. node.Children, childToAdd] };
            });

        return addedPath is null
            ? MutationResult.Fail(document, parentPath, $"Could not add child under '{parentPath}'.")
            : MutationResult.Ok(document with { RootNodes = updated }, addedPath);
    }

    public static MutationResult AddSibling(SceneDocument document, string targetPath, SceneNode? template = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!TryLocateParentAndIndex(document.RootNodes, targetPath, out NodeLocation loc))
        {
            return MutationResult.Fail(document, targetPath, $"Node '{targetPath}' was not found.");
        }

        SceneNode rawNode = template ?? CreateDefaultNode();
        string uniqueId = EnsureUniqueSiblingId(loc.Siblings, rawNode.Id ?? "node");
        SceneNode siblingToAdd = rawNode with { Id = uniqueId };
        string newPath = CombinePath(loc.ParentPath, uniqueId);

        IReadOnlyList<SceneNode> updated = ReplaceSiblingList(
            document.RootNodes,
            loc.ParentPath,
            siblings =>
            {
                List<SceneNode> copy = [.. siblings];
                copy.Insert(loc.Index + 1, siblingToAdd);
                return copy;
            });

        return MutationResult.Ok(document with { RootNodes = updated }, newPath);
    }

    public static MutationResult DeleteNode(SceneDocument document, string targetPath)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!TryLocateParentAndIndex(document.RootNodes, targetPath, out NodeLocation loc))
        {
            return MutationResult.Fail(document, targetPath, $"Node '{targetPath}' was not found.");
        }

        IReadOnlyList<SceneNode> updated = ReplaceSiblingList(
            document.RootNodes,
            loc.ParentPath,
            siblings =>
            {
                List<SceneNode> copy = [.. siblings];
                copy.RemoveAt(loc.Index);
                return copy;
            });

        string? nextSelected = string.IsNullOrEmpty(loc.ParentPath)
            ? (updated.Count > 0 ? GetSegment(updated[Math.Min(loc.Index, updated.Count - 1)], Math.Min(loc.Index, updated.Count - 1)) : null)
            : loc.ParentPath;

        return MutationResult.Ok(document with { RootNodes = updated }, nextSelected);
    }

    public static MutationResult DuplicateSubtree(SceneDocument document, string targetPath)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!TryLocateParentAndIndex(document.RootNodes, targetPath, out NodeLocation loc))
        {
            return MutationResult.Fail(document, targetPath, $"Node '{targetPath}' was not found.");
        }

        SceneNode original = loc.Siblings[loc.Index];
        string baseId = string.IsNullOrWhiteSpace(original.Id) ? "node" : $"{original.Id.Trim()}-copy";
        string uniqueId = EnsureUniqueSiblingId(loc.Siblings, baseId);
        SceneNode copy = original with { Id = uniqueId };
        string newPath = CombinePath(loc.ParentPath, uniqueId);

        IReadOnlyList<SceneNode> updated = ReplaceSiblingList(
            document.RootNodes,
            loc.ParentPath,
            siblings =>
            {
                List<SceneNode> list = [.. siblings];
                list.Insert(loc.Index + 1, copy);
                return list;
            });

        return MutationResult.Ok(document with { RootNodes = updated }, newPath);
    }

    public static MutationResult MoveUp(SceneDocument document, string targetPath) =>
        MoveSibling(document, targetPath, -1);

    public static MutationResult MoveDown(SceneDocument document, string targetPath) =>
        MoveSibling(document, targetPath, +1);

    public static MutationResult Reparent(SceneDocument document, string sourcePath, string? newParentPath)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!TryLocateParentAndIndex(document.RootNodes, sourcePath, out NodeLocation sourceLoc))
        {
            return MutationResult.Fail(document, sourcePath, $"Source node '{sourcePath}' was not found.");
        }

        string targetParent = newParentPath ?? string.Empty;
        if (string.Equals(sourceLoc.ParentPath, targetParent, StringComparison.Ordinal))
        {
            return MutationResult.Ok(document, sourcePath);
        }

        if (!string.IsNullOrEmpty(targetParent) &&
            (string.Equals(targetParent, sourcePath, StringComparison.Ordinal) ||
             targetParent.StartsWith(sourcePath + "/", StringComparison.Ordinal)))
        {
            return MutationResult.Fail(document, sourcePath, "Cannot reparent a node into itself or its descendant.");
        }

        SceneNode movingNode = sourceLoc.Siblings[sourceLoc.Index];

        IReadOnlyList<SceneNode> targetSiblings;
        if (string.IsNullOrEmpty(targetParent))
        {
            targetSiblings = document.RootNodes;
        }
        else if (FindNodeByPath(document, targetParent) is { } parentNode)
        {
            targetSiblings = parentNode.Children;
        }
        else
        {
            return MutationResult.Fail(document, sourcePath, $"Target parent '{targetParent}' was not found.");
        }

        string? normalizedId = string.IsNullOrWhiteSpace(movingNode.Id) ? null : movingNode.Id.Trim();
        if (normalizedId is not null &&
            targetSiblings.Any(sibling => string.Equals(sibling.Id?.Trim(), normalizedId, StringComparison.Ordinal)))
        {
            return MutationResult.Fail(document, sourcePath,
                $"Duplicate sibling ID '{normalizedId}' under '{(string.IsNullOrEmpty(targetParent) ? "root" : targetParent)}'.");
        }

        // First remove from old parent, then append to new parent
        IReadOnlyList<SceneNode> withoutSource = ReplaceSiblingList(
            document.RootNodes,
            sourceLoc.ParentPath,
            siblings =>
            {
                List<SceneNode> list = [.. siblings];
                list.RemoveAt(sourceLoc.Index);
                return list;
            });

        string newPath;
        IReadOnlyList<SceneNode> withTarget;
        if (string.IsNullOrEmpty(targetParent))
        {
            List<SceneNode> roots = [.. withoutSource, movingNode];
            newPath = GetSegment(movingNode, roots.Count - 1);
            withTarget = roots;
        }
        else
        {
            string? resolved = null;
            withTarget = RewriteNodes(
                withoutSource,
                string.Empty,
                (node, currentPath) =>
                {
                    if (!string.Equals(currentPath, targetParent, StringComparison.Ordinal))
                    {
                        return node;
                    }

                    List<SceneNode> children = [.. node.Children, movingNode];
                    resolved = CombinePath(currentPath, GetSegment(movingNode, children.Count - 1));
                    return node with { Children = children };
                });
            newPath = resolved ?? sourcePath;
        }

        return MutationResult.Ok(document with { RootNodes = withTarget }, newPath);
    }

    public static MutationResult MoveNode(
        SceneDocument document,
        string sourcePath,
        string targetPath,
        NodeDropPosition position)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (string.Equals(sourcePath, targetPath, StringComparison.Ordinal))
        {
            return MutationResult.Ok(document, sourcePath);
        }

        if (!TryLocateParentAndIndex(document.RootNodes, sourcePath, out NodeLocation sourceLoc))
        {
            return MutationResult.Fail(document, sourcePath, $"Source node '{sourcePath}' was not found.");
        }

        if (!TryLocateParentAndIndex(document.RootNodes, targetPath, out NodeLocation targetLoc))
        {
            return MutationResult.Fail(document, sourcePath, $"Target node '{targetPath}' was not found.");
        }

        string destinationParent = position == NodeDropPosition.Inside ? targetPath : targetLoc.ParentPath;
        if (!string.IsNullOrEmpty(destinationParent) &&
            (string.Equals(destinationParent, sourcePath, StringComparison.Ordinal) ||
             destinationParent.StartsWith(sourcePath + "/", StringComparison.Ordinal)))
        {
            return MutationResult.Fail(document, sourcePath, "Cannot move a node into itself or its descendant.");
        }

        SceneNode movingNode = sourceLoc.Siblings[sourceLoc.Index];

        if (string.Equals(destinationParent, sourceLoc.ParentPath, StringComparison.Ordinal))
        {
            int adjustedTarget = targetLoc.Index > sourceLoc.Index ? targetLoc.Index - 1 : targetLoc.Index;
            int insertIndex = position == NodeDropPosition.Before ? adjustedTarget : adjustedTarget + 1;
            insertIndex = Math.Clamp(insertIndex, 0, sourceLoc.Siblings.Count - 1);
            if (insertIndex == sourceLoc.Index)
            {
                return MutationResult.Ok(document, sourcePath);
            }

            IReadOnlyList<SceneNode> reordered = ReplaceSiblingList(
                document.RootNodes,
                sourceLoc.ParentPath,
                siblings =>
                {
                    List<SceneNode> list = [.. siblings];
                    list.RemoveAt(sourceLoc.Index);
                    list.Insert(insertIndex, movingNode);
                    return list;
                });

            string reorderedPath = CombinePath(sourceLoc.ParentPath, GetSegment(movingNode, insertIndex));
            return MutationResult.Ok(document with { RootNodes = reordered }, reorderedPath);
        }

        IReadOnlyList<SceneNode> targetSiblings;
        if (string.IsNullOrEmpty(destinationParent))
        {
            targetSiblings = document.RootNodes;
        }
        else if (FindNodeByPath(document, destinationParent) is { } parentNode)
        {
            targetSiblings = parentNode.Children;
        }
        else
        {
            return MutationResult.Fail(document, sourcePath, $"Target parent '{destinationParent}' was not found.");
        }

        string? normalizedId = string.IsNullOrWhiteSpace(movingNode.Id) ? null : movingNode.Id.Trim();
        if (normalizedId is not null &&
            targetSiblings.Any(sibling => string.Equals(sibling.Id?.Trim(), normalizedId, StringComparison.Ordinal)))
        {
            return MutationResult.Fail(document, sourcePath,
                $"Duplicate sibling ID '{normalizedId}' under '{(string.IsNullOrEmpty(destinationParent) ? "root" : destinationParent)}'.");
        }

        IReadOnlyList<SceneNode> withoutSource = ReplaceSiblingList(
            document.RootNodes,
            sourceLoc.ParentPath,
            siblings =>
            {
                List<SceneNode> list = [.. siblings];
                list.RemoveAt(sourceLoc.Index);
                return list;
            });

        int insertedIndex = 0;
        IReadOnlyList<SceneNode> withTarget = ReplaceSiblingList(
            withoutSource,
            destinationParent,
            siblings =>
            {
                List<SceneNode> list = [.. siblings];
                insertedIndex = position switch
                {
                    NodeDropPosition.Inside => list.Count,
                    NodeDropPosition.Before => Math.Clamp(targetLoc.Index, 0, list.Count),
                    NodeDropPosition.After => Math.Clamp(targetLoc.Index + 1, 0, list.Count),
                    _ => list.Count
                };
                list.Insert(insertedIndex, movingNode);
                return list;
            });

        string newPath = CombinePath(destinationParent, GetSegment(movingNode, insertedIndex));
        return MutationResult.Ok(document with { RootNodes = withTarget }, newPath);
    }

    public static MutationResult UpdateNode(
        SceneDocument document,
        string targetPath,
        Func<SceneNode, SceneNode> transform)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(transform);

        if (!TryLocateParentAndIndex(document.RootNodes, targetPath, out NodeLocation loc))
        {
            return MutationResult.Fail(document, targetPath, $"Node '{targetPath}' was not found.");
        }

        SceneNode current = loc.Siblings[loc.Index];
        SceneNode updatedNode = transform(current);
        string? normalizedNewId = string.IsNullOrWhiteSpace(updatedNode.Id) ? null : updatedNode.Id.Trim();
        updatedNode = updatedNode with { Id = normalizedNewId };

        if (normalizedNewId is not null)
        {
            if (normalizedNewId.Contains('/', StringComparison.Ordinal))
            {
                return MutationResult.Fail(document, targetPath, "Node ID cannot contain '/'.");
            }

            for (int i = 0; i < loc.Siblings.Count; i++)
            {
                if (i != loc.Index &&
                    string.Equals(loc.Siblings[i].Id?.Trim(), normalizedNewId, StringComparison.Ordinal))
                {
                    return MutationResult.Fail(document, targetPath, $"Duplicate sibling element ID '{normalizedNewId}'.");
                }
            }
        }

        IReadOnlyList<SceneNode> updatedRoots = ReplaceSiblingList(
            document.RootNodes,
            loc.ParentPath,
            siblings =>
            {
                List<SceneNode> list = [.. siblings];
                list[loc.Index] = updatedNode;
                return list;
            });

        string newPath = CombinePath(loc.ParentPath, GetSegment(updatedNode, loc.Index));
        return MutationResult.Ok(document with { RootNodes = updatedRoots }, newPath);
    }

    public static SceneDocument UpdateArtboard(
        SceneDocument document,
        float width,
        float height,
        DrawColorSpec? backgroundColor = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        float clampedW = Math.Clamp(float.IsFinite(width) ? width : document.Artboard.Width, 120f, 3840f);
        float clampedH = Math.Clamp(float.IsFinite(height) ? height : document.Artboard.Height, 80f, 2160f);
        return document with
        {
            Artboard = new ArtboardSpec(clampedW, clampedH, backgroundColor ?? document.Artboard.BackgroundColor)
        };
    }

    private static MutationResult MoveSibling(SceneDocument document, string targetPath, int delta)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!TryLocateParentAndIndex(document.RootNodes, targetPath, out NodeLocation loc))
        {
            return MutationResult.Fail(document, targetPath, $"Node '{targetPath}' was not found.");
        }

        int newIndex = loc.Index + delta;
        if (newIndex < 0 || newIndex >= loc.Siblings.Count)
        {
            return MutationResult.Ok(document, targetPath);
        }

        SceneNode moved = loc.Siblings[loc.Index];
        IReadOnlyList<SceneNode> updated = ReplaceSiblingList(
            document.RootNodes,
            loc.ParentPath,
            siblings =>
            {
                List<SceneNode> list = [.. siblings];
                list.RemoveAt(loc.Index);
                list.Insert(newIndex, moved);
                return list;
            });

        string newPath = CombinePath(loc.ParentPath, GetSegment(moved, newIndex));
        return MutationResult.Ok(document with { RootNodes = updated }, newPath);
    }

    private static SceneNode CreateDefaultNode() => new()
    {
        Id = "panel",
        Layout = new LayoutSpec
        {
            Direction = ElementDirection.Column,
            Width = SizeSpec.Fixed(140),
            Height = SizeSpec.Fixed(44),
            Padding = 8,
            Gap = 6
        },
        Background = new BackgroundSpec(new DrawColorSpec(0.14f, 0.18f, 0.27f), 6),
        Border = new BorderSpec(new DrawColorSpec(0.28f, 0.36f, 0.50f), 1, 6),
        Text = new TextSpec("New Element", "Segoe UI", 12, 400, new DrawColorSpec(0.92f, 0.95f, 0.99f))
    };

    private static string EnsureUniqueSiblingId(IReadOnlyList<SceneNode> siblings, string baseId)
    {
        string cleanBase = string.IsNullOrWhiteSpace(baseId) ? "node" : baseId.Trim().Replace('/', '-');
        HashSet<string> existing = new(StringComparer.Ordinal);
        foreach (SceneNode s in siblings)
        {
            if (!string.IsNullOrWhiteSpace(s.Id))
            {
                existing.Add(s.Id.Trim());
            }
        }

        if (!existing.Contains(cleanBase))
        {
            return cleanBase;
        }

        for (int suffix = 2; ; suffix++)
        {
            string candidate = $"{cleanBase}-{suffix}";
            if (!existing.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    private static SceneNode? FindRecursive(IReadOnlyList<SceneNode> nodes, string parentPath, string targetPath)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            SceneNode node = nodes[i];
            string currentPath = CombinePath(parentPath, GetSegment(node, i));
            if (string.Equals(currentPath, targetPath, StringComparison.Ordinal))
            {
                return node;
            }

            SceneNode? childMatch = FindRecursive(node.Children, currentPath, targetPath);
            if (childMatch is not null)
            {
                return childMatch;
            }
        }

        return null;
    }

    private static bool TryLocateParentAndIndex(
        IReadOnlyList<SceneNode> nodes,
        string targetPath,
        out NodeLocation location) =>
        TryLocateRecursive(nodes, string.Empty, targetPath, out location);

    private static bool TryLocateRecursive(
        IReadOnlyList<SceneNode> siblings,
        string parentPath,
        string targetPath,
        out NodeLocation location)
    {
        for (int i = 0; i < siblings.Count; i++)
        {
            SceneNode node = siblings[i];
            string currentPath = CombinePath(parentPath, GetSegment(node, i));
            if (string.Equals(currentPath, targetPath, StringComparison.Ordinal))
            {
                location = new NodeLocation(parentPath, siblings, i);
                return true;
            }

            if (TryLocateRecursive(node.Children, currentPath, targetPath, out location))
            {
                return true;
            }
        }

        location = default;
        return false;
    }

    private static IReadOnlyList<SceneNode> ReplaceSiblingList(
        IReadOnlyList<SceneNode> roots,
        string parentPath,
        Func<IReadOnlyList<SceneNode>, IReadOnlyList<SceneNode>> replacer)
    {
        if (string.IsNullOrEmpty(parentPath))
        {
            return replacer(roots);
        }

        return RewriteNodes(
            roots,
            string.Empty,
            (node, currentPath) => string.Equals(currentPath, parentPath, StringComparison.Ordinal)
                ? node with { Children = replacer(node.Children) }
                : node);
    }

    private static IReadOnlyList<SceneNode> RewriteNodes(
        IReadOnlyList<SceneNode> nodes,
        string parentPath,
        Func<SceneNode, string, SceneNode> rewriter)
    {
        SceneNode[] result = new SceneNode[nodes.Count];
        for (int i = 0; i < nodes.Count; i++)
        {
            SceneNode node = nodes[i];
            string currentPath = CombinePath(parentPath, GetSegment(node, i));
            SceneNode withChildren = node.Children.Count > 0
                ? node with { Children = RewriteNodes(node.Children, currentPath, rewriter) }
                : node;
            result[i] = rewriter(withChildren, currentPath);
        }

        return result;
    }

    private readonly record struct NodeLocation(string ParentPath, IReadOnlyList<SceneNode> Siblings, int Index);
}

public static class InspectorValueParser
{
    public static bool TryParseFloat(string? text, float min, float max, out float value)
    {
        if (float.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) &&
            float.IsFinite(parsed))
        {
            value = Math.Clamp(parsed, min, max);
            return true;
        }

        value = 0f;
        return false;
    }

    public static bool TryParseInt(string? text, int min, int max, out int value)
    {
        if (int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
        {
            value = Math.Clamp(parsed, min, max);
            return true;
        }

        value = 0;
        return false;
    }

    public static bool TryParseHexColor(string? text, out DrawColorSpec color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string hex = text.Trim();
        if (hex.StartsWith('#'))
        {
            hex = hex[1..];
        }

        if (hex.Length == 3)
        {
            hex = string.Concat(hex[0], hex[0], hex[1], hex[1], hex[2], hex[2], "FF");
        }
        else if (hex.Length == 6)
        {
            hex += "FF";
        }
        else if (hex.Length != 8)
        {
            return false;
        }

        if (!uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgba))
        {
            return false;
        }

        float r = ((rgba >> 24) & 0xFF) / 255f;
        float g = ((rgba >> 16) & 0xFF) / 255f;
        float b = ((rgba >> 8) & 0xFF) / 255f;
        float a = (rgba & 0xFF) / 255f;
        color = new DrawColorSpec(r, g, b, a);
        return true;
    }

    public static string FormatHexColor(DrawColorSpec color)
    {
        byte r = (byte)Math.Round(Math.Clamp(color.R, 0f, 1f) * 255f);
        byte g = (byte)Math.Round(Math.Clamp(color.G, 0f, 1f) * 255f);
        byte b = (byte)Math.Round(Math.Clamp(color.B, 0f, 1f) * 255f);
        byte a = (byte)Math.Round(Math.Clamp(color.A, 0f, 1f) * 255f);
        return a == 255 ? $"#{r:X2}{g:X2}{b:X2}" : $"#{r:X2}{g:X2}{b:X2}{a:X2}";
    }
}
