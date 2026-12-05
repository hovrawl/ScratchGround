using ScratchGround;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Runtime;

namespace ScratchGround.Designer.Preview;

internal sealed record ComposedOverlay(
    string OverlayId,
    ElementFrame Frame,
    float OffsetX,
    float OffsetY,
    IReadOnlyDictionary<string, string> ClayPathToLogicalPath);

internal sealed class PreviewComposer : IDisposable
{
    public const string ViewportElementId = "preview-viewport";
    private const float ViewportMargin = 16f;
    private static readonly DrawColor ArtboardBorderColor = new(0.26f, 0.33f, 0.46f);
    private static readonly DrawColor SelectionBorderColor = new(0.32f, 0.72f, 1.00f, 0.96f);
    private static readonly DrawColor PaddingGuideColor = new(0.36f, 0.88f, 0.62f, 0.70f);
    private static readonly DrawColor ErrorBannerFill = new(0.32f, 0.10f, 0.13f, 0.96f);
    private static readonly DrawColor ErrorBannerBorder = new(0.84f, 0.30f, 0.34f);
    private static readonly DrawColor ErrorBannerText = new(0.98f, 0.90f, 0.92f);
    private static readonly DrawColor ImagePlaceholderFill = new(0.11f, 0.15f, 0.24f, 0.96f);
    private static readonly DrawColor ImagePlaceholderLine = new(0.32f, 0.42f, 0.62f, 0.85f);
    private static readonly DrawColor ImagePlaceholderText = new(0.74f, 0.82f, 0.94f);
    private static readonly TextStyle ErrorStyle = new("Segoe UI", 12, 600);
    private static readonly TextStyle PlaceholderStyle = new("Segoe UI", 11, 600);

    private ClayLayoutAdapter? layoutAdapter;
    private ITextLayoutMeasurer? layoutMeasurer;
    private Dictionary<string, string> clayPathToLogicalPath = new(StringComparer.Ordinal);
    private Dictionary<string, string> logicalPathToClayPath = new(StringComparer.Ordinal);
    private Dictionary<string, SceneNode> logicalPathToNode = new(StringComparer.Ordinal);
    private List<ComposedOverlay> lastOverlays = [];

    public ElementFrame? LastPreviewFrame { get; private set; }
    public IReadOnlyList<ComposedOverlay> LastOverlays => lastOverlays;
    public DrawRect LastArtboardRect { get; private set; }
    public WindowsUiSurfacePresentation? LastSurfacePresentation { get; private set; }
    public string? LastError { get; private set; }

    public static IReadOnlyList<ElementDescription> BuildDescriptions(
        SceneDocument document,
        PreviewRuntimeState? runtimeState = null) =>
        BuildDescriptions(document, out _, runtimeState);

    public static IReadOnlyList<ElementDescription> BuildDescriptions(
        SceneDocument document,
        out IReadOnlyList<string> logicalPaths,
        PreviewRuntimeState? runtimeState = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var builder = new UiBuilder();
        List<string> paths = [];
        for (int i = 0; i < document.RootNodes.Count; i++)
        {
            EmitNode(builder, document.RootNodes[i], string.Empty, i, paths, runtimeState);
        }

        logicalPaths = paths;
        return builder.Complete();
    }

