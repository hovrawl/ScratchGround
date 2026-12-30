using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using ScratchGround;
using ScratchGround.Designer.Model;
using ScratchGround.Style;

namespace ScratchGround.Designer.Project;

/// <summary>
/// Loads a target project's compiled assembly into a collectible, shadow-copied
/// <see cref="AssemblyLoadContext"/> so [UiWidget] methods and IElementPaintAspect renderers
/// can execute live in the designer preview without locking build outputs on disk.
/// </summary>
internal sealed class LiveProjectAssemblyHost : IDisposable
{
    private CollectibleProjectLoadContext? loadContext;
    private Assembly? loadedAssembly;
    private IReadOnlyList<ElementAspectRenderer> aspectRenderers = Array.Empty<ElementAspectRenderer>();

    public bool IsLoaded => loadedAssembly is not null;

    public string? LoadedSource { get; private set; }

    public string? LastError { get; private set; }

    public int DiscoveredRendererCount => aspectRenderers.Count;

    public static string? FindBuiltAssemblyPath(ProjectWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        string binDir = Path.Combine(workspace.ProjectDirectory, "bin");
        if (!Directory.Exists(binDir))
        {
            return null;
        }

        string fileName = $"{workspace.ProjectName}.dll";
        string[] candidates;
        try
        {
            candidates = Directory.GetFiles(binDir, fileName, SearchOption.AllDirectories);
        }
        catch
        {
            return null;
        }

        if (candidates.Length == 0)
        {
            return null;
        }

        return candidates
            .OrderByDescending(path => File.GetLastWriteTimeUtc(path))
            .FirstOrDefault();
    }

    public bool LoadFromWorkspace(ProjectWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        string? dllPath = FindBuiltAssemblyPath(workspace);
        if (string.IsNullOrWhiteSpace(dllPath))
        {
            Unload();
            LastError = $"No built assembly found under bin/ for '{workspace.ProjectName}'. Build the project to enable live widget/shape preview.";
            return false;
        }

        return LoadFromFile(dllPath);
    }

    public bool LoadFromFile(string assemblyPath)
    {
        if (string.IsNullOrWhiteSpace(assemblyPath) || !File.Exists(assemblyPath))
        {
            Unload();
            LastError = $"Assembly not found: '{assemblyPath}'.";
            return false;
        }

        try
        {
            byte[] peBytes = File.ReadAllBytes(assemblyPath);
            string? probeDirectory = Path.GetDirectoryName(assemblyPath);
            return LoadFromBytes(peBytes, assemblyPath, probeDirectory);
        }
        catch (Exception ex)
        {
            Unload();
            LastError = $"Failed to read assembly '{Path.GetFileName(assemblyPath)}': {ex.Message}";
            return false;
        }
    }

    public bool LoadFromBytes(byte[] peBytes, string sourceLabel, string? dependencyDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(peBytes);
        Unload();

        try
        {
            var alc = new CollectibleProjectLoadContext(dependencyDirectory);
            using var stream = new MemoryStream(peBytes, writable: false);
            Assembly assembly = alc.LoadFromStream(stream);
            IReadOnlyList<ElementAspectRenderer> renderers = DiscoverAspectRenderers(assembly);

            loadContext = alc;
            loadedAssembly = assembly;
            aspectRenderers = renderers;
            LoadedSource = sourceLabel;
            LastError = null;
            return true;
        }
        catch (Exception ex)
        {
            Unload();
            LastError = $"Failed to load live assembly: {ex.Message}";
            return false;
        }
    }

    public void Unload()
    {
        aspectRenderers = Array.Empty<ElementAspectRenderer>();
        loadedAssembly = null;
        LoadedSource = null;

        if (loadContext is not null)
        {
            CollectibleProjectLoadContext ctx = loadContext;
            loadContext = null;
            ctx.Unload();
        }
    }

    public void Dispose() => Unload();

