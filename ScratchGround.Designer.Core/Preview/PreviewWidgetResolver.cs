using ScratchGround.Designer.Model;
using ScratchGround.Designer.Project;
using ScratchGround.Designer.Runtime;
using ScratchGround.Designer.Widgets;

namespace ScratchGround.Designer.Preview;

/// <summary>
/// Resolves <see cref="WidgetInvocationSpec"/> nodes to cached AST-imported
/// <see cref="WidgetImportResult"/> snapshots so <see cref="PreviewComposer"/>
/// can recursively render nested widgets without re-parsing C# on every frame.
/// </summary>
internal sealed class PreviewWidgetResolver
{
    private sealed record CacheEntry(DateTime LastWriteUtc, WidgetImportResult Result);

    private readonly Dictionary<string, CacheEntry> cache = new(StringComparer.Ordinal);
    private ProjectWorkspace? workspace;
    private IReadOnlyList<WidgetDescriptor> widgets = Array.Empty<WidgetDescriptor>();
    private IReadOnlyList<ProjectModelDescriptor> models = Array.Empty<ProjectModelDescriptor>();
    private Func<WidgetDescriptor, string?>? sourceProvider;

    public PreviewWidgetResolver()
    {
    }

    public PreviewWidgetResolver(ProjectWorkspace workspace)
    {
        Update(workspace);
    }

    public PreviewWidgetResolver(
        IReadOnlyList<WidgetDescriptor> widgets,
        IReadOnlyList<ProjectModelDescriptor>? models = null,
        Func<WidgetDescriptor, string?>? sourceProvider = null)
    {
        Update(widgets, models, sourceProvider);
    }

    public void Update(ProjectWorkspace? projectWorkspace, IReadOnlyList<WidgetDescriptor>? extraWidgets = null)
    {
        workspace = projectWorkspace;
        models = projectWorkspace?.Models ?? Array.Empty<ProjectModelDescriptor>();
        sourceProvider = null;

        if (projectWorkspace is not null && extraWidgets is { Count: > 0 })
        {
            var merged = new Dictionary<string, WidgetDescriptor>(StringComparer.Ordinal);
            foreach (WidgetDescriptor w in projectWorkspace.Widgets)
            {
                merged[w.Id] = w;
            }

            foreach (WidgetDescriptor w in extraWidgets)
            {
                merged.TryAdd(w.Id, w);
            }

            widgets = merged.Values.ToArray();
        }
        else if (projectWorkspace is not null)
        {
            widgets = projectWorkspace.Widgets;
        }
        else
        {
            widgets = extraWidgets ?? Array.Empty<WidgetDescriptor>();
        }

        cache.Clear();
    }

    public void Update(
        IReadOnlyList<WidgetDescriptor> discoveredWidgets,
        IReadOnlyList<ProjectModelDescriptor>? projectModels = null,
        Func<WidgetDescriptor, string?>? customSourceProvider = null)
    {
        workspace = null;
        widgets = discoveredWidgets ?? Array.Empty<WidgetDescriptor>();
        models = projectModels ?? Array.Empty<ProjectModelDescriptor>();
        sourceProvider = customSourceProvider;
        cache.Clear();
    }

    public void Invalidate() => cache.Clear();

    public WidgetDescriptor? FindDescriptor(WidgetInvocationSpec invocation)
    {
        ArgumentNullException.ThrowIfNull(invocation);
        if (widgets.Count == 0)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(invocation.Namespace))
        {
            WidgetDescriptor? exactWithNs = widgets.FirstOrDefault(w =>
                string.Equals(w.MethodName, invocation.MethodName, StringComparison.Ordinal) &&
                string.Equals(w.Namespace, invocation.Namespace, StringComparison.Ordinal) &&
                (string.Equals(w.DeclaringTypeName, invocation.DeclaringType, StringComparison.Ordinal) ||
                 w.DeclaringTypeName.EndsWith("." + invocation.DeclaringType, StringComparison.Ordinal)));
            if (exactWithNs is not null)
            {
                return exactWithNs;
            }
        }

        WidgetDescriptor? byTypeAndMethod = widgets.FirstOrDefault(w =>
            string.Equals(w.MethodName, invocation.MethodName, StringComparison.Ordinal) &&
            (string.Equals(w.DeclaringTypeName, invocation.DeclaringType, StringComparison.Ordinal) ||
             w.DeclaringTypeName.EndsWith("." + invocation.DeclaringType, StringComparison.Ordinal)));
        if (byTypeAndMethod is not null)
        {
            return byTypeAndMethod;
        }