    public static IReadOnlyList<ElementDescription> BuildOverlayDescriptions(
        SceneOverlay overlay,
        out IReadOnlyList<string> logicalPaths,
        PreviewRuntimeState? runtimeState = null)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        var builder = new UiBuilder();
        List<string> paths = [];
        EmitNode(builder, overlay.Root, string.Empty, 0, paths, runtimeState);
        logicalPaths = paths;
        return builder.Complete();
    }

    public static DrawRect ComputeArtboardRect(DrawRect viewport, ArtboardSpec artboard)
    {
        float width = Math.Max(1f, artboard.Width);
        float height = Math.Max(1f, artboard.Height);
        float x = viewport.X + Math.Max(ViewportMargin, (viewport.Width - width) / 2f);
        float y = viewport.Y + Math.Max(ViewportMargin, (viewport.Height - height) / 2f);
        return new DrawRect(x, y, width, height);
    }

    public static (float OffsetX, float OffsetY) ResolveOverlayPosition(
        OverlayAnchor anchor,
        ElementFrame baseFrame,
        DrawRect overlayRootBounds,
        float artboardWidth,
        float artboardHeight)
    {
        float x = anchor.OffsetX;
        float y = anchor.OffsetY;

        if (anchor.Edge != OverlayEdge.Fixed && !string.IsNullOrWhiteSpace(anchor.TargetNodeId))
        {
            ArrangedElement? target = baseFrame.Elements.FirstOrDefault(e =>
                string.Equals(e.Id, anchor.TargetNodeId, StringComparison.Ordinal));
            if (target is not null)
            {
                DrawRect tb = target.Bounds;
                switch (anchor.Edge)
                {
                    case OverlayEdge.BottomLeft:
                        x = tb.X + anchor.OffsetX;
                        y = tb.Bottom + anchor.OffsetY;
                        break;
                    case OverlayEdge.BottomRight:
                        x = tb.Right - overlayRootBounds.Width + anchor.OffsetX;
                        y = tb.Bottom + anchor.OffsetY;
                        break;
                    case OverlayEdge.TopLeft:
                        x = tb.X + anchor.OffsetX;
                        y = tb.Y - overlayRootBounds.Height + anchor.OffsetY;
                        break;
                    case OverlayEdge.Center:
                        x = tb.X + (tb.Width - overlayRootBounds.Width) / 2f + anchor.OffsetX;
                        y = tb.Y + (tb.Height - overlayRootBounds.Height) / 2f + anchor.OffsetY;
                        break;
                }
            }
        }

        float maxX = Math.Max(0f, artboardWidth - overlayRootBounds.Width);
        float maxY = Math.Max(0f, artboardHeight - overlayRootBounds.Height);
        x = Math.Clamp(x, 0f, maxX);
        y = Math.Clamp(y, 0f, maxY);
        return (x, y);
    }

    public ElementFrame PresentFrame(
        ElementFrame shellFrame,
        SceneDocument document,
        ITextLayoutMeasurer measurer,
        string? selectedElementPath = null,
        bool showDesignGuides = true,
        PreviewRuntimeState? runtimeState = null,
        string? forceVisibleOverlayId = null,
        PreviewAnimationEngine? animationEngine = null,
        SurfaceAnimationSpec? activeSurfaceAnimation = null)
    {
        ArgumentNullException.ThrowIfNull(shellFrame);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(measurer);

        if (shellFrame.Commands.Count != shellFrame.CommandSources.Count)
        {
            throw new InvalidOperationException("Command provenance must align before preview commands are composed.");
        }

        ArrangedElement viewport = shellFrame.Elements.SingleOrDefault(element => element.Id == ViewportElementId)
            ?? throw new InvalidOperationException($"The preview viewport '{ViewportElementId}' is missing from the frame.");

        DrawRect artboardRect = ComputeArtboardRect(viewport.Bounds, document.Artboard);
        WindowsUiSurfacePresentation? surfacePres = animationEngine?.SampleSurfaceAnimation(activeSurfaceAnimation);
        LastSurfacePresentation = surfacePres;
        if (surfacePres is { } sp)
        {
            float sw = Math.Max(1f, artboardRect.Width * sp.ScaleX);
            float sh = Math.Max(1f, artboardRect.Height * sp.ScaleY);
            artboardRect = new DrawRect(
                artboardRect.X + (artboardRect.Width - sw) / 2f + sp.OffsetXDips,
                artboardRect.Y + (artboardRect.Height - sh) / 2f + sp.OffsetYDips,
                sw,
                sh);
        }

        LastArtboardRect = artboardRect;
        lastOverlays = [];
        logicalPathToNode = new Dictionary<string, SceneNode>(StringComparer.Ordinal);
        CollectNodeLookup(document.RootNodes, string.Empty, logicalPathToNode);

        List<DrawCommand> previewCommands = [];
        previewCommands.Add(new PushClipCommand(viewport.Bounds));
        previewCommands.Add(new RoundedRectangleCommand(artboardRect, 6f, document.Artboard.BackgroundColor.ToDrawColor()));
        previewCommands.Add(new RoundedBorderCommand(artboardRect, 6f, 1f, ArtboardBorderColor));

        try
        {
            ClayLayoutAdapter adapter = EnsureAdapter(measurer);
            IReadOnlyList<ElementDescription> descriptions = BuildDescriptions(document, out IReadOnlyList<string> logicalPaths, runtimeState);
            ElementFrame arranged = adapter.Arrange(descriptions, Math.Max(1f, document.Artboard.Width), Math.Max(1f, document.Artboard.Height));
            RebuildPathMaps(arranged, logicalPaths);
            if (animationEngine is not null)
            {
                arranged = animationEngine.ApplyToBaseFrame(arranged, document, logicalPathToClayPath, runtimeState);
            }

            LastPreviewFrame = arranged;
            LastError = null;

            previewCommands.Add(new PushClipCommand(artboardRect));
            foreach (DrawCommand command in arranged.Commands)
            {
                previewCommands.Add(TranslateCommand(command, artboardRect.X, artboardRect.Y));
            }

            AppendNodeAspectOverlays(previewCommands, arranged, artboardRect.X, artboardRect.Y);

            // Compose visible anchored overlays above base frame
            foreach (SceneOverlay overlay in document.Overlays)
            {
                bool visible = (runtimeState?.IsOverlayVisible(overlay) ?? false) ||
                               string.Equals(overlay.Id, forceVisibleOverlayId, StringComparison.Ordinal);
                if (!visible)
                {
                    continue;
                }

                IReadOnlyList<ElementDescription> overlayDescs = BuildOverlayDescriptions(
                    overlay, out IReadOnlyList<string> overlayPaths, runtimeState);
                if (overlayDescs.Count == 0)
                {
                    continue;
                }

                ElementFrame overlayFrame = adapter.Arrange(overlayDescs, artboardRect.Width, artboardRect.Height);
                DrawRect rootBounds = overlayFrame.Elements.Count > 0
                    ? overlayFrame.Elements[0].Bounds
                    : new DrawRect(0, 0, 0, 0);

                (float ox, float oy) = ResolveOverlayPosition(
                    overlay.Anchor, arranged, rootBounds, artboardRect.Width, artboardRect.Height);

                if (animationEngine is not null)
                {
                    overlayFrame = animationEngine.ApplyToOverlayFrame(overlayFrame, overlay.Id, document, runtimeState);
                }

                var overlayMap = BuildPathMap(overlayFrame, overlayPaths);
                lastOverlays.Add(new ComposedOverlay(overlay.Id, overlayFrame, ox, oy, overlayMap));

                foreach (DrawCommand cmd in overlayFrame.Commands)
                {
                    previewCommands.Add(TranslateCommand(cmd, artboardRect.X + ox, artboardRect.Y + oy));
                }
            }

            if (showDesignGuides && !string.IsNullOrWhiteSpace(selectedElementPath))
            {
                AppendSelectionGuides(previewCommands, arranged, selectedElementPath, artboardRect.X, artboardRect.Y);
            }

            previewCommands.Add(new PopClipCommand());
        }
        catch (Exception ex)
        {
            LastPreviewFrame = null;
            LastError = ex.Message;

            DrawRect bannerRect = new(
                viewport.Bounds.X + 16f,
                viewport.Bounds.Y + 16f,
                Math.Max(120f, viewport.Bounds.Width - 32f),
                64f);
            previewCommands.Add(new RoundedRectangleCommand(bannerRect, 8f, ErrorBannerFill));
            previewCommands.Add(new RoundedBorderCommand(bannerRect, 8f, 1f, ErrorBannerBorder));
            previewCommands.Add(new TextBoxCommand(
                $"Preview layout error: {ex.Message}",
                ErrorStyle,
                new DrawRect(bannerRect.X + 12f, bannerRect.Y + 10f, Math.Max(0f, bannerRect.Width - 24f), Math.Max(0f, bannerRect.Height - 20f)),
                Wrap: true,
                ErrorBannerText));
        }

        previewCommands.Add(new PopClipCommand());

        return SpliceIntoViewport(shellFrame, viewport, previewCommands);
    }

    public PreviewHitResult? HitTest(double viewportXDips, double viewportYDips)
    {
        if (LastPreviewFrame is null || !Contains(LastArtboardRect, viewportXDips, viewportYDips))
        {
            return null;
        }

        double localX = viewportXDips - LastArtboardRect.X;
        double localY = viewportYDips - LastArtboardRect.Y;

        // Check overlays top-to-bottom BEFORE the base frame.
        for (int overlayIndex = lastOverlays.Count - 1; overlayIndex >= 0; overlayIndex--)
        {
            ComposedOverlay overlay = lastOverlays[overlayIndex];
            double ox = localX - overlay.OffsetX;
            double oy = localY - overlay.OffsetY;
            for (int index = overlay.Frame.Elements.Count - 1; index >= 0; index--)
            {
                ArrangedElement element = overlay.Frame.Elements[index];
                if (Contains(element.Bounds, ox, oy))
                {
                    string logicalPath = overlay.ClayPathToLogicalPath.TryGetValue(element.Path, out string? mapped)
                        ? mapped
                        : element.Path;
                    DrawRect artboardBounds = TranslateRect(element.Bounds, overlay.OffsetX, overlay.OffsetY);
                    return new PreviewHitResult(
                        logicalPath,
                        element.Options.Interaction?.Action,
                        artboardBounds,
                        IsOverlay: true,
                        OverlayId: overlay.OverlayId);
                }
            }
        }

        // Search base frame in reverse arranged order so the deepest child covering the point wins.
        for (int index = LastPreviewFrame.Elements.Count - 1; index >= 0; index--)
        {
            ArrangedElement element = LastPreviewFrame.Elements[index];
            if (Contains(element.Bounds, localX, localY))
            {
                string logicalPath = clayPathToLogicalPath.TryGetValue(element.Path, out string? mapped)
                    ? mapped
                    : element.Path;
                return new PreviewHitResult(
                    logicalPath,
                    element.Options.Interaction?.Action,
                    element.Bounds);
            }
        }

        return null;
    }

    public void Dispose()
    {
        layoutAdapter?.Dispose();
        layoutAdapter = null;
        layoutMeasurer = null;
    }

    private void RebuildPathMaps(ElementFrame arranged, IReadOnlyList<string> logicalPaths)
    {
        clayPathToLogicalPath = BuildPathMap(arranged, logicalPaths);
        logicalPathToClayPath = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> pair in clayPathToLogicalPath)
        {
            logicalPathToClayPath[pair.Value] = pair.Key;
        }
    }

    private static Dictionary<string, string> BuildPathMap(ElementFrame arranged, IReadOnlyList<string> logicalPaths)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        int count = Math.Min(arranged.Elements.Count, logicalPaths.Count);
        for (int i = 0; i < count; i++)
        {
            map[arranged.Elements[i].Path] = logicalPaths[i];
        }
        return map;
    }

    private void AppendSelectionGuides(
        List<DrawCommand> commands,
        ElementFrame arranged,
        string selectedElementPath,
        float originX,
        float originY)
    {
        string targetClayPath = logicalPathToClayPath.TryGetValue(selectedElementPath, out string? mapped)
            ? mapped
            : selectedElementPath;
        ArrangedElement? selected = arranged.Elements.FirstOrDefault(e =>
            string.Equals(e.Path, targetClayPath, StringComparison.Ordinal));
        if (selected is null)
        {
            return;
        }

        DrawRect bounds = TranslateRect(selected.Bounds, originX, originY);
        float radius = selected.Options.Background?.Radius ?? selected.Options.Border?.Radius ?? 0f;
        commands.Add(new RoundedBorderCommand(bounds, radius, 2f, SelectionBorderColor));

        float padding = selected.Options.Layout.Padding;
        if (padding > 0f && bounds.Width > padding * 2f && bounds.Height > padding * 2f)
        {
            DrawRect inner = new(
                bounds.X + padding,
                bounds.Y + padding,
                bounds.Width - padding * 2f,
                bounds.Height - padding * 2f);
            commands.Add(new RoundedBorderCommand(inner, Math.Max(0f, radius - padding), 1f, PaddingGuideColor));
        }
    }

    internal static bool Contains(DrawRect rect, double x, double y) =>
        x >= rect.X && x <= rect.Right && y >= rect.Y && y <= rect.Bottom;

    private ClayLayoutAdapter EnsureAdapter(ITextLayoutMeasurer measurer)
    {
        if (layoutAdapter is not null && ReferenceEquals(layoutMeasurer, measurer))
        {
            return layoutAdapter;
        }

        layoutAdapter?.Dispose();
        layoutAdapter = new ClayLayoutAdapter(measurer);
        layoutMeasurer = measurer;
        return layoutAdapter;
    }

    private static void EmitNode(
        UiBuilder builder,
        SceneNode node,
        string parentPath,
        int siblingIndex,
        List<string> logicalPaths,
        PreviewRuntimeState? runtimeState)
    {
        string segment = SceneDocumentMutations.GetSegment(node, siblingIndex);
        string currentPath = SceneDocumentMutations.CombinePath(parentPath, segment);
        if (runtimeState is not null && !runtimeState.IsNodeVisible(node, currentPath))
        {
            return;
        }

        SceneNode effective = runtimeState is not null ? runtimeState.ResolveNode(node, currentPath) : node;
        string? normalizedId = string.IsNullOrWhiteSpace(effective.Id) ? null : effective.Id.Trim();
        logicalPaths.Add(currentPath);

        using (builder.OpenElement(normalizedId, effective.ToElementOptions()))
        {
            for (int i = 0; i < effective.Children.Count; i++)
            {
                EmitNode(builder, effective.Children[i], currentPath, i, logicalPaths, runtimeState);
            }
        }
    }

    private static void CollectNodeLookup(IReadOnlyList<SceneNode> nodes, string parentPath, Dictionary<string, SceneNode> map)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            SceneNode node = nodes[i];
            string path = SceneDocumentMutations.CombinePath(parentPath, SceneDocumentMutations.GetSegment(node, i));
            map[path] = node;
            CollectNodeLookup(node.Children, path, map);
        }
    }

    private void AppendNodeAspectOverlays(List<DrawCommand> commands, ElementFrame arranged, float originX, float originY)
    {
        foreach (ArrangedElement element in arranged.Elements)
        {
            if (!clayPathToLogicalPath.TryGetValue(element.Path, out string? logicalPath) ||
                !logicalPathToNode.TryGetValue(logicalPath, out SceneNode? node))
            {
                continue;
            }

            DrawRect rect = TranslateRect(element.Bounds, originX, originY);
            if (node.Image is { } img && rect.Width >= 8f && rect.Height >= 8f)
            {
                commands.Add(new RoundedRectangleCommand(rect, Math.Max(0f, img.Radius), ImagePlaceholderFill));
                commands.Add(new LineSegmentCommand(rect.X + 4f, rect.Y + 4f, rect.Right - 4f, rect.Bottom - 4f, 1f, ImagePlaceholderLine));
                commands.Add(new LineSegmentCommand(rect.Right - 4f, rect.Y + 4f, rect.X + 4f, rect.Bottom - 4f, 1f, ImagePlaceholderLine));
                string label = string.IsNullOrWhiteSpace(img.SourcePath) ? img.PlaceholderLabel : Path.GetFileName(img.SourcePath);
                commands.Add(new TextBoxCommand(
                    label,
                    PlaceholderStyle,
                    new DrawRect(rect.X + 6f, rect.Y + 6f, Math.Max(0f, rect.Width - 12f), Math.Max(0f, rect.Height - 12f)),
                    Wrap: false,
                    ImagePlaceholderText));
            }

            if (node.EditableText is { } editable && rect.Height >= 12f)
            {
                float pad = Math.Max(4f, node.Layout.Padding);
                float caretX = rect.X + pad;
                float caretTop = rect.Y + Math.Min(pad, rect.Height * 0.25f);
                float caretBottom = rect.Bottom - Math.Min(pad, rect.Height * 0.25f);
                if (caretBottom > caretTop)
                {
                    commands.Add(new LineSegmentCommand(caretX, caretTop, caretX, caretBottom, 1.5f, editable.EffectiveCaretColor.ToDrawColor()));
                }
            }
        }
    }

    private static ElementFrame SpliceIntoViewport(
        ElementFrame frame,
        ArrangedElement viewport,
        IReadOnlyList<DrawCommand> injectedCommands)
    {
        int insertionIndex = -1;
        int lastViewportCommandIndex = -1;
        for (int index = 0; index < frame.CommandSources.Count; index++)
        {
            if (frame.CommandSources[index].ElementPath == viewport.Path)
            {
                lastViewportCommandIndex = index + 1;
                if (frame.Commands[index] is RoundedBorderCommand)
                {
                    insertionIndex = index;
                    break;
                }
            }
        }

        if (insertionIndex < 0)
        {
            insertionIndex = lastViewportCommandIndex;
        }

        if (insertionIndex < 0)
        {
            throw new InvalidOperationException("The preview viewport must produce a drawing command before composition.");
        }

        var commands = new List<DrawCommand>(frame.Commands.Count + injectedCommands.Count);
        commands.AddRange(frame.Commands.Take(insertionIndex));
        commands.AddRange(injectedCommands);
        commands.AddRange(frame.Commands.Skip(insertionIndex));

        var sources = new List<DrawCommandSource>(frame.CommandSources.Count + injectedCommands.Count);
        sources.AddRange(frame.CommandSources.Take(insertionIndex));
        sources.AddRange(Enumerable.Repeat(new DrawCommandSource(viewport.Path), injectedCommands.Count));
        sources.AddRange(frame.CommandSources.Skip(insertionIndex));

        return frame with
        {
            Commands = Array.AsReadOnly(commands.ToArray()),
            CommandSources = Array.AsReadOnly(sources.ToArray())
        };
    }

    internal static DrawCommand TranslateCommand(DrawCommand command, float dx, float dy) => command switch
    {
        RoundedRectangleCommand rect => rect with { Bounds = TranslateRect(rect.Bounds, dx, dy) },
        RoundedBorderCommand border => border with { Bounds = TranslateRect(border.Bounds, dx, dy) },
        TextBoxCommand text => text with { Bounds = TranslateRect(text.Bounds, dx, dy) },
        ImageCommand image => image with { Bounds = TranslateRect(image.Bounds, dx, dy) },
        TextEditorCommand editor => editor with { Bounds = TranslateRect(editor.Bounds, dx, dy) },
        PushClipCommand clip => clip with { Bounds = TranslateRect(clip.Bounds, dx, dy) },
        LineSegmentCommand line => line with
        {
            StartX = line.StartX + dx,
            StartY = line.StartY + dy,
            EndX = line.EndX + dx,
            EndY = line.EndY + dy
        },
        _ => command
    };

    private static DrawRect TranslateRect(DrawRect rect, float dx, float dy) =>
        new(rect.X + dx, rect.Y + dy, rect.Width, rect.Height);
}
