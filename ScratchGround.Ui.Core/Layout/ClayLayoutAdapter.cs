using System.Runtime.InteropServices;
using Clay.Net;
using ClayElementId = Clay.Net.ElementId;

namespace ScratchGround;

/// <summary>
/// An optional limit on how many elements one description may hold. <see cref="Unlimited"/>, the default, sets none.
/// </summary>
/// <remarks>
/// The managed Clay port grows as needed, so layout has no element limit of its own; the tiers are left from the
/// native Clay binding, whose fixed memory arena they sized. Choose one only to catch a runaway description early:
/// every element opened with <see cref="UiBuilder.OpenElement"/> counts, anonymous ones included, and a description
/// with more elements than the tier allows makes
/// <see cref="ClayLayoutAdapter.Arrange(IReadOnlyList{ElementDescription}, float, float)"/> throw
/// <see cref="ArgumentException"/>. Set it for a host window with <c>WindowsUiHostOptions.LayoutCapacity</c>, or
/// pass it to the <see cref="ClayLayoutAdapter"/> constructor. Long lists still cost time per element: describe only the
/// visible rows.
/// </remarks>
public enum LayoutCapacity
{
    /// <summary>Up to 127 authored elements. Suitable for lightweight shells like a dock.</summary>
    Compact,
    /// <summary>Up to 511 authored elements (the default before 0.2.0).</summary>
    Standard,
    /// <summary>Up to 1023 authored elements. For dense documents or larger unvirtualized lists.</summary>
    Large,
    /// <summary>Up to 2047 authored elements.</summary>
    ExtraLarge,
    /// <summary>No limit. The default for <see cref="ClayLayoutAdapter"/> and <c>WindowsUiHostOptions</c>.</summary>
    Unlimited
}

/// <summary>
/// Lays out element descriptions into an <see cref="ElementFrame"/>: element bounds in logical units (DIPs) and the
/// drawing commands for their backgrounds, text, images, clips and borders.
/// </summary>
/// <remarks>
/// <para>Each platform host (<c>WindowsUiHost</c> on Windows) makes and owns one of these per surface; create one yourself only to lay out
/// descriptions outside a host, for example in tests or for offscreen drawing.</para>
/// <para>Box geometry comes from the managed Clay port (Hovrawl.Clay.Net), with one layout context per adapter and no
/// native state. Text is measured whole by the <see cref="ITextMeasurer"/> you pass in, which must measure the way the
/// renderer draws.</para>
/// <para>An adapter is tied to the thread that created it: arrange and dispose it on that thread only.</para>
/// <para>Layout validates each description and throws rather than drawing something wrong. Most of those mistakes
/// are reported at build time by the ScratchGround.Ui analyzer as rules SGUI001 to SGUI007; see
/// <see cref="Arrange(IReadOnlyList{ElementDescription}, float, float, float)"/> for the full list.</para>
/// </remarks>
public sealed class ClayLayoutAdapter : IDisposable
{
    private const int MaxCachedPaths = 4096;
    private const int MaxCachedAnonPaths = 1024;
    private const int MaxCachedSingleClips = 512;
    private const string MeasureWidthSuffix = "/measure-width";

    private static readonly PopClipCommand SharedPopClip = new();

    private readonly int owningThread = Environment.CurrentManagedThreadId;
    private readonly ITextMeasurer text;
    private readonly ElementAspectRenderer aspectRenderer;
    private readonly bool isDefaultAspectRenderer;
    private readonly int maxAuthoredElements;

    // Reusable per-pass scratch storage (single-thread-affine; cleared after each pass).
    private readonly HashSet<uint> usedIdsScratch = [];
    private readonly List<PreparedNode> preparedNodesScratch = [];
    private readonly List<int> rootIndicesScratch = [];
    private readonly List<int> deferredWrappedScratch = [];
    private readonly Stack<HashSet<string>> siblingSetPool = new();
    private readonly Dictionary<uint, float> wrappedHeightsScratch = [];
    private readonly List<int> paintOrderNodesScratch = [];
    private readonly List<PaintStep> paintStepsScratch = [];
    private readonly List<int> pendingFloatingScratch = [];
    private readonly List<int> roundFloatingScratch = [];
    private readonly List<float> initialWidthsScratch = [];

    // Bounded cross-frame caches for stable element paths and single-clip ancestor arrays.
    private readonly Dictionary<(string Parent, string Id), string> namedPathCache = [];
    private readonly Dictionary<(string Parent, int Index), string> anonPathCache = [];
    private readonly Dictionary<string, IReadOnlyList<string>> singleClipCache = new(StringComparer.Ordinal);

    private readonly ClayContext context;
    private ErrorData? layoutError;
    private bool disposed;

    /// <summary>
    /// Whether the layout engine reported a transition still running after the last pass. Element descriptions don't
    /// start layout-engine transitions, so this is normally false; animate with <see cref="ScalarTransition"/>,
    /// <see cref="BoundsTransition"/> and <see cref="ElementPresentation"/> instead.
    /// </summary>
    public bool HasActiveTransitions { get; private set; }

    /// <summary>The element limit this adapter was created with; <see cref="LayoutCapacity.Unlimited"/> by default.</summary>
    public LayoutCapacity Capacity { get; }