    /// <summary>
    /// Invokes a compiled [UiWidget] method against <paramref name="builder"/> and reports
    /// how many <see cref="ElementDescription"/> nodes it emitted so path indices stay aligned.
    /// </summary>
    public bool TryInvokeWidget(
        UiBuilder builder,
        WidgetInvocationSpec widget,
        string? nodeId,
        out int emittedElementCount,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(widget);
        emittedElementCount = 0;
        error = null;

        if (loadedAssembly is null)
        {
            error = "No live project assembly loaded.";
            return false;
        }

        MethodInfo? method = ResolveWidgetMethod(loadedAssembly, widget);
        if (method is null)
        {
            error = $"Widget method '{widget.DeclaringType}.{widget.MethodName}' was not found in loaded assembly.";
            return false;
        }

        try
        {
            // Probe first on a fresh UiBuilder so we know the exact emitted element count
            // and never leave the real builder half-open if the widget throws.
            var probeBuilder = new UiBuilder { Viewport = builder.Viewport, Appearance = builder.Appearance };
            object?[] probeArgs = BindWidgetArguments(method, probeBuilder, widget, nodeId);
            method.Invoke(null, probeArgs);
            IReadOnlyList<ElementDescription> probedRoots = probeBuilder.Complete();
            int count = CountDescriptions(probedRoots);
            if (count == 0)
            {
                error = $"Widget '{widget.DeclaringType}.{widget.MethodName}' emitted no elements.";
                return false;
            }

            object?[] realArgs = BindWidgetArguments(method, builder, widget, nodeId);
            method.Invoke(null, realArgs);
            emittedElementCount = count;
            return true;
        }
        catch (TargetInvocationException tie)
        {
            error = tie.InnerException?.Message ?? tie.Message;
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Runs discovered project <see cref="ElementAspectRenderer"/> subclasses for any
    /// <see cref="IElementPaintAspect"/> instances already present on <paramref name="element"/>.
    /// </summary>
    public IReadOnlyList<DrawCommand> RenderElementAspects(ArrangedElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        // The preview draws ScratchGround.Style's aspects itself, behind the element's text.
        IElementPaintAspect[] own = [.. element.Options.PaintAspects.Where(aspect =>
            aspect is not PaintedSpecAspect && aspect.GetType().Assembly != typeof(StylePieceAspect).Assembly)];
        if (aspectRenderers.Count == 0 || own.Length == 0)
        {
            return Array.Empty<DrawCommand>();
        }

        ArrangedElement aspectOnly = element with
        {
            Options = new ElementOptions
            {
                Layout = element.Options.Layout,
                PaintAspects = own
            }
        };

        return InvokeRenderers(aspectOnly);
    }

    /// <summary>
    /// Instantiates a project <see cref="IElementPaintAspect"/> type by name and runs discovered
    /// project <see cref="ElementAspectRenderer"/> subclasses for <paramref name="element"/>.
    /// </summary>
    public bool TryRenderProjectShape(
        string shapeTypeName,
        string? shapeNamespace,
        ArrangedElement element,
        out IReadOnlyList<DrawCommand> commands,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(element);
        commands = Array.Empty<DrawCommand>();
        error = null;

        if (loadedAssembly is null || string.IsNullOrWhiteSpace(shapeTypeName))
        {
            error = "Live project assembly not loaded.";
            return false;
        }

        Type? aspectType = ResolveType(loadedAssembly, shapeTypeName, shapeNamespace, typeof(IElementPaintAspect));
        if (aspectType is null)
        {
            error = $"Paint aspect type '{shapeTypeName}' not found in loaded assembly.";
            return false;
        }

        if (!TryCreateDefaultInstance(aspectType, out object? instance) || instance is not IElementPaintAspect aspect)
        {
            error = $"Could not instantiate paint aspect '{aspectType.Name}'.";
            return false;
        }

        ArrangedElement aspectOnly = element with
        {
            Options = new ElementOptions
            {
                Layout = element.Options.Layout,
                PaintAspects = [aspect]
            }
        };

        commands = InvokeRenderers(aspectOnly);
        return commands.Count > 0;
    }

    private IReadOnlyList<DrawCommand> InvokeRenderers(ArrangedElement aspectOnlyElement)
    {
        List<DrawCommand> result = [];
        foreach (ElementAspectRenderer renderer in aspectRenderers)
        {
            try
            {
                result.AddRange(renderer.CreateBackgroundCommands(aspectOnlyElement));
                result.AddRange(renderer.CreateUnderlayCommands(aspectOnlyElement));
                result.AddRange(renderer.CreateOverlayCommands(aspectOnlyElement));
            }
            catch
            {
                // Ignore faulty user renderer so preview remains responsive.
            }
        }

        return result;
    }

    private static IReadOnlyList<ElementAspectRenderer> DiscoverAspectRenderers(Assembly assembly)
    {
        List<ElementAspectRenderer> renderers = [];
        foreach (Type type in SafeGetTypes(assembly))
        {
            if (type.IsAbstract || type.IsInterface || !typeof(ElementAspectRenderer).IsAssignableFrom(type))
            {
                continue;
            }

            if (TryCreateDefaultInstance(type, out object? instance) && instance is ElementAspectRenderer renderer)
            {
                renderers.Add(renderer);
            }
        }

        return renderers;
    }

    private static MethodInfo? ResolveWidgetMethod(Assembly assembly, WidgetInvocationSpec widget)
    {
        Type? declaringType = ResolveType(assembly, widget.DeclaringType, widget.Namespace, requiredBase: null);
        if (declaringType is null)
        {
            return null;
        }

        MethodInfo[] candidates = declaringType
            .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Where(m => string.Equals(m.Name, widget.MethodName, StringComparison.Ordinal))
            .Where(m =>
            {
                ParameterInfo[] p = m.GetParameters();
                return p.Length > 0 && p[0].ParameterType == typeof(UiBuilder);
            })
            .ToArray();

        if (candidates.Length == 0)
        {
            return null;
        }

        return candidates.FirstOrDefault(m => m.GetCustomAttribute<UiWidgetAttribute>() is not null)
               ?? candidates[0];
    }

    private static Type? ResolveType(Assembly assembly, string typeName, string? typeNamespace, Type? requiredBase)
    {
        Type[] allTypes = SafeGetTypes(assembly);
        IEnumerable<Type> filtered = requiredBase is null
            ? allTypes
            : allTypes.Where(t => !t.IsAbstract && !t.IsInterface && requiredBase.IsAssignableFrom(t));

        if (!string.IsNullOrWhiteSpace(typeNamespace))
        {
            string fullName = $"{typeNamespace.Trim()}.{typeName.Trim()}";
            Type? exact = filtered.FirstOrDefault(t => string.Equals(t.FullName, fullName, StringComparison.Ordinal));
            if (exact is not null)
            {
                return exact;
            }
        }

        return filtered.FirstOrDefault(t => string.Equals(t.Name, typeName.Trim(), StringComparison.Ordinal))
               ?? filtered.FirstOrDefault(t => string.Equals(t.FullName, typeName.Trim(), StringComparison.Ordinal));
    }

    private static Type[] SafeGetTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(t => t is not null).Cast<Type>().ToArray();
        }
    }

