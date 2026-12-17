using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Clay_cs;

namespace ScratchGround;

/// <summary>Discrete element capacity tiers controlling Clay's fixed unmanaged arena size.</summary>
public enum LayoutCapacity
{
    /// <summary>Up to 127 authored elements (~360 KB arena). Suitable for lightweight shells like a dock.</summary>
    Compact,
    /// <summary>Up to 511 authored elements (~1.35 MB arena). Default for multi-panel desktop windows.</summary>
    Standard,
    /// <summary>Up to 1023 authored elements (~2.6 MB arena). For dense documents or larger unvirtualized lists.</summary>
    Large,
    /// <summary>Up to 2047 authored elements (~4.9 MB arena). Matches Clay's default 8192-slot capacity.</summary>
    ExtraLarge
}

/// <summary>
/// Narrow win-x64 trial: Clay owns box geometry only. Managed aspects and whole-string
/// text measurement stay ours. Single-thread-affine; returns no borrowed native data.
/// </summary>
public sealed unsafe class ClayLayoutAdapter : IDisposable
{
    // DirectWrite measures text outside Clay, so Clay's internal word cache is unused.
    internal const int ArenaMaxMeasureTextCacheWordCount = 64;
    private const int ClayDefaultMaxElementCount = 8192;
    private const int ClayDefaultMaxMeasureTextCacheWordCount = 16384;

    // Clay's current context is process-global. Serialize our adapters, including unit tests.
    private static readonly object NativeGate = new();
    private static Clay_ErrorType? activeNativeError;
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
    private ClayArenaHandle arena;
    private Clay_Context* context;
    private bool disposed;

    /// <summary>Whether the persistent Clay context reported any non-idle transition on the last layout pass.</summary>
    public bool HasActiveTransitions { get; private set; }

    /// <summary>Configured capacity tier for this layout adapter.</summary>
    public LayoutCapacity Capacity { get; }

    internal uint ArenaMemoryBytes { get; }

    /// <summary>Clipped elements (explicit clips and Fit-width text) one layout pass can hold.</summary>
    internal int ClipContainerCapacity { get; }

