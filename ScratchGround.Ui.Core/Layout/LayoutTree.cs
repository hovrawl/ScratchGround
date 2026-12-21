using System.Runtime.InteropServices;

namespace ScratchGround;

/// <summary>
/// The layout tree for one frame: checks a description and builds one <see cref="LayoutNode"/> per element, straight
/// from <see cref="UiBuilder"/> or from <see cref="ElementDescription"/>s. Index 0 is the viewport. It is reused from
/// frame to frame; element paths are cached across frames so a steady description builds no new strings.
/// </summary>
internal sealed class LayoutTree
{
    private const int MaxCachedPaths = 4096;
    private const int MaxCachedAnonPaths = 1024;
    private const int MaxDepth = 64;

    private readonly ITextMeasurer text;
    private readonly LayoutCapacity capacity;
    private readonly int maxAuthoredElements;
    private readonly List<LayoutNode> nodes = [];
    private readonly List<int> roots = [];
    private readonly List<int> wrapped = [];
    private readonly Stack<HashSet<string>> siblingSetPool = new();
    private readonly Dictionary<(string Parent, string Id), string> namedPathCache = [];
    private readonly Dictionary<(string Parent, int Index), string> anonPathCache = [];

    public LayoutTree(ITextMeasurer text, LayoutCapacity capacity, int maxAuthoredElements)
    {
        this.text = text;
        this.capacity = capacity;
        this.maxAuthoredElements = maxAuthoredElements;
    }

    /// <summary>Every node, the viewport first, then the elements in tree order.</summary>
    public Span<LayoutNode> NodeSpan => CollectionsMarshal.AsSpan(nodes);

    /// <summary>The layout roots: the viewport, then each floating node in tree order.</summary>
    public ReadOnlySpan<int> RootSpan => CollectionsMarshal.AsSpan(roots);

    /// <summary>Wrapped text with a Fit height, measured by the pass once it has settled the width.</summary>
    public ReadOnlySpan<int> WrappedSpan => CollectionsMarshal.AsSpan(wrapped);

    /// <summary>Whether any element keeps an aspect ratio, so the pass can skip that step.</summary>
    public bool HasAspectRatio { get; private set; }

    /// <summary>Measures text the way the renderer draws it.</summary>
    public ITextMeasurer Text => text;

    /// <summary>Whether the tree has no elements.</summary>
    public int Count => nodes.Count;

    /// <summary>Builds the tree from description snapshots.</summary>
    public void Build(IReadOnlyList<ElementDescription> descriptions, float width, float height)
    {
        Begin(width, height);
        Prepare(descriptions, "", parentIndex: 0, depth: 0);
    }

    /// <summary>Builds the tree straight from a builder's flat node buffer.</summary>
    public void Build(ReadOnlySpan<UiBuilder.NodeEntry> builderNodes, int firstRoot, int rootCount, float width,
        float height)
    {
        Begin(width, height);
        PrepareFromBuilder(builderNodes, firstRoot, rootCount, "", parentIndex: 0, depth: 0);
    }

    /// <summary>Drops the description's strings and options once the frame is built.</summary>
    public void Clear()
    {
        nodes.Clear();
        roots.Clear();
        wrapped.Clear();
    }

    /// <summary>Drops the cached element paths.</summary>
    public void TrimPathCaches()
    {
        namedPathCache.Clear();
        anonPathCache.Clear();
    }

    private void Begin(float width, float height)
    {
        Clear();
        HasAspectRatio = false;
        nodes.Add(new LayoutNode
        {
            Path = "",
            WidthRule = LayoutAxisRule.Fixed(width),
            HeightRule = LayoutAxisRule.Fixed(height),
            Parent = -1,
            FirstChild = -1,
            LastChild = -1,
            NextSibling = -1,
            FirstAnyChild = -1,
            LastAnyChild = -1,
            NextAnySibling = -1,
            ArrangedIndex = -1,
            ClipAncestors = Array.Empty<string>()
        });
        roots.Add(0);
    }

