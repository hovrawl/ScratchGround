namespace ScratchGround;

public enum ElementDirection
{
    Column,
    Row
}

public enum ElementSizeMode
{
    Fit,
    Grow,
    Fixed
}

/// <summary>Our sizing vocabulary; no layout-binding types leak into authoring code.</summary>
public readonly record struct ElementSize(ElementSizeMode Mode, float Value = 0)
{
    public static ElementSize Fit => new(ElementSizeMode.Fit);
    public static ElementSize Grow => new(ElementSizeMode.Grow);
    public static ElementSize Fixed(float value) => new(ElementSizeMode.Fixed, value);
}

/// <summary>Layout requests in logical units, not calculated geometry.</summary>
public sealed record ElementLayout(
    ElementDirection Direction = ElementDirection.Column,
    float Padding = 0,
    float Gap = 0)
{
    public ElementSize Width { get; init; } = ElementSize.Fit;
    public ElementSize Height { get; init; } = ElementSize.Fit;
}

public sealed record ElementBackground(DrawColor Color, float Radius = 0);

/// <summary>Paint-only uniform inside border; does not reserve layout space or alter hit-testing.</summary>
public sealed record ElementBorder(DrawColor Color, float Width = 1, float Radius = 0);

/// <summary>
/// Text drawn in the element's bounds. <paramref name="Runs"/> style ranges of it (colour, weight, italic,
/// underline, strikethrough, background); runs that change layout are measured too. Text with runs is not
/// drawn from the bitmap glyph cache.
/// </summary>
public sealed record ElementText(
    string Content,
    TextStyle Style,
    DrawColor Color,
    bool Wrap = false,
    bool CacheBitmap = false,
    TextRuns? Runs = null);

/// <summary>Paint-only image stretched to the element bounds; does not supply an intrinsic layout size.</summary>
public sealed record ElementImage(PixelImage Image);

/// <summary>Paint-only zero-copy GPU shared texture stretched to the element bounds; does not supply an intrinsic layout size.</summary>
public sealed record ElementSharedTexture(SharedTextureFrame Texture);

/// <summary>Strongly-typed interaction command pairing an action name with an optional typed payload.</summary>
public readonly record struct UiAction(string Name, object? Payload = null)
{
    public UiAction With(object? payload) => new(Name, payload);

    public static UiAction For<TCommand>(TCommand command) where TCommand : notnull =>
        new(typeof(TCommand).Name, command);

    public static implicit operator UiAction(string name) => new(name);
}

/// <summary>A point of a box, for placing a floating element against what it is attached to.</summary>
public enum ElementAnchor
{
    LeftTop,
    LeftCenter,
    LeftBottom,
    CenterTop,
    CenterCenter,
    CenterBottom,
    RightTop,
    RightCenter,
    RightBottom
}

/// <summary>What a floating element is placed against.</summary>
public enum FloatingAttach
{
    /// <summary>The element's parent in the description.</summary>
    Parent,

    /// <summary>The whole layout viewport.</summary>
    Root
}

/// <summary>
/// Clips an element's content to its bounds along either axis: along a clipped axis the element can be laid out smaller
/// than its children need (they keep their sizes and are cut off where they pass its edge), so content that can't shrink
/// (text) never pushes the element's own parents past their room. Children cut off this way are not hit-tested there.
/// </summary>
/// <param name="OffsetX">
/// How far the children are scrolled left, in logical units: they are laid out <c>OffsetX</c> further left than they
/// would be. Ignored unless <paramref name="Horizontal"/> is clipped. The application owns the value and its range
/// (see <see cref="ScrollArea"/> or <see cref="ScrollModel"/>).
/// </param>
/// <param name="OffsetY">How far the children are scrolled up; ignored unless <paramref name="Vertical"/> is clipped.</param>
public sealed record ElementClip(bool Horizontal = true, bool Vertical = true, float OffsetX = 0, float OffsetY = 0);

/// <summary>
/// Lifts an element (and its subtree) out of its parent's flow: it takes no space there, is placed with its
/// <see cref="ElementPoint"/> on the attached box's <see cref="ParentPoint"/> plus the offset, and is painted and
/// hit-tested after the rest of the frame, higher <see cref="ZIndex"/> later. Its own size follows its layout; Grow
/// sizes to the attached box. While <see cref="CapturesPointer"/>, a point inside it never reaches what lies beneath.
/// </summary>
public sealed record ElementFloating(
    FloatingAttach AttachTo = FloatingAttach.Parent,
    ElementAnchor ElementPoint = ElementAnchor.LeftTop,
    ElementAnchor ParentPoint = ElementAnchor.LeftTop,
    float OffsetX = 0,
    float OffsetY = 0,
    short ZIndex = 0,
    bool CapturesPointer = true);

/// <summary>Opt in to pointer targeting; application code owns the action and its state.</summary>
public sealed record ElementInteraction(string Action, float Radius = 0, object? Payload = null)
{
    public ElementInteraction(UiAction action, float radius = 0)
        : this(action.Name, radius, action.Payload)
    {
    }