        return widgets.FirstOrDefault(w =>
            string.Equals(w.MethodName, invocation.MethodName, StringComparison.Ordinal));
    }

    public bool TryResolve(
        WidgetInvocationSpec invocation,
        out string widgetKey,
        out WidgetDescriptor? descriptor,
        out WidgetImportResult? result)
    {
        ArgumentNullException.ThrowIfNull(invocation);
        widgetKey = string.Empty;
        descriptor = null;
        result = null;

        descriptor = FindDescriptor(invocation);
        if (descriptor is null)
        {
            return false;
        }

        widgetKey = descriptor.Id;
        DateTime stamp = GetTimestampUtc(descriptor);
        if (cache.TryGetValue(descriptor.Id, out CacheEntry? cached) && cached.LastWriteUtc == stamp)
        {
            result = cached.Result;
            return cached.Result.Succeeded && cached.Result.Document is not null;
        }

        WidgetImportResult imported = ImportDescriptor(descriptor);
        cache[descriptor.Id] = new CacheEntry(stamp, imported);
        result = imported;
        return imported.Succeeded && imported.Document is not null;
    }

    public bool TryResolve(
        WidgetInvocationSpec invocation,
        out string widgetKey,
        out WidgetImportResult? result) =>
        TryResolve(invocation, out widgetKey, out _, out result);

    public static PreviewRuntimeState CreateNestedRuntimeState(
        WidgetImportResult imported,
        WidgetInvocationSpec invocation,
        PreviewRuntimeState? parentRuntimeState,
        string? itemVariableName,
        IReadOnlyDictionary<string, string>? itemValues,
        int? itemIndex,
        bool descriptorAcceptsId = true,
        string? callSiteId = null)
    {
        ArgumentNullException.ThrowIfNull(imported);
        ArgumentNullException.ThrowIfNull(invocation);

        SceneDocument doc = imported.Document ?? new SceneDocument();
        var nested = new PreviewRuntimeState(doc);
        nested.SyncModelSchema(imported.BoundModel);

        // 1. Inherit parent model values (for shared model properties or ambient state)
        if (parentRuntimeState is not null)
        {
            foreach (KeyValuePair<string, string> kvp in parentRuntimeState.ModelValues)
            {
                nested.SetModelValue(kvp.Key, kvp.Value);
            }

            foreach (KeyValuePair<string, string> kvp in parentRuntimeState.Values)
            {
                if (nested.GetValue(kvp.Key) is not null)
                {
                    nested.SetValue(kvp.Key, kvp.Value);
                }
            }
        }

        // 2. Overlay active repeater item values (e.g. foreach (var book in Model.Books) { DescribeBookCard(ui, book); })
        if (itemValues is not null)
        {
            foreach (KeyValuePair<string, string> kvp in itemValues)
            {
                if (!string.IsNullOrWhiteSpace(kvp.Key))
                {
                    nested.SetModelValue(kvp.Key, kvp.Value);
                }
            }
        }

        // 3. Overlay call-site arguments from WidgetInvocationSpec.Arguments
        bool promotedIdAsFirstArg = !descriptorAcceptsId && invocation.AcceptsId && !string.IsNullOrWhiteSpace(callSiteId);
        if (promotedIdAsFirstArg && imported.Parameters.Count > 0)
        {
            string firstParam = imported.Parameters[0].Name;
            if (!string.Equals(firstParam, imported.ModelParameterName, StringComparison.Ordinal))
            {
                nested.SetModelValue(firstParam, callSiteId!);
            }
        }

        if (invocation.Arguments is { Count: > 0 } args)
        {
            ApplyCallSiteArguments(
                nested,
                imported,
                args,
                parentRuntimeState,
                itemVariableName,
                itemValues,
                itemIndex,
                positionalOffset: promotedIdAsFirstArg ? 1 : 0);
        }

        // 4. Overlay explicit per-node designer mock values (highest priority)
        if (invocation.MockValues is { Count: > 0 } mocks)
        {
            foreach (KeyValuePair<string, string> kvp in mocks)
            {
                if (!string.IsNullOrWhiteSpace(kvp.Key))
                {
                    nested.SetModelValue(kvp.Key, kvp.Value ?? string.Empty);
                }
            }
        }

        bool Told(string parameter) => nested.ModelValues.TryGetValue(parameter, out string? value) && value == "true";
        nested.WidgetPointer = (Told("hovered"), Told("pressed"));
        return nested;
    }

    private static void ApplyCallSiteArguments(
        PreviewRuntimeState nested,
        WidgetImportResult imported,
        IReadOnlyDictionary<string, string> args,
        PreviewRuntimeState? parentRuntimeState,
        string? itemVariableName,
        IReadOnlyDictionary<string, string>? itemValues,
        int? itemIndex,
        int positionalOffset = 0)
    {
        // Build positional parameter mapping (excluding leading id if already omitted by WidgetDescriptor)
        IReadOnlyList<WidgetParameterDescriptor> parameters = imported.Parameters;
        foreach (KeyValuePair<string, string> kvp in args)
        {
            string key = kvp.Key;
            string rawValue = kvp.Value ?? string.Empty;
            string? targetName = null;

            if (key.StartsWith("$arg", StringComparison.Ordinal) &&
                int.TryParse(key["$arg".Length..], out int posIdx) &&
                posIdx + positionalOffset >= 0 &&
                posIdx + positionalOffset < parameters.Count)
            {
                targetName = parameters[posIdx + positionalOffset].Name;
            }
            else
            {
                targetName = key;
            }

            if (string.IsNullOrWhiteSpace(targetName) ||
                string.Equals(targetName, imported.ModelParameterName, StringComparison.Ordinal))
            {
                continue;
            }

            string resolved = ResolveArgumentValue(rawValue, parentRuntimeState, itemVariableName, itemValues, itemIndex);
            if (!string.IsNullOrWhiteSpace(resolved) || rawValue == "\"\"")
            {
                nested.SetModelValue(targetName, resolved);
            }
        }
    }

    private static string ResolveArgumentValue(
        string raw,
        PreviewRuntimeState? parentRuntimeState,
        string? itemVariableName,
        IReadOnlyDictionary<string, string>? itemValues,
        int? itemIndex)
    {
        string trimmed = raw.Trim();
        if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[^1] == '"')
        {
            return trimmed.Contains('\\') && Microsoft.CodeAnalysis.CSharp.SyntaxFactory.ParseExpression(trimmed) is
                Microsoft.CodeAnalysis.CSharp.Syntax.LiteralExpressionSyntax { Token.Value: string text } ? text : trimmed[1..^1];
        }

        if (trimmed is "true" or "false")
        {
            return trimmed;
        }

        if (parentRuntimeState is not null)
        {
            string candidate = trimmed;
            if (candidate.StartsWith("model.", StringComparison.OrdinalIgnoreCase))
            {
                candidate = candidate["model.".Length..];
            }

            string fromParent = parentRuntimeState.ResolveBoundText(
                candidate,
                fallback: string.Empty,
                itemVariableName,
                itemValues,
                itemIndex);
            if (!string.IsNullOrEmpty(fromParent))
            {
                return fromParent;
            }
        }

        if (trimmed is "default" or "default!" or "null")
        {
            return string.Empty;
        }

        // Trim numeric suffixes like 12f
        if (trimmed.Length > 1 && (trimmed[^1] == 'f' || trimmed[^1] == 'F') &&
            float.TryParse(trimmed[..^1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _))
        {
            return trimmed[..^1];
        }

        return trimmed;
    }

    private WidgetImportResult ImportDescriptor(WidgetDescriptor descriptor)
    {
        if (sourceProvider is not null)
        {
            string? src = sourceProvider(descriptor);
            if (!string.IsNullOrWhiteSpace(src))
            {
                return CSharpSceneImporter.ImportWidgetFromSource(
                    src,
                    descriptor.DeclaringTypeName,
                    descriptor.MethodName,
                    models,
                    descriptor.Parameters.Count + (descriptor.AcceptsId ? 1 : 0));
            }
        }

        if (workspace is not null)
        {
            return CSharpSceneImporter.ImportWidget(workspace, descriptor);
        }

        if (!string.IsNullOrWhiteSpace(descriptor.SourceFilePath) && File.Exists(descriptor.SourceFilePath))
        {
            string src = File.ReadAllText(descriptor.SourceFilePath);
            return CSharpSceneImporter.ImportWidgetFromSource(
                src,
                descriptor.DeclaringTypeName,
                descriptor.MethodName,
                models,
                descriptor.Parameters.Count + (descriptor.AcceptsId ? 1 : 0));
        }

        return new WidgetImportResult(
            false,
            null,
            null,
            null,
            descriptor.Parameters,
            Array.Empty<string>(),
            $"No source available for widget '{descriptor.DisplayName}'.");
    }

    private DateTime GetTimestampUtc(WidgetDescriptor descriptor)
    {
        if (sourceProvider is not null || string.IsNullOrWhiteSpace(descriptor.SourceFilePath))
        {
            return DateTime.MinValue;
        }

        try
        {
            return File.Exists(descriptor.SourceFilePath)
                ? File.GetLastWriteTimeUtc(descriptor.SourceFilePath)
                : DateTime.MinValue;
        }
        catch (IOException)
        {
            return DateTime.MinValue;
        }
    }
}