    private static object?[] BindWidgetArguments(
        MethodInfo method,
        UiBuilder builder,
        WidgetInvocationSpec widget,
        string? nodeId)
    {
        ParameterInfo[] parameters = method.GetParameters();
        object?[] args = new object?[parameters.Length];

        for (int i = 0; i < parameters.Length; i++)
        {
            ParameterInfo p = parameters[i];
            if (i == 0 && p.ParameterType == typeof(UiBuilder))
            {
                args[i] = builder;
                continue;
            }

            if (i == 1 && p.ParameterType == typeof(string) &&
                (string.Equals(p.Name, "id", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(p.Name, "elementId", StringComparison.OrdinalIgnoreCase)))
            {
                if (!string.IsNullOrWhiteSpace(nodeId))
                {
                    args[i] = nodeId;
                    continue;
                }

                if (p.Name is not null && widget.Arguments is not null && widget.Arguments.TryGetValue(p.Name, out string? argId) && !string.IsNullOrWhiteSpace(argId))
                {
                    args[i] = argId;
                    continue;
                }

                args[i] = widget.MethodName.ToLowerInvariant();
                continue;
            }

            if (p.Name is not null && widget.Arguments is not null && widget.Arguments.TryGetValue(p.Name, out string? rawValue))
            {
                args[i] = ConvertArgumentValue(rawValue, p.ParameterType, p.HasDefaultValue ? p.DefaultValue : null);
                continue;
            }

            if (p.HasDefaultValue)
            {
                args[i] = p.DefaultValue;
                continue;
            }

            args[i] = GetFallbackDefault(p.ParameterType);
        }

        return args;
    }

    private static object? ConvertArgumentValue(string raw, Type targetType, object? fallback)
    {
        Type? underlying = Nullable.GetUnderlyingType(targetType);
        Type effectiveType = underlying ?? targetType;

        if (effectiveType == typeof(string))
        {
            return raw;
        }

        if (string.IsNullOrWhiteSpace(raw))
        {
            return underlying is not null ? null : (fallback ?? GetFallbackDefault(effectiveType));
        }

        if (effectiveType == typeof(bool))
        {
            return bool.TryParse(raw, out bool b) ? b : fallback ?? false;
        }

        if (effectiveType == typeof(int))
        {
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback ?? 0;
        }

        if (effectiveType == typeof(float))
        {
            return float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : fallback ?? 0f;
        }

        if (effectiveType == typeof(double))
        {
            return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : fallback ?? 0.0;
        }

        if (effectiveType.IsEnum)
        {
            string trimmed = raw.Contains('.') ? raw[(raw.LastIndexOf('.') + 1)..] : raw;
            if (Enum.TryParse(effectiveType, trimmed, ignoreCase: true, out object? parsed))
            {
                return parsed;
            }

            Array values = Enum.GetValues(effectiveType);
            return values.Length > 0 ? values.GetValue(0) : fallback;
        }

        if (effectiveType == typeof(DrawColor))
        {
            if (InspectorValueParser.TryParseHexColor(raw, out DrawColorSpec spec))
            {
                return spec.ToDrawColor();
            }

            return fallback ?? new DrawColor(0.32f, 0.62f, 0.96f);
        }

        return fallback ?? GetFallbackDefault(targetType);
    }

    private static bool TryCreateDefaultInstance(Type type, out object? instance)
    {
        ConstructorInfo? parameterless = type.GetConstructor(
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
            binder: null,
            Type.EmptyTypes,
            modifiers: null);
        if (parameterless is not null)
        {
            try
            {
                instance = parameterless.Invoke(null);
                return true;
            }
            catch
            {
                instance = null;
                return false;
            }
        }

        ConstructorInfo? bestCtor = type
            .GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .OrderBy(c => c.GetParameters().Length)
            .FirstOrDefault();
        if (bestCtor is null)
        {
            instance = null;
            return false;
        }

        try
        {
            ParameterInfo[] parameters = bestCtor.GetParameters();
            object?[] args = new object?[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                args[i] = parameters[i].HasDefaultValue
                    ? parameters[i].DefaultValue
                    : GetFallbackDefault(parameters[i].ParameterType);
            }

            instance = bestCtor.Invoke(args);
            return true;
        }
        catch
        {
            instance = null;
            return false;
        }
    }

    private static object? GetFallbackDefault(Type type)
    {
        if (type == typeof(string))
        {
            return string.Empty;
        }

        if (type == typeof(DrawColor))
        {
            return new DrawColor(0.32f, 0.62f, 0.96f);
        }

        if (type.IsValueType)
        {
            return Activator.CreateInstance(type);
        }

        return null;
    }

    private static int CountDescriptions(IReadOnlyList<ElementDescription> nodes)
    {
        int total = 0;
        for (int i = 0; i < nodes.Count; i++)
        {
            total += 1 + CountDescriptions(nodes[i].Children);
        }

        return total;
    }

    private sealed class CollectibleProjectLoadContext : AssemblyLoadContext
    {
        private readonly string? dependencyDirectory;

        public CollectibleProjectLoadContext(string? dependencyDirectory)
            : base(name: "ScratchGround.Designer.LivePreview", isCollectible: true)
        {
            this.dependencyDirectory = dependencyDirectory;
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            string? name = assemblyName.Name;
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            // Always share ScratchGround.Ui and BCL/framework assemblies with the default context
            // so UiBuilder, IElementPaintAspect, ElementAspectRenderer, and DrawCommand share identity.
            // ScratchGround.Style is shared so the preview draws its aspects.
            if (string.Equals(name, "ScratchGround.Ui", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "ScratchGround.Style", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("System.", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "netstandard", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "mscorlib", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(dependencyDirectory))
            {
                string candidate = Path.Combine(dependencyDirectory, $"{name}.dll");
                if (File.Exists(candidate))
                {
                    byte[] bytes = File.ReadAllBytes(candidate);
                    using var stream = new MemoryStream(bytes, writable: false);
                    return LoadFromStream(stream);
                }
            }

            return null;
        }
    }
}
