namespace ScratchGround;

/// <summary>
/// An optional limit on how many elements one description may hold. <see cref="Unlimited"/>, the default, sets none.
/// </summary>
/// <remarks>
/// Layout has no element limit of its own; the tiers are left from the native Clay binding, whose fixed memory arena
/// they sized. Choose one only to catch a runaway description early: every element opened with
/// <see cref="UiBuilder.OpenElement"/> counts, anonymous ones included, and a description with more elements than the
/// tier allows makes <see cref="UiLayout.Arrange(IReadOnlyList{ElementDescription}, float, float)"/> throw
/// <see cref="ArgumentException"/>. Set it for a host window with <c>WindowsUiHostOptions.LayoutCapacity</c>, or pass
/// it to the <see cref="UiLayout"/> constructor. Long lists still cost time per element: describe only the visible
/// rows.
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
    /// <summary>No limit. The default for <see cref="UiLayout"/> and <c>WindowsUiHostOptions</c>.</summary>
    Unlimited
}

/// <summary>
/// Lays out element descriptions into an <see cref="ElementFrame"/> with no host: element bounds in logical units
/// (DIPs) and the drawing commands for their backgrounds, text, images, clips and borders.
/// </summary>
/// <remarks>
/// <para>A platform host (<c>WindowsUiHost</c> on Windows, <c>BrowserUiHost</c> in the browser) lays out its own
/// frames; create one of these to lay out descriptions outside a host, for example in tests, in a design tool, or for
/// offscreen drawing. It runs the same stages a host frame runs: it builds the layout tree from the description, sizes
/// and places every element in ScratchGround's own layout pass (its rules come from Clay), and paints the result into
/// drawing commands.</para>
/// <para>Text is measured whole by the <see cref="ITextMeasurer"/> you pass in, which must measure the way the
/// renderer draws.</para>
/// <para>A layout is tied to the thread that created it: arrange and dispose it on that thread only.</para>
/// <para>Layout validates each description and throws rather than drawing something wrong. Most of those mistakes
/// are reported at build time by the ScratchGround.Ui analyzer as rules SGUI001 to SGUI007; see
/// <see cref="Arrange(IReadOnlyList{ElementDescription}, float, float)"/> for the full list.</para>
/// </remarks>
public sealed class UiLayout : IDisposable
{
    private readonly int owningThread = Environment.CurrentManagedThreadId;
    private readonly ITextMeasurer text;
    private readonly LayoutTree tree;
    private readonly LayoutPass pass = new();
    private readonly FramePainter painter;
    private readonly List<float> firstWidths = [];
    private bool disposed;

    /// <summary>Creates a layout tied to the calling thread.</summary>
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
    public UiLayout(ITextMeasurer text, ElementAspectRenderer? aspectRenderer = null,
        LayoutCapacity capacity = LayoutCapacity.Unlimited)
    {
        ArgumentNullException.ThrowIfNull(text);
        this.text = text;
        Capacity = capacity;
        tree = new LayoutTree(text, capacity, ResolveCapacity(capacity));
        painter = new FramePainter(aspectRenderer);
    }

    /// <summary>The element limit this layout was created with; <see cref="LayoutCapacity.Unlimited"/> by default.</summary>
    public LayoutCapacity Capacity { get; }

    /// <summary>
    /// How many shrink or grow steps the last pass stopped because they changed nothing (a child with a negative
    /// size). Clay would repeat such a step forever.
    /// </summary>
    internal int StalledStepCount => pass.StalledStepCount;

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
    /// <see cref="Arrange(IReadOnlyList{ElementDescription}, float, float)"/>.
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
    /// The returned frame is resting geometry; map it with <see cref="ElementPresentation"/> to animate it. The
    /// exceptions below are what goes wrong at runtime; the build analyzer reports most of them earlier as the rule
    /// named.
    /// </remarks>
    /// <param name="roots">The root elements, usually from <see cref="UiBuilder.Complete"/>.</param>
    /// <param name="width">The viewport width in logical units (DIPs); finite and above 0.</param>
    /// <param name="height">The viewport height in logical units (DIPs); finite and above 0.</param>
    /// <returns>The arranged frame: viewport, elements in paint order and drawing commands.</returns>
    /// <example>
    /// <code>
    /// using var layout = new UiLayout(measurer);
    /// ElementFrame frame = layout.Arrange(ui.Complete(), width: 800, height: 600);
    ///
    /// // Later, on a pointer press at (x, y) in logical units:
    /// if (frame.HitTest(x, y)?.Options.Interaction is { } hit)
    /// {
    ///     Run(hit.Command);
    /// }
    /// </code>
    /// </example>
    /// <exception cref="InvalidOperationException">
    /// Called on a thread other than the one that created the layout; or wrapped Fit/Grow text came out a different
    /// width once its height was measured (keep wrapped text out of layouts whose widths depend on its height).
    /// </exception>
    /// <exception cref="ObjectDisposedException">The layout has been disposed.</exception>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="roots"/> is null, or the aspect renderer returned a null list or command.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="width"/> or <paramref name="height"/> is not finite or not above 0; or an element has padding
    /// or gap that is negative, fractional or over 65535 (rule SGUI005); a Fixed size, border width or radius, or
    /// interaction radius that is negative or not finite (rule SGUI007); a clip or floating offset that is not finite
    /// (rule SGUI007); wrapped text whose width is not larger than twice its padding (rule SGUI005 for Fixed widths);
    /// or the text measurer returned a negative or non-finite size.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The description holds more elements than <see cref="Capacity"/> allows; nests more than 64 levels deep; has an
    /// empty or duplicate sibling id (rule SGUI004); has an interactive element without a named id or with an empty
    /// action (rule SGUI003); or uses an undefined direction, size mode, anchor or attachment value.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// An element with text has children (rule SGUI002); wrapped Fit or Grow text has an ancestor that is not a
    /// Column with a Fixed or Grow width (rule SGUI001); or the description has wrapped text and the measurer is not
    /// an <see cref="ITextLayoutMeasurer"/>.
    /// </exception>
    public ElementFrame Arrange(IReadOnlyList<ElementDescription> roots, float width, float height)
    {
        CheckThread();
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(roots);
        LayoutTree.Positive(width, nameof(width));
        LayoutTree.Positive(height, nameof(height));

        try
        {
            tree.Build(roots, width, height);
            return Finish(width, height);
        }
        finally
        {
            tree.Clear();
        }
    }