    /// <summary>Creates a layout adapter tied to the calling thread.</summary>
    /// <param name="text">
    /// Measures text the way the renderer draws it. Wrapped text needs an <see cref="ITextLayoutMeasurer"/>; with a
    /// plain <see cref="ITextMeasurer"/>, layout throws <see cref="NotSupportedException"/> for wrapped text.
    /// </param>
    /// <param name="aspectRenderer">
    /// Turns element aspects into drawing commands; null uses <see cref="ElementAspectRenderer"/>. Pass a subclass to
    /// draw your own <see cref="IElementPaintAspect"/>s.
    /// </param>
    /// <param name="capacity">
    /// An optional limit on elements per description (127, 511, 1023 or 2047); <see cref="LayoutCapacity.Unlimited"/>
    /// by default.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> is not a defined tier.</exception>
    public ClayLayoutAdapter(ITextMeasurer text, ElementAspectRenderer? aspectRenderer = null,
        LayoutCapacity capacity = LayoutCapacity.Unlimited)
    {
        ArgumentNullException.ThrowIfNull(text);
        this.text = text;
        this.aspectRenderer = aspectRenderer ?? new ElementAspectRenderer();
        isDefaultAspectRenderer = this.aspectRenderer.GetType() == typeof(ElementAspectRenderer);
        Capacity = capacity;
        maxAuthoredElements = ResolveCapacity(capacity);
        // Record only the first error; it is thrown once the pass has finished.
        context = new ClayContext(new Dimensions(1, 1), error => layoutError ??= error);
    }