    private void Prepare(IReadOnlyList<ElementDescription> descriptions, string parentPath, int parentIndex, int depth)
    {
        if (depth > MaxDepth)
        {
            throw new ArgumentException(
                "Layout supports at most 64 levels of nesting; flatten the description.");
        }

        int count = descriptions.Count;
        if (count == 0)
        {
            return;
        }

        HashSet<string>? siblingSet = count > 16 ? RentSiblingSet() : null;
        try
        {
            for (int index = 0; index < count; index++)
            {
                ElementDescription description = descriptions[index];
                if (description.Id is { } name)
                {
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        throw new ArgumentException("Element IDs must be non-empty and unique among siblings.");
                    }

                    if (siblingSet is not null)
                    {
                        if (!siblingSet.Add(name))
                        {
                            throw new ArgumentException("Element IDs must be non-empty and unique among siblings.");
                        }
                    }
                    else
                    {
                        for (int prior = 0; prior < index; prior++)
                        {
                            if (string.Equals(descriptions[prior].Id, name, StringComparison.Ordinal))
                            {
                                throw new ArgumentException("Element IDs must be non-empty and unique among siblings.");
                            }
                        }
                    }
                }

                int nodeIndex = PrepareSingleNode(description.Id, description.Options,
                    hasChildren: description.Children.Count != 0, parentPath, index, parentIndex, out string path);

                if (description.Children.Count > 0)
                {
                    Prepare(description.Children, path, nodeIndex, depth + 1);
                }
            }
        }
        finally
        {
            if (siblingSet is not null)
            {
                ReturnSiblingSet(siblingSet);
            }
        }
    }

    private void PrepareFromBuilder(ReadOnlySpan<UiBuilder.NodeEntry> builderNodes, int firstIndex, int count,
        string parentPath, int parentIndex, int depth)
    {
        if (depth > MaxDepth)
        {
            throw new ArgumentException("The layout trial supports at most 64 levels of nesting.");
        }

        int current = firstIndex;
        for (int index = 0; index < count; index++)
        {
            ref readonly UiBuilder.NodeEntry entry = ref builderNodes[current];
            int nodeIndex = PrepareSingleNode(entry.Id, entry.Options, hasChildren: entry.ChildCount != 0, parentPath,
                index, parentIndex, out string path);

            if (entry.ChildCount > 0)
            {
                PrepareFromBuilder(builderNodes, entry.FirstChild, entry.ChildCount, path, nodeIndex, depth + 1);
            }

            current = entry.NextSibling;
        }
    }

    private int PrepareSingleNode(string? localId, ElementOptions options, bool hasChildren, string parentPath,
        int siblingIndex, int parentIndex, out string path)
    {
        path = ResolvePath(parentPath, localId, siblingIndex);
        if (nodes.Count > maxAuthoredElements)
        {
            throw new ArgumentException(
                $"This description has more than {maxAuthoredElements} authored elements, the most LayoutCapacity.{capacity} allows. " +
                "Pass a larger LayoutCapacity, or LayoutCapacity.Unlimited (WindowsUiHostOptions.LayoutCapacity, or the " +
                "UiLayout constructor), or describe only the visible part of a long list.");
        }

        ElementLayout layout = options.Layout;
        if (options.Border is { } border)
        {
            NonNegative(border.Width, "border width");
            NonNegative(border.Radius, "border radius");
        }

        if (options.Interaction is { } interaction)
        {
            if (localId is null || string.IsNullOrWhiteSpace(interaction.Action))
            {
                throw new ArgumentException(
                    "Interactive elements require a named local ID and a non-empty application action.");
            }

            NonNegative(interaction.Radius, "interaction radius");
        }

        float padding = IntegralSpacing(layout.Padding, "padding");
        float gap = IntegralSpacing(layout.Gap, "gap");
        ElementPadding sides = layout.Sides is { } given
            ? new ElementPadding(IntegralSpacing(given.Left, "padding"), IntegralSpacing(given.Top, "padding"),
                IntegralSpacing(given.Right, "padding"), IntegralSpacing(given.Bottom, "padding"))
            : ElementPadding.All(padding);
        if (!Enum.IsDefined(layout.Direction))
        {
            throw new ArgumentException("Unknown element layout direction.");
        }

        if (!Enum.IsDefined(layout.AlignX) || !Enum.IsDefined(layout.AlignY))
        {
            throw new ArgumentException("Unknown element alignment.");
        }

        if (!float.IsFinite(layout.AspectRatio) || layout.AspectRatio < 0)
        {
            throw new ArgumentOutOfRangeException("aspect ratio", "Expected a finite aspect ratio of 0 or more.");
        }

        TextSize? measured = null;
        bool wrapsText = false;
        if (options.Text is { } label)
        {
            if (hasChildren)
            {
                throw new NotSupportedException(
                    "Text-bearing elements must be leaves; use a child label inside a container.");
            }

            if (label.Wrap)
            {
                if (!Enum.IsDefined(layout.Width.Mode))
                {
                    throw new ArgumentException("Unknown element sizing mode.");
                }

                if (text is not ITextLayoutMeasurer)
                {
                    throw new NotSupportedException(
                        "Wrapped text requires an ITextLayoutMeasurer using the drawing backend's wrapping rules.");
                }

                if (layout.Width.Mode == ElementSizeMode.Fixed)
                {
                    Positive(layout.Width.Value - sides.Left - sides.Right, "wrapped content width");
                }

                // The width is the whole text on one line when it is Fit; the pass measures the wrapped height once
                // it has settled the width.
                measured = layout.Width.Mode == ElementSizeMode.Fit
                    ? text.Measure(label.Content, label.Style, label.Runs)
                    : new TextSize(0, 0);
                wrapsText = layout.Height.Mode == ElementSizeMode.Fit;
            }
            else if (layout.Width.Mode != ElementSizeMode.Fixed || layout.Height.Mode != ElementSizeMode.Fixed)
            {
                measured = text.Measure(label.Content, label.Style, label.Runs);
            }

            if (measured is { } measuredSize)
            {
                NonNegative(measuredSize.Width, "measured width");
                NonNegative(measuredSize.Height, "measured height");
            }
        }

        // Fit text: the measured width is its preferred width, and it may shrink below it (to 0) for an ellipsis or
        // wrapping.
        bool hasContent = measured is not null && layout.Width.Mode == ElementSizeMode.Fit;

        if (options.Clip is { } scroll)
        {
            Finite(scroll.OffsetX, "clip offset");
            Finite(scroll.OffsetY, "clip offset");
        }

        if (options.Floating is { } floating)
        {
            Finite(floating.OffsetX, "floating offset");
            Finite(floating.OffsetY, "floating offset");
            if (!Enum.IsDefined(floating.AttachTo) || !Enum.IsDefined(floating.ElementPoint) ||
                !Enum.IsDefined(floating.ParentPoint))
            {
                throw new ArgumentException("Unknown floating attachment or anchor.");
            }
        }

        LayoutAxisRule widthRule = hasContent
            ? Axis(layout.Width, null, shrink: true)
            : Axis(layout.Width, null);
        LayoutAxisRule heightRule = Axis(layout.Height, measured?.Height + sides.Top + sides.Bottom);

        int nodeIndex = nodes.Count;
        ElementFloating? lifted = options.Floating;
        nodes.Add(new LayoutNode
        {
            Path = path,
            LocalId = localId,
            Options = options,
            WidthRule = widthRule,
            HeightRule = heightRule,
            PaddingLeft = sides.Left,
            PaddingRight = sides.Right,
            PaddingTop = sides.Top,
            PaddingBottom = sides.Bottom,
            Gap = gap,
            Row = layout.Direction == ElementDirection.Row,
            AlignX = layout.AlignX,
            AlignY = layout.AlignY,
            AspectRatio = layout.AspectRatio,
            WrapsText = wrapsText,
            ClipX = options.Clip is { Horizontal: true },
            ClipY = options.Clip is { Vertical: true },
            // A scroll offset moves the children the other way. An offset on an axis that isn't clipped is ignored,
            // so content can't be moved out of view unclipped.
            ChildOffsetX = options.Clip is { Horizontal: true, OffsetX: var offsetX } ? -offsetX : 0,
            ChildOffsetY = options.Clip is { Vertical: true, OffsetY: var offsetY } ? -offsetY : 0,
            HasContent = hasContent,
            ContentWidth = hasContent ? measured!.Value.Width : 0,
            IsFloating = lifted is not null,
            FloatTarget = lifted is { AttachTo: FloatingAttach.Parent } ? parentIndex : 0,
            ElementPoint = lifted?.ElementPoint ?? ElementAnchor.LeftTop,
            ParentPoint = lifted?.ParentPoint ?? ElementAnchor.LeftTop,
            FloatOffsetX = lifted?.OffsetX ?? 0,
            FloatOffsetY = lifted?.OffsetY ?? 0,
            ZIndex = lifted?.ZIndex ?? 0,
            Parent = parentIndex,
            FirstChild = -1,
            LastChild = -1,
            NextSibling = -1,
            FirstAnyChild = -1,
            LastAnyChild = -1,
            NextAnySibling = -1,
            ArrangedIndex = -1,
            ClipAncestors = Array.Empty<string>()
        });

        Span<LayoutNode> span = CollectionsMarshal.AsSpan(nodes);
        ref LayoutNode parent = ref span[parentIndex];
        if (parent.FirstAnyChild < 0)
        {
            parent.FirstAnyChild = nodeIndex;
        }
        else
        {
            span[parent.LastAnyChild].NextAnySibling = nodeIndex;
        }

        parent.LastAnyChild = nodeIndex;

        if (lifted is not null)
        {
            roots.Add(nodeIndex);
        }
        else
        {
            if (parent.FirstChild < 0)
            {
                parent.FirstChild = nodeIndex;
            }
            else
            {
                span[parent.LastChild].NextSibling = nodeIndex;
            }

            parent.LastChild = nodeIndex;
            parent.ChildCount++;
        }

        if (wrapsText)
        {
            wrapped.Add(nodeIndex);
        }

        HasAspectRatio |= layout.AspectRatio != 0;

        return nodeIndex;
    }

    private string ResolvePath(string parentPath, string? localId, int index)
    {
        if (localId is not null)
        {
            var key = (parentPath, localId);
            if (namedPathCache.TryGetValue(key, out string? cached))
            {
                return cached;
            }

            if (namedPathCache.Count >= MaxCachedPaths)
            {
                namedPathCache.Clear();
            }

            string created = ElementPath.AppendNamed(parentPath, localId);
            namedPathCache.Add(key, created);
            return created;
        }

        var anonKey = (parentPath, index);
        if (anonPathCache.TryGetValue(anonKey, out string? cachedAnon))
        {
            return cachedAnon;
        }

        if (anonPathCache.Count >= MaxCachedAnonPaths)
        {
            anonPathCache.Clear();
        }

        string createdAnon = ElementPath.AppendElement(parentPath, null, index);
        anonPathCache.Add(anonKey, createdAnon);
        return createdAnon;
    }

    private HashSet<string> RentSiblingSet() =>
        siblingSetPool.Count > 0 ? siblingSetPool.Pop() : new HashSet<string>(StringComparer.Ordinal);

    private void ReturnSiblingSet(HashSet<string> set)
    {
        set.Clear();
        siblingSetPool.Push(set);
    }

    private static LayoutAxisRule Axis(in ElementSize size, float? intrinsic, bool shrink = false)
    {
        if (size.Mode == ElementSizeMode.Fixed)
        {
            NonNegative(size.Value, "fixed size");
            return LayoutAxisRule.Fixed(size.Value);
        }

        if (!float.IsFinite(size.Min) || size.Min < 0 || !float.IsFinite(size.Max) || size.Max < 0)
        {
            throw new ArgumentOutOfRangeException("size limit", "Expected Min and Max to be finite and 0 or more.");
        }

        if (size.Max > 0 && size.Max < size.Min)
        {
            throw new ArgumentOutOfRangeException("size limit", "Expected Max to be 0 (no limit) or not below Min.");
        }

        return size.Mode switch
        {
            ElementSizeMode.Grow => LayoutAxisRule.Grow(size.Min, size.Max, shrink || size.Shrink),
            // Text height is measured; text width comes from its content instead.
            ElementSizeMode.Fit => intrinsic is { } value
                ? LayoutAxisRule.Fixed(Limit(value, size))
                : LayoutAxisRule.Fit(size.Min, size.Max, shrink || size.Shrink),
            ElementSizeMode.Percent => float.IsFinite(size.Value) && size.Value is >= 0 and <= 1
                ? LayoutAxisRule.Percent(size.Value, size.Min, size.Max)
                : throw new ArgumentOutOfRangeException("percent", "Expected a Percent size from 0 to 1."),
            _ => throw new ArgumentException("Unknown element sizing mode.")
        };
    }

    private static float Limit(float value, in ElementSize size)
    {
        float limited = Math.Max(value, size.Min);
        return size.Max > 0 ? Math.Min(limited, size.Max) : limited;
    }

    private static float IntegralSpacing(float value, string name)
    {
        NonNegative(value, name);
        if (value > ushort.MaxValue || value != MathF.Truncate(value))
        {
            throw new ArgumentOutOfRangeException(name,
                "Padding and gaps must be whole DIPs in 0..65535; fractional spacing is not rounded silently.");
        }

        return value;
    }

    internal static void Positive(float value, string name)
    {
        if (!float.IsFinite(value) || value <= 0)
        {
            throw new ArgumentOutOfRangeException(name, "Expected a finite positive logical size.");
        }
    }

    internal static void NonNegative(float value, string name)
    {
        if (!float.IsFinite(value) || value < 0)
        {
            throw new ArgumentOutOfRangeException(name, "Expected a finite non-negative logical size.");
        }
    }

    private static void Finite(float value, string name)
    {
        if (!float.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(name, "Expected a finite logical offset.");
        }
    }
}
