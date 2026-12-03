using Clay_cs;

namespace ScratchGround;

/// <summary>
/// Narrow win-x64 trial: Clay owns box geometry only. Managed aspects and whole-string
/// text measurement stay ours. Single-thread-affine; returns no borrowed native data.
/// </summary>
public sealed unsafe class ClayLayoutAdapter : IDisposable
{
    // Clay's current context is process-global. Serialize our adapters, including unit tests.
    private static readonly object NativeGate = new();
    private readonly int owningThread = Environment.CurrentManagedThreadId;
    private readonly ITextMeasurer text;
    private readonly ElementAspectRenderer aspectRenderer;
    private readonly ClayErrorDelegate errorHandler;
    private ClayArenaHandle arena;
    private Clay_Context* context;
    private Clay_ErrorType? nativeError;
    private bool disposed;

    public ClayLayoutAdapter(ITextMeasurer text, ElementAspectRenderer? aspectRenderer = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess ||
            System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture !=
            System.Runtime.InteropServices.Architecture.X64)
        {
            throw new PlatformNotSupportedException("This Clay trial requires a Windows x64 process.");
        }

        this.text = text;
        this.aspectRenderer = aspectRenderer ?? new ElementAspectRenderer();
        // Do not throw, allocate strings, or call application code across this native callback.
        errorHandler = data => nativeError ??= data.errorType;
        lock (NativeGate)
        {
            Clay_Context* previous = Clay.GetCurrentContext();
            arena = Clay.CreateArena(Clay.MinMemorySize());
            try
            {
                context = Clay.Initialize(arena, new(1, 1), errorHandler);
                ThrowNativeError();
                if (context == null)
                {
                    throw new InvalidOperationException("Clay returned no layout context.");
                }
            }
            catch
            {
                arena.Dispose();
                throw;
            }
            finally
            {
                Clay.SetCurrentContext(previous);
            }
        }
    }

    /// <summary>
    /// Layout in DIPs and resolve managed aspects in tree order. Text-bearing elements are leaves
    /// measured whole by DirectWrite, with single-line ellipsis or fixed/constrained-column wrapping.
    /// </summary>
    public IReadOnlyList<DrawCommand> Layout(IReadOnlyList<ElementDescription> roots, float width, float height) =>
        Arrange(roots, width, height).Commands;

    /// <summary>Copy resting geometry/identity, then resolve aspect commands outside Clay's native scope.</summary>
    public ElementFrame Arrange(IReadOnlyList<ElementDescription> roots, float width, float height)
    {
        CheckThread();
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(roots);
        Positive(width, nameof(width));
        Positive(height, nameof(height));

        // Validate and run application measurement before entering any native layout scope.
        Dictionary<uint, string> identities = new() { [1] = "viewport" };
        List<Prepared> prepared = [];
        var budget = new PreparationBudget();
        Prepare(roots, "", prepared, identities, budget, depth: 0, columnWidthChain: true);
        ElementFrame initial = ArrangePrepared(prepared, width, height);
        if (budget.DeferredWrapped.Count == 0)
        {
            return ResolveAspects(prepared, initial);
        }

        // No native scope or current context is retained while calling the application's measurer.
        Dictionary<string, DrawRect> initialBounds =
            initial.Elements.ToDictionary(element => element.Path, element => element.Bounds);
        Dictionary<uint, float> wrappedHeights = [];
        foreach (Prepared node in budget.DeferredWrapped)
        {
            ElementText label = node.Options.Text!;
            float contentWidth = initialBounds[node.Path].Width - 2 * node.Options.Layout.Padding;
            Positive(contentWidth, "wrapped content width");
            TextSize measured =
                ((ITextLayoutMeasurer)text).Measure(label.Content, label.Style, TextShape.WrappedTo(contentWidth));
            NonNegative(measured.Width, "measured width");
            NonNegative(measured.Height, "measured height");
            float outerHeight = measured.Height + 2 * node.Options.Layout.Padding;
            NonNegative(outerHeight, "measured outer height");
            wrappedHeights.Add(node.Id.id, outerHeight);
        }

        ElementFrame final = ArrangePrepared(prepared, width, height, wrappedHeights);
        foreach (ArrangedElement element in final.Elements)
        {
            if (element.Options.Text is { Wrap: true } &&
                (element.Options.Layout.Width.Mode is ElementSizeMode.Fit or ElementSizeMode.Grow) &&
                element.Bounds.Width != initialBounds[element.Path].Width)
            {
                throw new InvalidOperationException(
                    "Wrapped text changed width after height measurement; this layout requires unsupported width/height negotiation.");
            }
        }

        return ResolveAspects(prepared, final);
    }

    private ElementFrame ArrangePrepared(List<Prepared> prepared, float width, float height,
        Dictionary<uint, float>? wrappedHeights = null)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        lock (NativeGate)
        {
            Clay_Context* previous = Clay.GetCurrentContext();
            try
            {
                Clay.SetCurrentContext(context);
                nativeError = null;
                // Geometry-only use retains no native input/scroll state. Reinitialize the same arena
                // so removed measurement clips cannot accumulate in Clay 0.4.0's 100-entry array.
                context = Clay.Initialize(arena, new(width, height), errorHandler);
                ThrowNativeError();
                if (context == null)
                {
                    throw new InvalidOperationException("Clay returned no layout context.");
                }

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
                Clay.EndLayout();
                ThrowNativeError();
                List<ArrangedElement> elements = [];
                foreach (Prepared root in prepared)
                {
                    CollectGeometry(root, elements);
                }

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
            if (++budget.AuthoredElements > 511)
            {
                throw new ArgumentException("The layout trial supports at most 511 authored elements.");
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
                        measured = shaped.Measure(label.Content, label.Style, TextShape.WrappedTo(contentWidth));
                    }
                    else if (layout.Width.Mode == ElementSizeMode.Fit)
                    {
                        // Preferred width comes from the whole unwrapped text, not Clay word fragments.
                        measured = text.Measure(label.Content, label.Style);
                    }
                    else
                    {
                        // Width comes from Clay first; the second pass supplies the measured height.
                        measured = new(0, 0);
                    }
                }
                else
                {
                    measured = text.Measure(label.Content, label.Style);
                }

                NonNegative(measured.Value.Width, "measured width");
                NonNegative(measured.Value.Height, "measured height");
            }

            Measurement? measurement = null;
            if (measured is { } size && layout.Width.Mode == ElementSizeMode.Fit)
            {
                if (++budget.MeasurementClips > 100)
                {
                    throw new ArgumentException(
                        "Clay 0.4.0 supports at most 100 Fit-text measurement clips per layout pass. Explicit Grow/Fixed text does not use a measurement clip.");
                }

                measurement = new(ReserveId(path + "/measure-width", identities), size.Width);
            }

            Clay_ElementDeclaration declaration = new()
            {
                // The fixed child contributes preferred width; clipping deliberately excludes its
                // minimum width. Clay can therefore fit ancestors naturally AND shrink for ellipsis/wrapping.
                clip = new() { horizontal = measurement is not null },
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
        Dictionary<string, ArrangedElement> elements = frame.Elements.ToDictionary(
            element => element.Path, StringComparer.Ordinal);
        List<DrawCommand> commands = [];
        List<DrawCommandSource> commandSources = [];
        foreach (Prepared root in prepared)
        {
            ResolveAspects(root, elements, commands, commandSources);
        }

        return frame with
        {
            Commands = commands.AsReadOnly(),
            CommandSources = commandSources.AsReadOnly()
        };
    }

    private void ResolveAspects(Prepared node, IReadOnlyDictionary<string, ArrangedElement> elements,
        List<DrawCommand> commands, List<DrawCommandSource> commandSources)
    {
        ArrangedElement element = elements[node.Path];
        AppendCommands(aspectRenderer.CreateBackgroundCommands(element), node.Path, commands, commandSources);
        AppendCommands(aspectRenderer.CreateUnderlayCommands(element), node.Path, commands, commandSources);
        AppendCommands(aspectRenderer.CreateTextCommands(element), node.Path, commands, commandSources);
        foreach (Prepared child in node.Children)
        {
            ResolveAspects(child, elements, commands, commandSources);
        }

        AppendCommands(aspectRenderer.CreateBorderCommands(element), node.Path, commands, commandSources);
        AppendCommands(aspectRenderer.CreateOverlayCommands(element), node.Path, commands, commandSources);
    }

    private static void AppendCommands(IReadOnlyList<DrawCommand> aspectCommands, string elementPath,
        List<DrawCommand> commands, List<DrawCommandSource> commandSources)
    {
        ArgumentNullException.ThrowIfNull(aspectCommands);
        foreach (DrawCommand command in aspectCommands)
        {
            ArgumentNullException.ThrowIfNull(command);
            commands.Add(command);
            commandSources.Add(new(elementPath));
        }
    }

    private static void CollectGeometry(Prepared node, List<ArrangedElement> elements)
    {
        Clay_ElementData data = Clay.GetElementData(node.Id);
        if (!data.found)
        {
            throw new InvalidOperationException($"Clay returned no geometry for element {node.Id.id}.");
        }

        Clay_BoundingBox box = data.boundingBox;
        DrawRect bounds = new(box.x, box.y, box.width, box.height);
        elements.Add(new(node.Path, node.LocalId, bounds, node.Options));
        foreach (Prepared child in node.Children)
        {
            CollectGeometry(child, elements);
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

    private void ThrowNativeError()
    {
        if (nativeError is { } error)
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
        public int MeasurementClips;
        public List<Prepared> DeferredWrapped { get; } = [];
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