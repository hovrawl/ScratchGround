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
    private readonly ClayErrorDelegate errorHandler;
    private ClayArenaHandle arena;
    private Clay_Context* context;
    private Clay_ErrorType? nativeError;
    private bool disposed;

    public ClayLayoutAdapter(ITextMeasurer text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess ||
            System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture != System.Runtime.InteropServices.Architecture.X64)
        {
            throw new PlatformNotSupportedException("This Clay trial requires a Windows x64 process.");
        }

        this.text = text;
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
    /// Layout in DIPs and resolve managed paint in tree order. Text-bearing elements are leaves
    /// in this first slice: measured whole by DirectWrite, with single-line clipping/ellipsis.
    /// </summary>
    public IReadOnlyList<DrawCommand> Layout(IReadOnlyList<ElementDescription> roots, float width, float height) =>
        Arrange(roots, width, height).Commands;

    /// <summary>Copy both resting geometry/identity and paint commands into a managed frame.</summary>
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
        Prepare(roots, "", prepared, identities, depth: 0);
        lock (NativeGate)
        {
            Clay_Context* previous = Clay.GetCurrentContext();
            try
            {
                Clay.SetCurrentContext(context);
                nativeError = null;
                Clay.SetLayoutDimensions(new(width, height));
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
                        Emit(root);
                    }
                }
                // Clay paint output is deliberately ignored. Its storage never escapes this call.
                Clay.EndLayout();
                ThrowNativeError();
                List<DrawCommand> commands = [];
                List<ArrangedElement> elements = [];
                foreach (Prepared root in prepared)
                {
                    Resolve(root, commands, elements);
                }
                return new(new(0, 0, width, height), commands.AsReadOnly(), elements.AsReadOnly());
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
        Dictionary<uint, string> identities, int depth)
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
            string segment = node.Id is { } id ? $"n{id.Length}:{id}" : $"a{index}";
            string path = parentPath + "/" + segment;
            uint numericId = Hash(path);
            if (numericId == 0 || !identities.TryAdd(numericId, path))
            {
                throw new ArgumentException($"Clay ID collision for '{path}'. Choose a different element ID.");
            }
            if (identities.Count > 512)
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
                    throw new ArgumentException("Interactive elements require a named local ID and a non-empty application action.");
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
                if (label.Wrap || node.Children.Count != 0)
                {
                    throw new NotSupportedException("The first Clay trial supports single-line text leaves only; use a child label inside a container.");
                }
                measured = text.Measure(label.Content, label.Style);
                NonNegative(measured.Value.Width, "measured width");
                NonNegative(measured.Value.Height, "measured height");
            }
            Clay_ElementDeclaration declaration = new()
            {
                layout = new()
                {
                    sizing = new(Axis(layout.Width, measured?.Width + 2 * padding, shrinkIntrinsic: true),
                        Axis(layout.Height, measured?.Height + 2 * padding)),
                    padding = Clay_Padding.All(padding),
                    childGap = gap,
                    layoutDirection = layout.Direction == ElementDirection.Row
                        ? Clay_LayoutDirection.CLAY_LEFT_TO_RIGHT : Clay_LayoutDirection.CLAY_TOP_TO_BOTTOM
                }
            };
            List<Prepared> children = [];
            Prepare(node.Children, path, children, identities, depth + 1);
            target.Add(new(new Clay_ElementId { id = numericId, baseId = numericId }, path, node.Id, options, declaration, children));
        }
    }

    private static void Emit(Prepared node)
    {
        using (Clay.Element(node.Id, node.Declaration))
        {
            foreach (Prepared child in node.Children)
            {
                Emit(child);
            }
        }
    }

    private static void Resolve(Prepared node, List<DrawCommand> commands, List<ArrangedElement> elements)
    {
        Clay_ElementData data = Clay.GetElementData(node.Id);
        if (!data.found)
        {
            throw new InvalidOperationException($"Clay returned no geometry for element {node.Id.id}.");
        }
        Clay_BoundingBox box = data.boundingBox;
        DrawRect bounds = new(box.x, box.y, box.width, box.height);
        elements.Add(new(node.Path, node.LocalId, bounds, node.Options));
        if (node.Options.Background is { } background)
        {
            commands.Add(new RoundedRectangleCommand(bounds, background.Radius, background.Color));
        }
        if (node.Options.Text is { } label)
        {
            float padding = node.Options.Layout.Padding;
            commands.Add(new TextBoxCommand(label.Content, label.Style,
                new(bounds.X + padding, bounds.Y + padding,
                    Math.Max(0, bounds.Width - 2 * padding), Math.Max(0, bounds.Height - 2 * padding)),
                false, label.Color));
        }
        foreach (Prepared child in node.Children)
        {
            Resolve(child, commands, elements);
        }
        // An inset decoration overlays this element's content/children without changing layout.
        if (node.Options.Border is { Width: > 0 } border)
        {
            commands.Add(new RoundedBorderCommand(bounds, border.Radius, border.Width, border.Color));
        }
    }

    private static Clay_SizingAxis Axis(ElementSize size, float? intrinsic, bool shrinkIntrinsic = false)
    {
        if (size.Mode == ElementSizeMode.Fixed)
        {
            NonNegative(size.Value, "fixed size");
            return Clay_SizingAxis.Fixed(size.Value);
        }
        return size.Mode switch
        {
            ElementSizeMode.Grow => Clay_SizingAxis.Grow(),
            // Empty native boxes have no intrinsic text size. A capped grow axis fits up to
            // the measured width but can shrink for ellipsis; text height remains measured.
            ElementSizeMode.Fit => intrinsic is { } value
                ? (shrinkIntrinsic && value > 0 ? Clay_SizingAxis.Grow(0, value) : Clay_SizingAxis.Fixed(value))
                : Clay_SizingAxis.Fit(0, 0),
            _ => throw new ArgumentException("Unknown element sizing mode.")
        };
    }

    private static ushort IntegralSpacing(float value, string name)
    {
        NonNegative(value, name);
        if (value > ushort.MaxValue || value != MathF.Truncate(value))
        {
            throw new ArgumentOutOfRangeException(name, "Clay padding and gaps require whole DIPs in 0..65535; fractional spacing is not rounded silently.");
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

    private sealed record Prepared(Clay_ElementId Id, string Path, string? LocalId, ElementOptions Options,
        Clay_ElementDeclaration Declaration, List<Prepared> Children);
}