    private static int ResolveCapacity(LayoutCapacity capacity) =>
        capacity switch
        {
            LayoutCapacity.Compact => 127,
            LayoutCapacity.Standard => 511,
            LayoutCapacity.Large => 1023,
            LayoutCapacity.ExtraLarge => 2047,
            LayoutCapacity.Unlimited => int.MaxValue,
            _ => throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "Unknown layout capacity tier.")
        };

    /// <summary>
    /// Lays out the description and returns only its drawing commands, in paint order. Use
    /// <see cref="Arrange(IReadOnlyList{ElementDescription}, float, float)"/> when you also need element bounds for
    /// hit-testing.
    /// </summary>
    /// <remarks>
    /// Text-bearing elements are leaves measured whole, drawn on one line with an end ellipsis or wrapped at a
    /// Fixed width or inside a chain of Fixed or Grow columns. This throws in the same cases as
    /// <see cref="Arrange(IReadOnlyList{ElementDescription}, float, float, float)"/>.
    /// </remarks>
    /// <param name="roots">The root elements, usually from <see cref="UiBuilder.Complete"/>.</param>
    /// <param name="width">The viewport width in logical units (DIPs); finite and above 0.</param>
    /// <param name="height">The viewport height in logical units (DIPs); finite and above 0.</param>
    /// <returns>The drawing commands in paint order.</returns>
    public IReadOnlyList<DrawCommand> Layout(IReadOnlyList<ElementDescription> roots, float width, float height) =>
        Arrange(roots, width, height).Commands;

    /// <summary>
    /// Lays out the description in a viewport of the given size and returns each element's bounds and the drawing
    /// commands, in paint order.
    /// </summary>
    /// <remarks>
    /// This throws in the cases listed on <see cref="Arrange(IReadOnlyList{ElementDescription}, float, float, float)"/>.
    /// The returned frame is resting geometry; map it with <see cref="ElementPresentation"/> to animate it.
    /// </remarks>
    /// <param name="roots">The root elements, usually from <see cref="UiBuilder.Complete"/>.</param>
    /// <param name="width">The viewport width in logical units (DIPs); finite and above 0.</param>
    /// <param name="height">The viewport height in logical units (DIPs); finite and above 0.</param>
    /// <returns>The arranged frame: viewport, elements in paint order and drawing commands.</returns>
    /// <example>
    /// <code>
    /// using var layout = new ClayLayoutAdapter(measurer);
    /// ElementFrame frame = layout.Arrange(ui.Complete(), width: 800, height: 600);
    ///
    /// // Later, on a pointer press at (x, y) in logical units:
    /// if (frame.HitTest(x, y)?.Options.Interaction is { } hit)
    /// {
    ///     Run(hit.Command);
    /// }
    /// </code>
    /// </example>
    public ElementFrame Arrange(IReadOnlyList<ElementDescription> roots, float width, float height) =>
        Arrange(roots, width, height, 0f);

    /// <summary>
    /// Lays out the description, advancing the layout engine's own transitions by <paramref name="deltaTime"/>, and
    /// returns each element's bounds and the drawing commands, in paint order.
    /// </summary>
    /// <remarks>
    /// Element descriptions don't start layout-engine transitions, so the overload without
    /// <paramref name="deltaTime"/> is the usual choice. The exceptions below are what goes wrong at runtime; the
    /// build analyzer reports most of them earlier as the rule named.
    /// </remarks>
    /// <param name="roots">The root elements, usually from <see cref="UiBuilder.Complete"/>.</param>
    /// <param name="width">The viewport width in logical units (DIPs); finite and above 0.</param>
    /// <param name="height">The viewport height in logical units (DIPs); finite and above 0.</param>
    /// <param name="deltaTime">Time since the previous pass for the layout engine's transitions; finite and 0 or more.</param>
    /// <returns>The arranged frame: viewport, elements in paint order and drawing commands.</returns>
    /// <exception cref="InvalidOperationException">
    /// Called on a thread other than the one that created the adapter; or wrapped Fit/Grow text came out a different
    /// width once its height was measured (keep wrapped text out of layouts whose widths depend on its height); or the
    /// layout engine reported an error (please report the description that caused it).
    /// </exception>
    /// <exception cref="ObjectDisposedException">The adapter has been disposed.</exception>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="roots"/> is null, or the aspect renderer returned a null list or command.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="width"/> or <paramref name="height"/> is not finite or not above 0, or
    /// <paramref name="deltaTime"/> is negative or not finite; or an element has padding or gap that is negative,
    /// fractional or over 65535 (rule SGUI005); a Fixed size, border width or radius, or interaction radius that is
    /// negative or not finite (rule SGUI007); a clip or floating offset that is not finite (rule SGUI007); wrapped text
    /// whose width is not larger than twice its padding (rule SGUI005 for Fixed widths); or the text measurer returned
    /// a negative or non-finite size.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The description holds more elements than <see cref="Capacity"/> allows; nests more than 64 levels deep; has an
    /// empty or duplicate sibling id (rule SGUI004); has an interactive element without a named id or with an empty
    /// action (rule SGUI003); uses an undefined direction, size mode, anchor or attachment value; or two element paths
    /// hash to the same layout id (rare; rename one of the elements).
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// An element with text has children (rule SGUI002); wrapped Fit or Grow text has an ancestor that is not a
    /// Column with a Fixed or Grow width (rule SGUI001); or the description has wrapped text and the measurer is not
    /// an <see cref="ITextLayoutMeasurer"/>.
    /// </exception>
    public ElementFrame Arrange(IReadOnlyList<ElementDescription> roots, float width, float height, float deltaTime)
    {
        CheckThread();
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(roots);
        Positive(width, nameof(width));
        Positive(height, nameof(height));
        NonNegative(deltaTime, nameof(deltaTime));

        ResetPassScratch();
        try
        {
            Prepare(roots, "", parentIndex: -1, depth: 0, columnWidthChain: true);
            return FinishArrange(width, height, deltaTime);
        }
        finally
        {
            ClearPassScratch();
        }
    }

    /// <summary>
    /// Completes <paramref name="builder"/> and lays it out directly from its internal flat node buffer without
    /// allocating an intermediate <see cref="ElementDescription"/> snapshot tree.
    /// </summary>
    public ElementFrame Arrange(UiBuilder builder, float width, float height, float deltaTime = 0f)
    {
        CheckThread();
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(builder);
        Positive(width, nameof(width));
        Positive(height, nameof(height));
        NonNegative(deltaTime, nameof(deltaTime));

        ReadOnlySpan<UiBuilder.NodeEntry> builderNodes = builder.BeginDirectArrange(out int firstRoot, out int rootCount);
        ResetPassScratch();
        try
        {
            PrepareFromBuilder(builderNodes, firstRoot, rootCount, "", parentIndex: -1, depth: 0, columnWidthChain: true);
            return FinishArrange(width, height, deltaTime);
        }
        finally
        {
            ClearPassScratch();
        }
    }

    private void ResetPassScratch()
    {
        usedIdsScratch.Clear();
        usedIdsScratch.Add(1);
        preparedNodesScratch.Clear();
        rootIndicesScratch.Clear();
        deferredWrappedScratch.Clear();
        paintOrderNodesScratch.Clear();
        paintStepsScratch.Clear();
    }

    private void ClearPassScratch()
    {
        usedIdsScratch.Clear();
        preparedNodesScratch.Clear();
        rootIndicesScratch.Clear();
        deferredWrappedScratch.Clear();
        wrappedHeightsScratch.Clear();
        paintOrderNodesScratch.Clear();
        paintStepsScratch.Clear();
        pendingFloatingScratch.Clear();
        roundFloatingScratch.Clear();
        initialWidthsScratch.Clear();
    }

    private ElementFrame FinishArrange(float width, float height, float deltaTime)
    {
        BuildPaintOrder();

        if (deferredWrappedScratch.Count == 0)
        {
            RunClayPass(width, height, wrappedHeights: null, deltaTime);
            List<ArrangedElement> elements = CollectGeometry();
            return ResolveAspects(width, height, elements);
        }

        // Pass 1 resolves wrapped widths without advancing transitions.
        RunClayPass(width, height, wrappedHeights: null, deltaTime: 0f);

        // Capture Pass 1 widths by node index without allocating an intermediate ElementFrame.
        initialWidthsScratch.Clear();
        int nodeCount = preparedNodesScratch.Count;
        if (initialWidthsScratch.Capacity < nodeCount)
        {
            initialWidthsScratch.Capacity = nodeCount;
        }

        Span<PreparedNode> nodes = CollectionsMarshal.AsSpan(preparedNodesScratch);
        for (int i = 0; i < nodeCount; i++)
        {
            ElementData data = context.GetElementData(nodes[i].Id.Id);
            if (!data.Found)
            {
                throw new InvalidOperationException($"Clay returned no geometry for element {nodes[i].Id.Id}.");
            }

            initialWidthsScratch.Add(data.BoundingBox.Width);
        }

        // No Clay pass is open while calling the application's measurer.
        wrappedHeightsScratch.Clear();
        for (int index = 0; index < deferredWrappedScratch.Count; index++)
        {
            int nodeIndex = deferredWrappedScratch[index];
            ref readonly PreparedNode node = ref nodes[nodeIndex];
            ElementText label = node.Options.Text!.Value;
            float contentWidth = initialWidthsScratch[nodeIndex] - 2 * node.Options.Layout.Padding;
            Positive(contentWidth, "wrapped content width");
            TextSize measured =
                ((ITextLayoutMeasurer)text).Measure(label.Content, label.Style, TextShape.WrappedTo(contentWidth), label.Runs);
            NonNegative(measured.Width, "measured width");
            NonNegative(measured.Height, "measured height");
            float outerHeight = measured.Height + 2 * node.Options.Layout.Padding;
            NonNegative(outerHeight, "measured outer height");
            wrappedHeightsScratch.Add(node.Id.Id, outerHeight);
        }

        RunClayPass(width, height, wrappedHeightsScratch, deltaTime);
        List<ArrangedElement> finalElements = CollectGeometry();

        for (int index = 0; index < paintOrderNodesScratch.Count; index++)
        {
            int nodeIndex = paintOrderNodesScratch[index];
            ArrangedElement element = finalElements[index];
            if (element.Options.Text is { Wrap: true } &&
                (element.Options.Layout.Width.Mode is ElementSizeMode.Fit or ElementSizeMode.Grow) &&
                element.Bounds.Width != initialWidthsScratch[nodeIndex])
            {
                throw new InvalidOperationException(
                    "Wrapped text changed width after height measurement; this layout requires unsupported width/height negotiation.");
            }
        }

        return ResolveAspects(width, height, finalElements);
    }

    private void RunClayPass(float width, float height, Dictionary<uint, float>? wrappedHeights, float deltaTime)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        layoutError = null;
        context.LayoutDimensions = new(width, height);
        // Geometry-only use keeps no scroll state between passes; transition state persists in the context.
        context.ClearScrollContainers();

        context.BeginLayout();
        using (context.Element(new ClayElementId(1, 0, 1, null), new()
               {
                   Layout = new()
                   {
                       Sizing = new(SizingAxis.Fixed(width), SizingAxis.Fixed(height)),
                       LayoutDirection = LayoutDirection.TopToBottom
                   }
               }))
        {
            for (int i = 0; i < rootIndicesScratch.Count; i++)
            {
                Emit(rootIndicesScratch[i], wrappedHeights);
            }
        }

        // Clay paint output is deliberately ignored.
        context.EndLayout(deltaTime);
        ThrowLayoutError();
        HasActiveTransitions = context.HasActiveTransitions;
    }

    internal void TrimPathCaches()
    {
        namedPathCache.Clear();
        anonPathCache.Clear();
        singleClipCache.Clear();
    }

    /// <summary>Releases the adapter. Later calls to arrange throw <see cref="ObjectDisposedException"/>.</summary>
    /// <exception cref="InvalidOperationException">Called on a thread other than the one that created the adapter.</exception>
    public void Dispose()
    {
        CheckThread();
        disposed = true;
    }

    private void Prepare(IReadOnlyList<ElementDescription> nodes, string parentPath, int parentIndex,
        int depth, bool columnWidthChain)
    {
        if (depth > 64)
        {
            throw new ArgumentException(
                "Layout supports at most 64 levels of nesting; flatten the description.");
        }

        int count = nodes.Count;
        if (count == 0)
        {
            return;
        }

        HashSet<string>? siblingSet = count > 16 ? RentSiblingSet() : null;
        try
        {
            for (int index = 0; index < count; index++)
            {
                ElementDescription node = nodes[index];
                if (node.Id is { } name)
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
                            if (string.Equals(nodes[prior].Id, name, StringComparison.Ordinal))
                            {
                                throw new ArgumentException("Element IDs must be non-empty and unique among siblings.");
                            }
                        }
                    }
                }

                int nodeIndex = PrepareSingleNode(
                    node.Id,
                    node.Options,
                    hasChildren: node.Children.Count != 0,
                    parentPath,
                    index,
                    parentIndex,
                    columnWidthChain,
                    out string path,
                    out bool childColumnWidthChain);

                if (node.Children.Count > 0)
                {
                    Prepare(node.Children, path, nodeIndex, depth + 1, childColumnWidthChain);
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

    private void PrepareFromBuilder(
        ReadOnlySpan<UiBuilder.NodeEntry> builderNodes,
        int firstIndex,
        int count,
        string parentPath,
        int parentIndex,
        int depth,
        bool columnWidthChain)
    {
        if (depth > 64)
        {
            throw new ArgumentException("The layout trial supports at most 64 levels of nesting.");
        }

        if (count == 0)
        {
            return;
        }

        int current = firstIndex;
        for (int index = 0; index < count; index++)
        {
            ref readonly UiBuilder.NodeEntry entry = ref builderNodes[current];
            int nodeIndex = PrepareSingleNode(
                entry.Id,
                entry.Options,
                hasChildren: entry.ChildCount != 0,
                parentPath,
                index,
                parentIndex,
                columnWidthChain,
                out string path,
                out bool childColumnWidthChain);

            if (entry.ChildCount > 0)
            {
                PrepareFromBuilder(builderNodes, entry.FirstChild, entry.ChildCount, path, nodeIndex, depth + 1,
                    childColumnWidthChain);
            }

            current = entry.NextSibling;
        }
    }

    private int PrepareSingleNode(
        string? localId,
        ElementOptions options,
        bool hasChildren,
        string parentPath,
        int siblingIndex,
        int parentIndex,
        bool columnWidthChain,
        out string path,
        out bool childColumnWidthChain)
    {
        path = ResolvePath(parentPath, localId, siblingIndex);
        ClayElementId clayId = ReserveId(path);
        if (preparedNodesScratch.Count + 1 > maxAuthoredElements)
        {
            throw new ArgumentException(
                $"This description has more than {maxAuthoredElements} authored elements, the most LayoutCapacity.{Capacity} allows. " +
                "Pass a larger LayoutCapacity, or LayoutCapacity.Unlimited (WindowsUiHostOptions.LayoutCapacity, or the " +
                "ClayLayoutAdapter constructor), or describe only the visible part of a long list.");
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

        ushort padding = IntegralSpacing(layout.Padding, "padding");
        ushort gap = IntegralSpacing(layout.Gap, "gap");
        if (!Enum.IsDefined(layout.Direction))
        {
            throw new ArgumentException("Unknown element layout direction.");
        }

        TextSize? measured = null;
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

                if (layout.Width.Mode != ElementSizeMode.Fixed && !columnWidthChain)
                {
                    throw new NotSupportedException(
                        "Wrapped Fit/Grow text currently requires every ancestor to be a column with Fixed or Grow width.");
                }

                if (text is not ITextLayoutMeasurer shaped)
                {
                    throw new NotSupportedException(
                        "Wrapped text requires an ITextLayoutMeasurer using the drawing backend's wrapping rules.");
                }

                if (layout.Width.Mode == ElementSizeMode.Fixed)
                {
                    float contentWidth = layout.Width.Value - 2 * padding;
                    Positive(contentWidth, "wrapped content width");
                    measured = shaped.Measure(label.Content, label.Style, TextShape.WrappedTo(contentWidth), label.Runs);
                }
                else if (layout.Width.Mode == ElementSizeMode.Fit)
                {
                    // Preferred width comes from the whole unwrapped text, not Clay word fragments.
                    measured = text.Measure(label.Content, label.Style, label.Runs);
                }
                else
                {
                    // Width comes from Clay first; the second pass supplies the measured height.
                    measured = new(0, 0);
                }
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

        bool hasMeasurement = false;
        ClayElementId measurementId = default;
        float measurementWidth = 0f;
        if (measured is { } size && layout.Width.Mode == ElementSizeMode.Fit)
        {
            hasMeasurement = true;
            measurementId = ReserveSuffixedId(path, MeasureWidthSuffix);
            measurementWidth = size.Width;
        }

        if (options.Clip is { } scroll)
        {
            Finite(scroll.OffsetX, "clip offset");
            Finite(scroll.OffsetY, "clip offset");
        }

        if (options.Floating is { } floating)
        {
            Finite(floating.OffsetX, "floating offset");
            Finite(floating.OffsetY, "floating offset");
            if (!Enum.IsDefined(floating.AttachTo) || !Enum.IsDefined(floating.ElementPoint) || !Enum.IsDefined(floating.ParentPoint))
            {
                throw new ArgumentException("Unknown floating attachment or anchor.");
            }
        }

        ElementDeclaration declaration = new()
        {
            Floating = options.Floating is { } lifted ? Floating(lifted) : default,
            Clip = new()
            {
                Horizontal = options.Clip is { Horizontal: true },
                Vertical = options.Clip is { Vertical: true },
                // Clay adds ChildOffset to every child's position; a scroll offset moves the children the other way.
                // An offset on an axis that isn't clipped is ignored, so content can't be moved out of view unclipped.
                ChildOffset = new(
                    options.Clip is { Horizontal: true, OffsetX: var offsetX } ? -offsetX : 0,
                    options.Clip is { Vertical: true, OffsetY: var offsetY } ? -offsetY : 0)
            },
            Layout = new()
            {
                // Fit text: the fixed measurement child gives the preferred width, and FitShrink lets the label
                // shrink below it (to 0) for ellipsis/wrapping. This replaced a horizontal clip per label.
                Sizing = new(hasMeasurement ? SizingAxis.FitShrink() : Axis(layout.Width, null),
                    Axis(layout.Height, measured?.Height + 2 * padding)),
                Padding = Padding.All(padding),
                ChildGap = gap,
                LayoutDirection = layout.Direction == ElementDirection.Row
                    ? LayoutDirection.LeftToRight
                    : LayoutDirection.TopToBottom
            }
        };

        int nodeIndex = preparedNodesScratch.Count;
        preparedNodesScratch.Add(new PreparedNode
        {
            Id = clayId,
            Path = path,
            LocalId = localId,
            Options = options,
            Declaration = declaration,
            MeasurementId = measurementId,
            MeasurementWidth = measurementWidth,
            HasMeasurement = hasMeasurement,
            FirstChild = -1,
            LastChild = -1,
            NextSibling = -1,
            ArrangedIndex = -1,
            ClipAncestors = Array.Empty<string>()
        });

        if (parentIndex >= 0)
        {
            Span<PreparedNode> span = CollectionsMarshal.AsSpan(preparedNodesScratch);
            ref PreparedNode parent = ref span[parentIndex];
            if (parent.FirstChild < 0)
            {
                parent.FirstChild = nodeIndex;
            }
            else
            {
                span[parent.LastChild].NextSibling = nodeIndex;
            }

            parent.LastChild = nodeIndex;
        }
        else
        {
            rootIndicesScratch.Add(nodeIndex);
        }

        if (options.Text is { Wrap: true } && layout.Width.Mode != ElementSizeMode.Fixed)
        {
            deferredWrappedScratch.Add(nodeIndex);
        }

        childColumnWidthChain = columnWidthChain && layout.Direction == ElementDirection.Column &&
                                layout.Width.Mode is ElementSizeMode.Fixed or ElementSizeMode.Grow;
        return nodeIndex;
    }

    private void Emit(int nodeIndex, Dictionary<uint, float>? wrappedHeights)
    {
        PreparedNode node = preparedNodesScratch[nodeIndex];
        ElementDeclaration declaration = node.Declaration;
        if (node.Options.Layout.Height.Mode == ElementSizeMode.Fit &&
            wrappedHeights is not null && wrappedHeights.TryGetValue(node.Id.Id, out float height))
        {
            declaration.Layout.Sizing.Height = SizingAxis.Fixed(height);
        }

        using (context.Element(node.Id, declaration))
        {
            if (node.HasMeasurement)
            {
                // Internal box only: no strings, text shaping, paint, or managed hit target.
                using (context.Element(node.MeasurementId, new()
                       {
                           Layout = new()
                           {
                               Sizing = new(SizingAxis.Fixed(node.MeasurementWidth), SizingAxis.Fixed(0))
                           }
                       }))
                {
                }
            }

            int childIndex = node.FirstChild;
            while (childIndex >= 0)
            {
                int next = preparedNodesScratch[childIndex].NextSibling;
                Emit(childIndex, wrappedHeights);
                childIndex = next;
            }
        }
    }

    private List<ArrangedElement> CollectGeometry()
    {
        for (int i = 0; i < rootIndicesScratch.Count; i++)
        {
            AssignClipAncestors(rootIndicesScratch[i], Array.Empty<string>());
        }

        int count = paintOrderNodesScratch.Count;
        var elements = new List<ArrangedElement>(count);
        Span<PreparedNode> nodes = CollectionsMarshal.AsSpan(preparedNodesScratch);
        for (int i = 0; i < count; i++)
        {
            int nodeIndex = paintOrderNodesScratch[i];
            ref PreparedNode node = ref nodes[nodeIndex];
            ElementData data = context.GetElementData(node.Id.Id);
            if (!data.Found)
            {
                throw new InvalidOperationException($"Clay returned no geometry for element {node.Id.Id}.");
            }

            BoundingBox box = data.BoundingBox;
            node.ArrangedIndex = elements.Count;
            elements.Add(new(node.Path, node.LocalId, new DrawRect(box.X, box.Y, box.Width, box.Height), node.Options)
            {
                ClipAncestors = node.ClipAncestors
            });
        }

        return elements;
    }

    private ElementFrame ResolveAspects(float width, float height, List<ArrangedElement> elements)
    {
        var commands = new List<DrawCommand>(elements.Count * 2);
        var commandSources = new List<DrawCommandSource>(elements.Count * 2);
        Span<PreparedNode> nodes = CollectionsMarshal.AsSpan(preparedNodesScratch);
        ReadOnlySpan<PaintStep> steps = CollectionsMarshal.AsSpan(paintStepsScratch);

        if (isDefaultAspectRenderer)
        {
            for (int i = 0; i < steps.Length; i++)
            {
                PaintStep step = steps[i];
                ref readonly PreparedNode node = ref nodes[step.NodeIndex];
                ArrangedElement element = elements[node.ArrangedIndex];
                ElementOptions options = node.Options;
                string path = node.Path;

                if (!step.IsExit)
                {
                    if (options.Background is { } background)
                    {
                        commands.Add(new RoundedRectangleCommand(element.Bounds, background.Radius, background.Color));
                        commandSources.Add(new(path));
                    }

                    if (options.SharedTexture is { } sharedTexture)
                    {
                        commands.Add(new SharedTextureCommand(element.Bounds, sharedTexture.Texture));
                        commandSources.Add(new(path));
                    }
                    else if (options.Image is { } image)
                    {
                        commands.Add(new ImageCommand(element.Bounds, image.Image));
                        commandSources.Add(new(path));
                    }

                    if (options.EditableText is { } editor)
                    {
                        commands.Add(new TextEditorCommand(element.Bounds, editor));
                        commandSources.Add(new(path));
                    }
                    else if (options.Text is { } textOption)
                    {
                        float padding = options.Layout.Padding;
                        DrawRect bounds = element.Bounds;
                        commands.Add(new TextBoxCommand(textOption.Content, textOption.Style,
                            new(bounds.X + padding, bounds.Y + padding,
                                Math.Max(0, bounds.Width - 2 * padding), Math.Max(0, bounds.Height - 2 * padding)),
                            textOption.Wrap, textOption.Color, textOption.CacheBitmap && textOption.Runs is null, textOption.Runs));
                        commandSources.Add(new(path));
                    }

                    if (options.Clip is not null)
                    {
                        // Its children are drawn inside its bounds; its own border, drawn on exit, is not cut.
                        commands.Add(new PushClipCommand(element.Bounds));
                        commandSources.Add(new(path));
                    }
                }
                else
                {
                    if (options.Clip is not null)
                    {
                        commands.Add(SharedPopClip);
                        commandSources.Add(new(path));
                    }

                    if (options.Border is { Width: > 0 } border)
                    {
                        commands.Add(new RoundedBorderCommand(element.Bounds, border.Radius, border.Width, border.Color));
                        commandSources.Add(new(path));
                    }
                }
            }
        }
        else
        {
            for (int i = 0; i < steps.Length; i++)
            {
                PaintStep step = steps[i];
                ref readonly PreparedNode node = ref nodes[step.NodeIndex];
                ArrangedElement element = elements[node.ArrangedIndex];
                string path = node.Path;

                if (!step.IsExit)
                {
                    AppendCommands(aspectRenderer.CreateBackgroundCommands(element), path, commands, commandSources);
                    AppendCommands(aspectRenderer.CreateUnderlayCommands(element), path, commands, commandSources);
                    AppendCommands(aspectRenderer.CreateTextCommands(element), path, commands, commandSources);
                    if (node.Options.Clip is not null)
                    {
                        commands.Add(new PushClipCommand(element.Bounds));
                        commandSources.Add(new(path));
                    }
                }
                else
                {
                    if (node.Options.Clip is not null)
                    {
                        commands.Add(SharedPopClip);
                        commandSources.Add(new(path));
                    }

                    AppendCommands(aspectRenderer.CreateBorderCommands(element), path, commands, commandSources);
                    AppendCommands(aspectRenderer.CreateOverlayCommands(element), path, commands, commandSources);
                }
            }
        }

        return new ElementFrame(new(0, 0, width, height), commands.AsReadOnly(), elements.AsReadOnly())
        {
            CommandSources = commandSources.AsReadOnly()
        };
    }

    private static void AppendCommands(IReadOnlyList<DrawCommand> aspectCommands, string elementPath,
        List<DrawCommand> commands, List<DrawCommandSource> commandSources)
    {
        ArgumentNullException.ThrowIfNull(aspectCommands);
        for (int index = 0; index < aspectCommands.Count; index++)
        {
            DrawCommand command = aspectCommands[index];
            ArgumentNullException.ThrowIfNull(command);
            commands.Add(command);
            commandSources.Add(new(elementPath));
        }
    }

    /// <summary>
    /// Records, in tree order, the clipping ancestors each element is drawn inside. A floating element is painted
    /// after its ancestors' clips have closed, so it starts afresh. Siblings share one list; nothing is allocated
    /// for a tree without clips.
    /// </summary>
    private void AssignClipAncestors(int nodeIndex, IReadOnlyList<string> inherited)
    {
        Span<PreparedNode> nodes = CollectionsMarshal.AsSpan(preparedNodesScratch);
        ref PreparedNode node = ref nodes[nodeIndex];
        IReadOnlyList<string> own = node.Options.Floating is not null ? Array.Empty<string>() : inherited;
        node.ClipAncestors = own;

        int childIndex = node.FirstChild;
        if (childIndex < 0)
        {
            return;
        }

        IReadOnlyList<string> forChildren = own;
        if (node.Options.Clip is not null)
        {
            if (own.Count == 0)
            {
                forChildren = GetOrAddSingleClip(node.Path);
            }
            else
            {
                string[] extended = new string[own.Count + 1];
                for (int index = 0; index < own.Count; index++)
                {
                    extended[index] = own[index];
                }

                extended[^1] = node.Path;
                forChildren = Array.AsReadOnly(extended);
            }
        }

        while (childIndex >= 0)
        {
            int next = preparedNodesScratch[childIndex].NextSibling;
            AssignClipAncestors(childIndex, forChildren);
            childIndex = next;
        }
    }

    /// <summary>
    /// Visits elements in paint order: tree order, except that a floating subtree is lifted out of it and visited after
    /// everything not floating, floating subtrees in ascending z-index (ties keep tree order); one floating inside
    /// another is visited after that round.
    /// </summary>
    private void BuildPaintOrder()
    {
        pendingFloatingScratch.Clear();
        roundFloatingScratch.Clear();

        for (int i = 0; i < rootIndicesScratch.Count; i++)
        {
            int rootIndex = rootIndicesScratch[i];
            if (preparedNodesScratch[rootIndex].Options.Floating is not null)
            {
                pendingFloatingScratch.Add(rootIndex);
            }
            else
            {
                WalkPaintOrder(rootIndex, pendingFloatingScratch);
            }
        }

        while (pendingFloatingScratch.Count > 0)
        {
            roundFloatingScratch.Clear();
            for (int i = 0; i < pendingFloatingScratch.Count; i++)
            {
                roundFloatingScratch.Add(pendingFloatingScratch[i]);
            }

            pendingFloatingScratch.Clear();

            // Stable insertion sort preserves tree order on equal z-indexes without LINQ allocations.
            for (int i = 1; i < roundFloatingScratch.Count; i++)
            {
                int current = roundFloatingScratch[i];
                short currentZ = preparedNodesScratch[current].Options.Floating!.Value.ZIndex;
                int j = i - 1;
                while (j >= 0 && preparedNodesScratch[roundFloatingScratch[j]].Options.Floating!.Value.ZIndex > currentZ)
                {
                    roundFloatingScratch[j + 1] = roundFloatingScratch[j];
                    j--;
                }

                roundFloatingScratch[j + 1] = current;
            }

            for (int i = 0; i < roundFloatingScratch.Count; i++)
            {
                WalkPaintOrder(roundFloatingScratch[i], pendingFloatingScratch);
            }
        }
    }

    private void WalkPaintOrder(int nodeIndex, List<int> lifted)
    {
        paintOrderNodesScratch.Add(nodeIndex);
        paintStepsScratch.Add(new PaintStep(nodeIndex, IsExit: false));

        int childIndex = preparedNodesScratch[nodeIndex].FirstChild;
        while (childIndex >= 0)
        {
            int next = preparedNodesScratch[childIndex].NextSibling;
            if (preparedNodesScratch[childIndex].Options.Floating is not null)
            {
                lifted.Add(childIndex);
            }
            else
            {
                WalkPaintOrder(childIndex, lifted);
            }

            childIndex = next;
        }

        paintStepsScratch.Add(new PaintStep(nodeIndex, IsExit: true));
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

    private IReadOnlyList<string> GetOrAddSingleClip(string clipPath)
    {
        if (singleClipCache.TryGetValue(clipPath, out IReadOnlyList<string>? cached))
        {
            return cached;
        }

        if (singleClipCache.Count >= MaxCachedSingleClips)
        {
            singleClipCache.Clear();
        }

        IReadOnlyList<string> created = Array.AsReadOnly([clipPath]);
        singleClipCache.Add(clipPath, created);
        return created;
    }

    private HashSet<string> RentSiblingSet()
    {
        if (siblingSetPool.Count > 0)
        {
            return siblingSetPool.Pop();
        }

        return new HashSet<string>(StringComparer.Ordinal);
    }

    private void ReturnSiblingSet(HashSet<string> set)
    {
        set.Clear();
        siblingSetPool.Push(set);
    }

    private static FloatingElementConfig Floating(ElementFloating floating) => new()
    {
        Offset = new(floating.OffsetX, floating.OffsetY),
        ZIndex = floating.ZIndex,
        AttachPoints = new((FloatingAttachPointType)floating.ElementPoint, (FloatingAttachPointType)floating.ParentPoint),
        PointerCaptureMode = floating.CapturesPointer ? PointerCaptureMode.Capture : PointerCaptureMode.Passthrough,
        AttachTo = floating.AttachTo == FloatingAttach.Root ? FloatingAttachToElement.Root : FloatingAttachToElement.Parent
    };

    private static void Finite(float value, string name)
    {
        if (!float.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(name, "Expected a finite logical offset.");
        }
    }

    private static SizingAxis Axis(ElementSize size, float? intrinsic)
    {
        if (size.Mode == ElementSizeMode.Fixed)
        {
            NonNegative(size.Value, "fixed size");
            return SizingAxis.Fixed(size.Value);
        }

        return size.Mode switch
        {
            ElementSizeMode.Grow => SizingAxis.Grow(),
            // Text height is measured; intrinsic width comes from the measurement child instead.
            ElementSizeMode.Fit => intrinsic is { } value ? SizingAxis.Fixed(value) : SizingAxis.Fit(0, 0),
            _ => throw new ArgumentException("Unknown element sizing mode.")
        };
    }

    private static ushort IntegralSpacing(float value, string name)
    {
        NonNegative(value, name);
        if (value > ushort.MaxValue || value != MathF.Truncate(value))
        {
            throw new ArgumentOutOfRangeException(name,
                "Clay padding and gaps require whole DIPs in 0..65535; fractional spacing is not rounded silently.");
        }

        return (ushort)value;
    }

    private static void Positive(float value, string name)
    {
        if (!float.IsFinite(value) || value <= 0)
        {
            throw new ArgumentOutOfRangeException(name, "Expected a finite positive logical size.");
        }
    }

    private static void NonNegative(float value, string name)
    {
        if (!float.IsFinite(value) || value < 0)
        {
            throw new ArgumentOutOfRangeException(name, "Expected a finite non-negative logical size.");
        }
    }

    private void CheckThread()
    {
        if (Environment.CurrentManagedThreadId != owningThread)
        {
            throw new InvalidOperationException("Use and dispose the layout adapter on its owning UI thread.");
        }
    }

    private void ThrowLayoutError()
    {
        if (layoutError is { } error)
        {
            throw new InvalidOperationException(
                $"Clay layout failed: {error.ErrorType}: {error.ErrorText} This is a ScratchGround.Ui bug or an unsupported layout: " +
                "please report the description that caused it.");
        }
    }

    // Length-prefixed path segments separate names containing '/' and anonymous nodes. Detect
    // hash collisions per pass rather than silently aliasing two boxes. Labels never enter Clay strings.
    private static uint Hash(string path)
    {
        uint result = 2166136261;
        for (int i = 0; i < path.Length; i++)
        {
            result = unchecked((result ^ path[i]) * 16777619);
        }

        return result;
    }

    private static uint HashSuffixed(string path, string suffix)
    {
        uint result = Hash(path);
        for (int i = 0; i < suffix.Length; i++)
        {
            result = unchecked((result ^ suffix[i]) * 16777619);
        }

        return result;
    }

    private ClayElementId ReserveId(string path)
    {
        uint id = Hash(path);
        if (id == 0 || !usedIdsScratch.Add(id))
        {
            throw new ArgumentException($"Clay ID collision for '{path}'. Choose a different element ID.");
        }

        return new(id, 0, id, null);
    }

    private ClayElementId ReserveSuffixedId(string path, string suffix)
    {
        uint id = HashSuffixed(path, suffix);
        if (id == 0 || !usedIdsScratch.Add(id))
        {
            throw new ArgumentException($"Clay ID collision for '{path + suffix}'. Choose a different element ID.");
        }

        return new(id, 0, id, null);
    }

    private readonly record struct PaintStep(int NodeIndex, bool IsExit);

    private struct PreparedNode
    {
        public ClayElementId Id;
        public string Path;
        public string? LocalId;
        public ElementOptions Options;
        public ElementDeclaration Declaration;
        public ClayElementId MeasurementId;
        public float MeasurementWidth;
        public bool HasMeasurement;
        public int FirstChild;
        public int LastChild;
        public int NextSibling;
        public int ArrangedIndex;
        public IReadOnlyList<string> ClipAncestors;
    }
}