    /// <summary>Structured view of the action name and optional payload for tuple/type pattern matching.</summary>
    public UiAction Command => new(Action, Payload);
}

/// <summary>
/// Marker for application-owned, paint-only element data. Implementations should be immutable;
/// the default renderer ignores aspects it does not explicitly handle.
/// </summary>
public interface IElementPaintAspect
{
}

/// <summary>Platform-neutral semantic cursor shape for an element or host override.</summary>
public enum UiCursor
{
    Default,
    Pointer,
    Text,
    Crosshair,
    Move,
    NotAllowed,
    Wait,
    Progress,
    Help,
    ResizeHorizontal,
    ResizeVertical,
    ResizeNwSe,
    ResizeNeSw,
    None
}

/// <summary>Independent opt-in data; no native resources, behavior, or widget type.</summary>
public sealed record ElementOptions
{
    private IReadOnlyList<IElementPaintAspect> paintAspects = Array.Empty<IElementPaintAspect>();

    public ElementLayout Layout { get; init; } = new();
    public ElementBackground? Background { get; init; }
    public ElementBorder? Border { get; init; }
    public ElementImage? Image { get; init; }
    public ElementSharedTexture? SharedTexture { get; init; }
    public ElementText? Text { get; init; }
    public TextEditorSnapshot? EditableText { get; init; }
    public ElementInteraction? Interaction { get; init; }
    public UiCursor? Cursor { get; init; }

    /// <summary>Places the element over the layout rather than in its parent's flow (an overlay, a popup).</summary>
    public ElementFloating? Floating { get; init; }

    /// <summary>Cuts the element's content off at its bounds, letting it be smaller than that content needs.</summary>
    public ElementClip? Clip { get; init; }

    /// <summary>Application-defined paint data, copied when assigned and ignored by default.</summary>
    public IReadOnlyList<IElementPaintAspect> PaintAspects
    {
        get => paintAspects;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            IElementPaintAspect[] snapshot = value.ToArray();
            if (snapshot.Any(aspect => aspect is null))
            {
                throw new ArgumentException("Paint aspects cannot contain null values.", nameof(value));
            }

            paintAspects = Array.AsReadOnly(snapshot);
        }
    }
}

/// <summary>A transient description, not persistent interaction state or a render command.</summary>
public sealed record ElementDescription(
    string? Id,
    ElementOptions Options,
    IReadOnlyList<ElementDescription> Children);

/// <summary>
/// One description pass on the owning UI thread. Named IDs are local to their parent;
/// null IDs are anonymous layout nodes and must not be used for persistent state.
/// </summary>
public sealed class UiBuilder
{
    private readonly List<Node> roots = [];
    private readonly Stack<Node> parents = new();
    private bool completed;

    public IDisposable OpenElement(string? id = null, ElementOptions? options = null)
    {
        if (completed)
        {
            throw new InvalidOperationException("Start a new UiBuilder for each description pass.");
        }

        if (id is not null && string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("Use a non-empty local ID, or null for an anonymous element.", nameof(id));
        }

        List<Node> siblings = parents.TryPeek(out Node? parent) ? parent.Children : roots;
        if (id is not null && siblings.Any(node => string.Equals(node.Id, id, StringComparison.Ordinal)))
        {
            throw new ArgumentException($"Duplicate sibling element ID '{id}'.", nameof(id));
        }

        Node node = new(id, options ?? new());
        siblings.Add(node);
        parents.Push(node);
        return new ElementScope(this, node);
    }

    /// <summary>Finish after all scopes close. Returned children cannot be mutated through the builder.</summary>
    public IReadOnlyList<ElementDescription> Complete()
    {
        if (completed)
        {
            throw new InvalidOperationException("This description pass has already completed.");
        }

        if (parents.Count != 0)
        {
            throw new InvalidOperationException("Close all element scopes before completing the description.");
        }

        IReadOnlyList<ElementDescription> result = Snapshot(roots);
        completed = true;
        return result;
    }

    private void Close(Node node)
    {
        if (!parents.TryPeek(out Node? current) || !ReferenceEquals(current, node))
        {
            throw new InvalidOperationException("Element scopes must close in reverse opening order.");
        }

        parents.Pop();
    }

    private static IReadOnlyList<ElementDescription> Snapshot(List<Node> nodes) =>
        Array.AsReadOnly(nodes.Select(node =>
            new ElementDescription(node.Id, node.Options, Snapshot(node.Children))).ToArray());

    private sealed class Node(string? id, ElementOptions options)
    {
        public string? Id { get; } = id;
        public ElementOptions Options { get; } = options;
        public List<Node> Children { get; } = [];
    }

    // A reference type avoids the accidental double-pop possible with copied mutable struct scopes.
    private sealed class ElementScope(UiBuilder builder, Node node) : IDisposable
    {
        private bool disposed;

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            builder.Close(node);
            disposed = true;
        }
    }
}