    public ClayLayoutAdapter(ITextMeasurer text, ElementAspectRenderer? aspectRenderer = null,
        LayoutCapacity capacity = LayoutCapacity.Standard)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess ||
            RuntimeInformation.ProcessArchitecture != Architecture.X64)
        {
            throw new PlatformNotSupportedException("This Clay trial requires a Windows x64 process.");
        }

        (int authoredCap, int nativeMaxElements) = ResolveCapacity(capacity);
        this.text = text;
        this.aspectRenderer = aspectRenderer ?? new ElementAspectRenderer();
        Capacity = capacity;
        maxAuthoredElements = authoredCap;
        lock (NativeGate)
        {
            Clay_Context* previous = Clay.GetCurrentContext();
            Clay.SetCurrentContext(null);
            try
            {
                Clay.SetMaxElementCount(nativeMaxElements);
                Clay.SetMaxMeasureTextCacheWordCount(ArenaMaxMeasureTextCacheWordCount);
                // clay.h fixes its clip/scroll table at 100 entries and every clipped element (including
                // the measurement clip on Fit-width text) uses one per frame. Size it from the authored
                // cap instead: each authored element has at most one clip, doubled for exit clones.
                ClipContainerCapacity = 2 * authoredCap;
                uint memorySize = Clay.MinMemorySizeWithClipContainers(ClipContainerCapacity);
                ArenaMemoryBytes = memorySize;
                arena = Clay.CreateArena(memorySize);
                try
                {
                    activeNativeError = null;
                    context = Clay.Initialize(arena, new(1, 1), &OnNativeError);
                    ThrowNativeError();
                    if (context == null)
                    {
                        throw new InvalidOperationException("Clay returned no layout context.");
                    }

                    if (!Clay.SetMaxClipContainerCount(ClipContainerCapacity))
                    {
                        throw new InvalidOperationException("Clay's arena has no room for the clip container table.");
                    }
                }
                catch
                {
                    arena.Dispose();
                    throw;
                }
            }
            finally
            {
                Clay.SetCurrentContext(null);
                Clay.SetMaxElementCount(ClayDefaultMaxElementCount);
                Clay.SetMaxMeasureTextCacheWordCount(ClayDefaultMaxMeasureTextCacheWordCount);
                Clay.SetCurrentContext(previous);
            }
        }
    }

    private static (int AuthoredCap, int NativeMaxElements) ResolveCapacity(LayoutCapacity capacity) =>
        capacity switch
        {
            // Native slots cover authored cap + one measurement box per Fit-text leaf + viewport root,
            // with headroom for a full frame ID swap (2x hash map entries) and exit clones.
            LayoutCapacity.Compact => (127, 512),
            LayoutCapacity.Standard => (511, 2048),
            LayoutCapacity.Large => (1023, 4096),
            LayoutCapacity.ExtraLarge => (2047, 8192),
            _ => throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "Unknown layout capacity tier.")
        };

    // Do not throw, allocate strings, or call application code across this native callback.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnNativeError(Clay_ErrorData data)
    {
        activeNativeError ??= data.errorType;
    }

    /// <summary>
    /// Layout in DIPs and resolve managed aspects in tree order. Text-bearing elements are leaves
    /// measured whole by DirectWrite, with single-line ellipsis or fixed/constrained-column wrapping.
    /// </summary>
    public IReadOnlyList<DrawCommand> Layout(IReadOnlyList<ElementDescription> roots, float width, float height) =>
        Arrange(roots, width, height).Commands;

    /// <summary>Copy resting geometry/identity, then resolve aspect commands outside Clay's native scope.</summary>
    public ElementFrame Arrange(IReadOnlyList<ElementDescription> roots, float width, float height) =>
        Arrange(roots, width, height, 0f);

    /// <summary>Copy geometry/identity with optional transition delta time, then resolve aspect commands outside Clay's native scope.</summary>
    public ElementFrame Arrange(IReadOnlyList<ElementDescription> roots, float width, float height, float deltaTime)
    {
        CheckThread();
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(roots);
        Positive(width, nameof(width));
        Positive(height, nameof(height));
        NonNegative(deltaTime, nameof(deltaTime));

        // Validate and run application measurement before entering any native layout scope.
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

            // No native scope or current context is retained while calling the application's measurer.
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
                wrappedHeightsScratch.Add(node.Id.id, outerHeight);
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
        lock (NativeGate)
        {
            Clay_Context* previous = Clay.GetCurrentContext();
            try
            {
                Clay.SetCurrentContext(context);
                activeNativeError = null;
                Clay.SetLayoutDimensions(new(width, height));
                // Geometry-only use retains no native scroll state. Clearing measurement clips
                // each pass prevents accumulation in Clay's 100-entry array while keeping the
                // persistent context and its transition state intact across frames.
                Clay.ClearScrollContainers();

                Clay.BeginLayout();
                using (Clay.Element(new Clay_ElementId { id = 1, baseId = 1 }, new()
                       {
                           layout = new()
                           {
                               sizing = new(Clay_SizingAxis.Fixed(width), Clay_SizingAxis.Fixed(height)),
                               layoutDirection = Clay_LayoutDirection.CLAY_TOP_TO_BOTTOM
                           }
                       }))
                {
                    foreach (Prepared root in prepared)
                    {
                        Emit(root, wrappedHeights);
                    }
                }

                // Clay paint output is deliberately ignored. Its storage never escapes this call.
                Clay.EndLayout(deltaTime);
                ThrowNativeError();
                HasActiveTransitions = Clay.HasActiveTransitions();
                List<ArrangedElement> elements = [];
                CollectGeometry(prepared, elements);

                return new(new(0, 0, width, height), Array.Empty<DrawCommand>(), elements.AsReadOnly());
            }
            finally
            {
                Clay.SetCurrentContext(previous);
            }
        }
    }

    public void Dispose()
    {
        CheckThread();
        if (disposed)
        {
            return;
        }

        lock (NativeGate)
        {
            if (Clay.GetCurrentContext() == context)
            {
                Clay.SetCurrentContext(null);
            }

            arena.Dispose();
            context = null;
            disposed = true;
        }
    }

    private void Prepare(IReadOnlyList<ElementDescription> nodes, string parentPath, List<Prepared> target,
        Dictionary<uint, string> identities, PreparationBudget budget, int depth, bool columnWidthChain)
    {
        if (depth > 64)
        {
            throw new ArgumentException("The layout trial supports at most 64 levels of nesting.");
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
            Clay_ElementId nativeId = ReserveId(path, identities);
            if (++budget.AuthoredElements > maxAuthoredElements)
            {
                throw new ArgumentException($"The layout trial supports at most {maxAuthoredElements} authored elements.");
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

            // Guard rail: the clip table is sized from the authored cap, so this only fires if that sizing is wrong.
            if ((measurement is not null || options.Clip is not null) && ++budget.Clips > ClipContainerCapacity)
            {
                throw new ArgumentException(
                    $"More than {ClipContainerCapacity} clipped elements (explicit clips and Fit-width text) in one layout pass.");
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

            Clay_ElementDeclaration declaration = new()
            {
                floating = options.Floating is { } lifted ? Floating(lifted) : default,
                // The fixed child contributes preferred width; clipping deliberately excludes its
                // minimum width. Clay can therefore fit ancestors naturally AND shrink for ellipsis/wrapping.
                clip = new()
                {
                    horizontal = measurement is not null || options.Clip is { Horizontal: true },
                    vertical = options.Clip is { Vertical: true },
                    // Clay adds childOffset to every child's position; a scroll offset moves the children the other way.
                    // An offset on an axis that isn't clipped is ignored, so content can't be moved out of view unclipped.
                    childOffset = new()
                    {
                        x = options.Clip is { Horizontal: true, OffsetX: var offsetX } ? -offsetX : 0,
                        y = options.Clip is { Vertical: true, OffsetY: var offsetY } ? -offsetY : 0
                    }
                },
                layout = new()
                {
                    sizing = new(Axis(layout.Width, null),
                        Axis(layout.Height, measured?.Height + 2 * padding)),
                    padding = Clay_Padding.All(padding),
                    childGap = gap,
                    layoutDirection = layout.Direction == ElementDirection.Row
                        ? Clay_LayoutDirection.CLAY_LEFT_TO_RIGHT
                        : Clay_LayoutDirection.CLAY_TOP_TO_BOTTOM
                }
            };
            List<Prepared> children = [];
            Prepare(node.Children, path, children, identities, budget, depth + 1,
                columnWidthChain && layout.Direction == ElementDirection.Column &&
                layout.Width.Mode is ElementSizeMode.Fixed or ElementSizeMode.Grow);
            Prepared prepared = new(nativeId, path, node.Id, options, declaration, measurement, children);
            target.Add(prepared);
            if (options.Text is { Wrap: true } && layout.Width.Mode != ElementSizeMode.Fixed)
            {
                budget.DeferredWrapped.Add(prepared);
            }
        }
    }

    private static void Emit(Prepared node, Dictionary<uint, float>? wrappedHeights)
    {
        Clay_ElementDeclaration declaration = node.Declaration;
        if (node.Options.Layout.Height.Mode == ElementSizeMode.Fit &&
            wrappedHeights is not null && wrappedHeights.TryGetValue(node.Id.id, out float height))
        {
            declaration.layout.sizing.height = Clay_SizingAxis.Fixed(height);
        }

        using (Clay.Element(node.Id, declaration))
        {
            if (node.Measurement is { } measurement)
            {
                // Internal box only: no native strings, text shaping, paint, or managed hit target.
                using (Clay.Element(measurement.Id, new()
                       {
                           layout = new()
                           {
                               sizing = new(Clay_SizingAxis.Fixed(measurement.Width), Clay_SizingAxis.Fixed(0))
                           }
                       }))
                {
                }
            }

            foreach (Prepared child in node.Children)
            {
                Emit(child, wrappedHeights);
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

    private static void CollectGeometry(IReadOnlyList<Prepared> roots, List<ArrangedElement> elements)
    {
        Dictionary<string, IReadOnlyList<string>>? clipAncestors = null;
        foreach (Prepared root in roots)
        {
            AssignClipAncestors(root, Array.Empty<string>(), ref clipAncestors);
        }

        InPaintOrder(roots, node =>
        {
            Clay_ElementData data = Clay.GetElementData(node.Id);
            if (!data.found)
            {
                throw new InvalidOperationException($"Clay returned no geometry for element {node.Id.id}.");
            }

            Clay_BoundingBox box = data.boundingBox;
            elements.Add(new(node.Path, node.LocalId, new DrawRect(box.x, box.y, box.width, box.height), node.Options)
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

    private static Clay_FloatingElementConfig Floating(ElementFloating floating) => new()
    {
        offset = new() { x = floating.OffsetX, y = floating.OffsetY },
        zIndex = floating.ZIndex,
        attachPoints = new()
        {
            element = (Clay_FloatingAttachPointType)floating.ElementPoint,
            parent = (Clay_FloatingAttachPointType)floating.ParentPoint
        },
        pointerCaptureMode = floating.CapturesPointer
            ? Clay_PointerCaptureMode.CLAY_POINTER_CAPTURE_MODE_CAPTURE
            : Clay_PointerCaptureMode.CLAY_POINTER_CAPTURE_MODE_PASSTHROUGH,
        attachTo = floating.AttachTo == FloatingAttach.Root
            ? Clay_FloatingAttachToElement.CLAY_ATTACH_TO_ROOT
            : Clay_FloatingAttachToElement.CLAY_ATTACH_TO_PARENT
    };

    private static void Finite(float value, string name)
    {
        if (!float.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(name, "Expected a finite logical offset.");
        }
    }

    private static Clay_SizingAxis Axis(ElementSize size, float? intrinsic)
    {
        if (size.Mode == ElementSizeMode.Fixed)
        {
            NonNegative(size.Value, "fixed size");
            return Clay_SizingAxis.Fixed(size.Value);
        }

        return size.Mode switch
        {
            ElementSizeMode.Grow => Clay_SizingAxis.Grow(),
            // Text height is measured; intrinsic width comes from the measurement child instead.
            ElementSizeMode.Fit => intrinsic is { } value ? Clay_SizingAxis.Fixed(value) : Clay_SizingAxis.Fit(0, 0),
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

    private static void ThrowNativeError()
    {
        if (activeNativeError is { } error)
        {
            throw new InvalidOperationException($"Clay layout failed: {error}.");
        }
    }

    // Length-prefixed path segments separate names containing '/' and anonymous nodes. Detect
    // hash collisions per pass rather than silently aliasing two boxes. Labels never enter native strings.
    private static uint Hash(string path)
    {
        uint result = 2166136261;
        foreach (char ch in path)
        {
            result = unchecked((result ^ ch) * 16777619);
        }

        return result;
    }

    private static Clay_ElementId ReserveId(string path, Dictionary<uint, string> identities)
    {
        uint id = Hash(path);
        if (id == 0 || !identities.TryAdd(id, path))
        {
            throw new ArgumentException($"Clay ID collision for '{path}'. Choose a different element ID.");
        }

        return new() { id = id, baseId = id };
    }

    private sealed class PreparationBudget
    {
        public int AuthoredElements;
        public int Clips;
        public List<Prepared> DeferredWrapped { get; } = [];

        public void Reset()
        {
            AuthoredElements = 0;
            Clips = 0;
            DeferredWrapped.Clear();
        }
    }

    private sealed record Measurement(Clay_ElementId Id, float Width);

    private sealed record Prepared(
        Clay_ElementId Id,
        string Path,
        string? LocalId,
        ElementOptions Options,
        Clay_ElementDeclaration Declaration,
        Measurement? Measurement,
        List<Prepared> Children);
}