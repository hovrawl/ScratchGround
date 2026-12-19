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
    private readonly int owningThread = Environment.CurrentManagedThreadId;
    private readonly ITextMeasurer text;
    private readonly ElementAspectRenderer aspectRenderer;
    private readonly int maxAuthoredElements;
    private readonly Dictionary<uint, string> identitiesScratch = [];
    private readonly List<Prepared> preparedScratch = [];
    private readonly PreparationBudget budgetScratch = new();
    private readonly Dictionary<string, ArrangedElement> elementsByPathScratch = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DrawRect> initialBoundsScratch = new(StringComparer.Ordinal);
    private readonly Dictionary<uint, float> wrappedHeightsScratch = [];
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

        // Validate and run application measurement before the Clay pass.
        identitiesScratch.Clear();
        identitiesScratch[1] = "viewport";
        preparedScratch.Clear();
        budgetScratch.Reset();
        try
        {
            Prepare(roots, "", preparedScratch, identitiesScratch, budgetScratch, depth: 0, columnWidthChain: true);
            if (budgetScratch.DeferredWrapped.Count == 0)
            {
                ElementFrame single = ArrangePrepared(preparedScratch, width, height, wrappedHeights: null, deltaTime);
                return ResolveAspects(preparedScratch, single);
            }

            // Pass 1 resolves wrapped widths without advancing transitions.
            ElementFrame initial = ArrangePrepared(preparedScratch, width, height, wrappedHeights: null, deltaTime: 0f);

            // No Clay pass is open while calling the application's measurer.
            initialBoundsScratch.Clear();
            for (int index = 0; index < initial.Elements.Count; index++)
            {
                ArrangedElement element = initial.Elements[index];
                initialBoundsScratch.Add(element.Path, element.Bounds);
            }

            wrappedHeightsScratch.Clear();
            for (int index = 0; index < budgetScratch.DeferredWrapped.Count; index++)
            {
                Prepared node = budgetScratch.DeferredWrapped[index];
                ElementText label = node.Options.Text!;
                float contentWidth = initialBoundsScratch[node.Path].Width - 2 * node.Options.Layout.Padding;
                Positive(contentWidth, "wrapped content width");
                TextSize measured =
                    ((ITextLayoutMeasurer)text).Measure(label.Content, label.Style, TextShape.WrappedTo(contentWidth), label.Runs);
                NonNegative(measured.Width, "measured width");
                NonNegative(measured.Height, "measured height");
                float outerHeight = measured.Height + 2 * node.Options.Layout.Padding;
                NonNegative(outerHeight, "measured outer height");
                wrappedHeightsScratch.Add(node.Id.Id, outerHeight);
            }

            ElementFrame final = ArrangePrepared(preparedScratch, width, height, wrappedHeightsScratch, deltaTime);
            for (int index = 0; index < final.Elements.Count; index++)
            {
                ArrangedElement element = final.Elements[index];
                if (element.Options.Text is { Wrap: true } &&
                    (element.Options.Layout.Width.Mode is ElementSizeMode.Fit or ElementSizeMode.Grow) &&
                    element.Bounds.Width != initialBoundsScratch[element.Path].Width)
                {
                    throw new InvalidOperationException(
                        "Wrapped text changed width after height measurement; this layout requires unsupported width/height negotiation.");
                }
            }

            return ResolveAspects(preparedScratch, final);
        }
        finally
        {
            identitiesScratch.Clear();
            preparedScratch.Clear();
            budgetScratch.Reset();
            elementsByPathScratch.Clear();
            initialBoundsScratch.Clear();
            wrappedHeightsScratch.Clear();
        }
    }

    private ElementFrame ArrangePrepared(List<Prepared> prepared, float width, float height,
        Dictionary<uint, float>? wrappedHeights, float deltaTime)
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
            foreach (Prepared root in prepared)
            {
                Emit(context, root, wrappedHeights);
            }
        }

        // Clay paint output is deliberately ignored.
        context.EndLayout(deltaTime);
        ThrowLayoutError();
        HasActiveTransitions = context.HasActiveTransitions;
        List<ArrangedElement> elements = [];
        CollectGeometry(context, prepared, elements);

        return new(new(0, 0, width, height), Array.Empty<DrawCommand>(), elements.AsReadOnly());
    }

    /// <summary>Releases the adapter. Later calls to arrange throw <see cref="ObjectDisposedException"/>.</summary>
    /// <exception cref="InvalidOperationException">Called on a thread other than the one that created the adapter.</exception>
    public void Dispose()
    {
        CheckThread();
        disposed = true;
    }

    private void Prepare(IReadOnlyList<ElementDescription> nodes, string parentPath, List<Prepared> target,
        Dictionary<uint, string> identities, PreparationBudget budget, int depth, bool columnWidthChain)
    {
        if (depth > 64)
        {
            throw new ArgumentException(
                "Layout supports at most 64 levels of nesting; flatten the description.");
        }

        HashSet<string> siblings = new(StringComparer.Ordinal);
        for (int index = 0; index < nodes.Count; index++)
        {
            ElementDescription node = nodes[index];
            if (node.Id is { } name && (string.IsNullOrWhiteSpace(name) || !siblings.Add(name)))
            {
                throw new ArgumentException("Element IDs must be non-empty and unique among siblings.");
            }

            string path = ElementPath.AppendElement(parentPath, node.Id, index);
            ClayElementId clayId = ReserveId(path, identities);
            if (++budget.AuthoredElements > maxAuthoredElements)
            {
                throw new ArgumentException(
                    $"This description has more than {maxAuthoredElements} authored elements, the most LayoutCapacity.{Capacity} allows. " +
                    "Pass a larger LayoutCapacity, or LayoutCapacity.Unlimited (WindowsUiHostOptions.LayoutCapacity, or the " +
                    "ClayLayoutAdapter constructor), or describe only the visible part of a long list.");
            }

            ElementOptions options = node.Options;
            ElementLayout layout = options.Layout;
            if (options.Border is { } border)
            {
                NonNegative(border.Width, "border width");
                NonNegative(border.Radius, "border radius");
            }

            if (options.Interaction is { } interaction)
            {
                if (node.Id is null || string.IsNullOrWhiteSpace(interaction.Action))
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
                if (node.Children.Count != 0)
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

            Measurement? measurement = null;
            if (measured is { } size && layout.Width.Mode == ElementSizeMode.Fit)
            {
                measurement = new(ReserveId(path + "/measure-width", identities), size.Width);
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
                    Sizing = new(measurement is not null ? SizingAxis.FitShrink() : Axis(layout.Width, null),
                        Axis(layout.Height, measured?.Height + 2 * padding)),
                    Padding = Padding.All(padding),
                    ChildGap = gap,
                    LayoutDirection = layout.Direction == ElementDirection.Row
                        ? LayoutDirection.LeftToRight
                        : LayoutDirection.TopToBottom
                }
            };
            List<Prepared> children = [];
            Prepare(node.Children, path, children, identities, budget, depth + 1,
                columnWidthChain && layout.Direction == ElementDirection.Column &&
                layout.Width.Mode is ElementSizeMode.Fixed or ElementSizeMode.Grow);
            Prepared prepared = new(clayId, path, node.Id, options, declaration, measurement, children);
            target.Add(prepared);
            if (options.Text is { Wrap: true } && layout.Width.Mode != ElementSizeMode.Fixed)
            {
                budget.DeferredWrapped.Add(prepared);
            }
        }
    }

    private static void Emit(ClayContext context, Prepared node, Dictionary<uint, float>? wrappedHeights)
    {
        ElementDeclaration declaration = node.Declaration;
        if (node.Options.Layout.Height.Mode == ElementSizeMode.Fit &&
            wrappedHeights is not null && wrappedHeights.TryGetValue(node.Id.Id, out float height))
        {
            declaration.Layout.Sizing.Height = SizingAxis.Fixed(height);
        }

        using (context.Element(node.Id, declaration))
        {
            if (node.Measurement is { } measurement)
            {
                // Internal box only: no strings, text shaping, paint, or managed hit target.
                using (context.Element(measurement.Id, new()
                       {
                           Layout = new()
                           {
                               Sizing = new(SizingAxis.Fixed(measurement.Width), SizingAxis.Fixed(0))
                           }
                       }))
                {
                }
            }

            foreach (Prepared child in node.Children)
            {
                Emit(context, child, wrappedHeights);
            }
        }
    }

    private ElementFrame ResolveAspects(IReadOnlyList<Prepared> prepared, ElementFrame frame)
    {
        elementsByPathScratch.Clear();
        for (int index = 0; index < frame.Elements.Count; index++)
        {
            ArrangedElement element = frame.Elements[index];
            elementsByPathScratch.Add(element.Path, element);
        }

        List<DrawCommand> commands = new(frame.Elements.Count * 2);
        List<DrawCommandSource> commandSources = new(frame.Elements.Count * 2);
        InPaintOrder(prepared,
            node =>
            {
                ArrangedElement element = elementsByPathScratch[node.Path];
                AppendCommands(aspectRenderer.CreateBackgroundCommands(element), node.Path, commands, commandSources);
                AppendCommands(aspectRenderer.CreateUnderlayCommands(element), node.Path, commands, commandSources);
                AppendCommands(aspectRenderer.CreateTextCommands(element), node.Path, commands, commandSources);
                if (node.Options.Clip is not null)
                {
                    // Its children are drawn inside its bounds; its own border, drawn on exit, is not cut.
                    commands.Add(new PushClipCommand(element.Bounds));
                    commandSources.Add(new(node.Path));
                }
            },
            node =>
            {
                ArrangedElement element = elementsByPathScratch[node.Path];
                if (node.Options.Clip is not null)
                {
                    commands.Add(new PopClipCommand());
                    commandSources.Add(new(node.Path));
                }

                AppendCommands(aspectRenderer.CreateBorderCommands(element), node.Path, commands, commandSources);
                AppendCommands(aspectRenderer.CreateOverlayCommands(element), node.Path, commands, commandSources);
            });

        return frame with
        {
            Commands = commands.AsReadOnly(),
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

    private static void CollectGeometry(ClayContext context, IReadOnlyList<Prepared> roots, List<ArrangedElement> elements)
    {
        Dictionary<string, IReadOnlyList<string>>? clipAncestors = null;
        foreach (Prepared root in roots)
        {
            AssignClipAncestors(root, Array.Empty<string>(), ref clipAncestors);
        }

        InPaintOrder(roots, node =>
        {
            ElementData data = context.GetElementData(node.Id.Id);
            if (!data.Found)
            {
                throw new InvalidOperationException($"Clay returned no geometry for element {node.Id.Id}.");
            }

            BoundingBox box = data.BoundingBox;
            elements.Add(new(node.Path, node.LocalId, new DrawRect(box.X, box.Y, box.Width, box.Height), node.Options)
            {
                ClipAncestors = clipAncestors is not null && clipAncestors.TryGetValue(node.Path, out IReadOnlyList<string>? clips)
                    ? clips
                    : Array.Empty<string>()
            });
        }, exit: null);
    }

    /// <summary>
    /// Records, in tree order, the clipping ancestors each element is drawn inside. A floating element is painted
    /// after its ancestors' clips have closed, so it starts afresh. Siblings share one list; nothing is allocated
    /// for a tree without clips.
    /// </summary>
    private static void AssignClipAncestors(Prepared node, IReadOnlyList<string> inherited,
        ref Dictionary<string, IReadOnlyList<string>>? assigned)
    {
        IReadOnlyList<string> own = node.Options.Floating is not null ? Array.Empty<string>() : inherited;
        if (own.Count > 0)
        {
            (assigned ??= new(StringComparer.Ordinal))[node.Path] = own;
        }

        if (node.Children.Count == 0)
        {
            return;
        }

        IReadOnlyList<string> forChildren = own;
        if (node.Options.Clip is not null)
        {
            string[] extended = new string[own.Count + 1];
            for (int index = 0; index < own.Count; index++)
            {
                extended[index] = own[index];
            }

            extended[^1] = node.Path;
            forChildren = Array.AsReadOnly(extended);
        }

        foreach (Prepared child in node.Children)
        {
            AssignClipAncestors(child, forChildren, ref assigned);
        }
    }

    /// <summary>
    /// Visits elements in paint order: tree order, except that a floating subtree is lifted out of it and visited after
    /// everything not floating, floating subtrees in ascending z-index (ties keep tree order); one floating inside
    /// another is visited after that round. <paramref name="exit"/> runs once an element's in-flow children are visited.
    /// </summary>
    private static void InPaintOrder(IReadOnlyList<Prepared> roots, Action<Prepared> enter, Action<Prepared>? exit)
    {
        List<Prepared> pending = [];
        foreach (Prepared root in roots)
        {
            if (root.Options.Floating is not null)
            {
                pending.Add(root);
            }
            else
            {
                Walk(root, pending);
            }
        }

        while (pending.Count > 0)
        {
            // OrderBy is stable, so equal z-indexes keep their tree order.
            List<Prepared> round = [.. pending.OrderBy(node => node.Options.Floating!.ZIndex)];
            pending.Clear();
            foreach (Prepared node in round)
            {
                Walk(node, pending);
            }
        }

        void Walk(Prepared node, List<Prepared> lifted)
        {
            enter(node);
            foreach (Prepared child in node.Children)
            {
                if (child.Options.Floating is not null)
                {
                    lifted.Add(child);
                }
                else
                {
                    Walk(child, lifted);
                }
            }

            exit?.Invoke(node);
        }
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
        foreach (char ch in path)
        {
            result = unchecked((result ^ ch) * 16777619);
        }

        return result;
    }

    private static ClayElementId ReserveId(string path, Dictionary<uint, string> identities)
    {
        uint id = Hash(path);
        if (id == 0 || !identities.TryAdd(id, path))
        {
            throw new ArgumentException($"Clay ID collision for '{path}'. Choose a different element ID.");
        }

        return new(id, 0, id, null);
    }

    private sealed class PreparationBudget
    {
        public int AuthoredElements;
        public List<Prepared> DeferredWrapped { get; } = [];

        public void Reset()
        {
            AuthoredElements = 0;
            DeferredWrapped.Clear();
        }
    }

    private sealed record Measurement(ClayElementId Id, float Width);

    private sealed record Prepared(
        ClayElementId Id,
        string Path,
        string? LocalId,
        ElementOptions Options,
        ElementDeclaration Declaration,
        Measurement? Measurement,
        List<Prepared> Children);
}