    /// <summary>
    /// Completes <paramref name="builder"/> and lays it out straight from its internal node buffer, without building
    /// an <see cref="ElementDescription"/> snapshot tree first. It throws in the same cases as
    /// <see cref="Arrange(IReadOnlyList{ElementDescription}, float, float)"/>.
    /// </summary>
    /// <param name="builder">The builder holding the description; it is completed by this call.</param>
    /// <param name="width">The viewport width in logical units (DIPs); finite and above 0.</param>
    /// <param name="height">The viewport height in logical units (DIPs); finite and above 0.</param>
    /// <returns>The arranged frame: viewport, elements in paint order and drawing commands.</returns>
    public ElementFrame Arrange(UiBuilder builder, float width, float height)
    {
        CheckThread();
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(builder);
        LayoutTree.Positive(width, nameof(width));
        LayoutTree.Positive(height, nameof(height));

        ReadOnlySpan<UiBuilder.NodeEntry> builderNodes = builder.BeginDirectArrange(out int firstRoot, out int rootCount);
        try
        {
            tree.Build(builderNodes, firstRoot, rootCount, width, height);
            return Finish(width, height);
        }
        finally
        {
            tree.Clear();
        }
    }

    /// <summary>Releases the layout. Later calls to arrange throw <see cref="ObjectDisposedException"/>.</summary>
    /// <exception cref="InvalidOperationException">Called on a thread other than the one that created the layout.</exception>
    public void Dispose()
    {
        CheckThread();
        disposed = true;
    }

    /// <summary>Drops the cached element paths and clip lists; safe to call when idle.</summary>
    internal void TrimCaches()
    {
        tree.TrimPathCaches();
        painter.TrimCaches();
    }

    private ElementFrame Finish(float width, float height)
    {
        painter.BuildPaintOrder(tree);
        pass.Run(tree);

        IReadOnlyList<int> deferred = tree.DeferredWrapped;
        if (deferred.Count == 0)
        {
            return painter.Paint(tree, width, height);
        }

        // Wrapped text whose width the pass decided: measure its height at that width, then lay out again with it.
        // No pass is running while the application's measurer is called.
        Span<LayoutNode> nodes = tree.NodeSpan;
        firstWidths.Clear();
        for (int index = 0; index < deferred.Count; index++)
        {
            firstWidths.Add(nodes[deferred[index]].Width);
        }

        for (int index = 0; index < deferred.Count; index++)
        {
            ref LayoutNode node = ref nodes[deferred[index]];
            ElementText label = node.Options.Text!.Value;
            float padding = node.Options.Layout.Padding;
            float contentWidth = node.Width - 2 * padding;
            LayoutTree.Positive(contentWidth, "wrapped content width");
            TextSize measured =
                ((ITextLayoutMeasurer)text).Measure(label.Content, label.Style, TextShape.WrappedTo(contentWidth), label.Runs);
            LayoutTree.NonNegative(measured.Width, "measured width");
            LayoutTree.NonNegative(measured.Height, "measured height");
            float outerHeight = measured.Height + 2 * padding;
            LayoutTree.NonNegative(outerHeight, "measured outer height");
            if (node.Options.Layout.Height.Mode == ElementSizeMode.Fit)
            {
                node.HeightRule = LayoutAxisRule.Fixed(outerHeight);
            }
        }

        pass.Run(tree);

        for (int index = 0; index < deferred.Count; index++)
        {
            ref LayoutNode node = ref nodes[deferred[index]];
            if (node.Width != firstWidths[index])
            {
                throw new InvalidOperationException(
                    "Wrapped text changed width after height measurement; this layout requires unsupported width/height negotiation.");
            }
        }

        return painter.Paint(tree, width, height);
    }

    private void CheckThread()
    {
        if (Environment.CurrentManagedThreadId != owningThread)
        {
            throw new InvalidOperationException("Use and dispose the layout on its owning UI thread.");
        }
    }
}
