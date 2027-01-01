using ScratchGround;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Project;
using ScratchGround.Designer.Runtime;
using ScratchGround.Designer.Shell;
using ScratchGround.Designer.Style;
using ScratchGround.Designer.Widgets;
using ScratchGround.Style;

namespace ScratchGround.Designer.Preview;

internal sealed record ComposedOverlay(
    string OverlayId,
    ElementFrame Frame,
    float OffsetX,
    float OffsetY,
    IReadOnlyDictionary<string, string> ClayPathToLogicalPath);

/// <summary>Draws what a scene's elements are painted with, sharp at the canvas's zoom.</summary>
internal sealed class PreviewPainter : StyleAspectRenderer
{
    private static readonly DrawColor Missing = new(0.98f, 0.70f, 0.22f, 0.95f);

    internal ProjectPieces? Pieces { get; set; }

    internal float Density { get; set; } = 1;

    public override IReadOnlyList<DrawCommand> CreateBackgroundCommands(ArrangedElement element)
    {
        IReadOnlyList<DrawCommand> commands = base.CreateBackgroundCommands(element);
        if (element.Options.PaintAspects.OfType<PaintedSpecAspect>().FirstOrDefault() is not { } painted)
        {
            return commands;
        }

        if (Pieces?.Find(painted.Painted) is not { } found)
        {
            return [.. commands, new RoundedBorderCommand(element.Bounds, 0, 1, Missing)];
        }

        // Painted in steps, so a pinch doesn't paint everything again at every zoom it passes through.
        float density = Math.Clamp(MathF.Ceiling(Density * 2) / 2, 0.5f, 4);
        SlicedFrame? frame = found.Source.Painted.Frame(found.Piece.Name, element.Bounds.Width, element.Bounds.Height, density);
        return frame is null ? commands : [.. commands, .. frame.ForPixelScale(MathF.Max(Density, 0.1f)).Commands(element.Bounds)];
    }
}

internal sealed class PreviewComposer : IDisposable
{
    public const string ViewportElementId = "preview-viewport";
    public const int MaxWidgetRecursionDepth = 8;
    private const float ViewportMargin = 16f;
    private static readonly DrawColor OverflowOutlineColor = new(0.95f, 0.30f, 0.32f, 0.95f);
    private static readonly DrawColor WarningOutlineColor = new(0.98f, 0.70f, 0.22f, 0.95f);
    private static readonly DrawColor ErrorBannerFill = new(0.32f, 0.10f, 0.13f, 0.96f);
    private static readonly DrawColor ErrorBannerBorder = new(0.84f, 0.30f, 0.34f);
    private static readonly DrawColor ErrorBannerText = new(0.98f, 0.90f, 0.92f);
    private static readonly DrawColor ImagePlaceholderFill = new(0.11f, 0.15f, 0.24f, 0.96f);
    private static readonly DrawColor ImagePlaceholderLine = new(0.32f, 0.42f, 0.62f, 0.85f);
    private static readonly DrawColor ImagePlaceholderText = new(0.74f, 0.82f, 0.94f);
    private static readonly TextStyle ErrorStyle = new("Segoe UI", 12, 600);
    private static readonly TextStyle PlaceholderStyle = new("Segoe UI", 11, 600);

    // The Designer's own marks over the artboard take its theme; what the scene draws never does.
    private DesignerTheme look = DesignerTheme.Dark;
    private readonly PreviewPainter painter = new();
    private UiLayout? layoutAdapter;
    private ITextLayoutMeasurer? layoutMeasurer;
    private Dictionary<string, string> clayPathToLogicalPath = new(StringComparer.Ordinal);
    private Dictionary<string, string> logicalPathToClayPath = new(StringComparer.Ordinal);
    private Dictionary<string, SceneNode> logicalPathToNode = new(StringComparer.Ordinal);
    private List<ComposedOverlay> lastOverlays = [];
    private float lastScaleX = 1f;
    private float lastScaleY = 1f;

    /// <summary>The project's pieces, which painted elements are drawn with.</summary>
    internal ProjectPieces? Pieces
    {
        get => painter.Pieces;
        set => painter.Pieces = value;
    }

    /// <summary>The screen's pixels per logical unit.</summary>
    internal float PixelScale { get; set; } = 1;

    public const float MinZoom = 0.25f;
    public const float MaxZoom = 3.0f;

    public ElementFrame? LastPreviewFrame { get; private set; }

    /// <summary>What didn't fit in the last preview, from its resting layout (before animation).</summary>
    public IReadOnlyList<LayoutOverflow> LastOverflow { get; private set; } = Array.Empty<LayoutOverflow>();

    /// <summary>Whether design mode outlines the content in <see cref="LastOverflow"/> on the canvas.</summary>
    public bool ShowOverflow { get; set; } = true;
    public IReadOnlyList<ComposedOverlay> LastOverlays => lastOverlays;
    public DrawRect LastArtboardRect { get; private set; }
    public PreviewSurfacePresentation? LastSurfacePresentation { get; private set; }
    public string? LastError { get; private set; }
    public int LastLiveWidgetCount { get; private set; }
    public int LastLiveAspectCommandCount { get; private set; }
    public float Zoom { get; private set; } = 1f;
    public float PanX { get; private set; }
    public float PanY { get; private set; }

    public void SetZoom(float zoom)
    {
        Zoom = float.IsFinite(zoom) ? Math.Clamp(zoom, MinZoom, MaxZoom) : 1f;
    }

    public void ZoomBy(float factor)
    {
        if (float.IsFinite(factor) && factor > 0f)
        {
            SetZoom(Zoom * factor);
        }
    }

    public void PanBy(float deltaX, float deltaY)
    {
        if (float.IsFinite(deltaX)) PanX += deltaX;
        if (float.IsFinite(deltaY)) PanY += deltaY;
    }

    /// <summary>The preview's bounds and artboard when it was last drawn, for zooming about a point.</summary>
    public DrawRect LastViewportBounds { get; private set; }

    public ArtboardSpec? LastArtboard { get; private set; }

    /// <summary>Zooms by <paramref name="factor"/> keeping the artboard point under (<paramref name="x"/>,
    /// <paramref name="y"/>) where it is, as a pinch or a zoom at the pointer should. Before the preview has been
    /// drawn it zooms about the centre.</summary>
    public void ZoomAt(float factor, float x, float y)
    {
        if (!float.IsFinite(factor) || factor <= 0f)
        {
            return;
        }

        if (LastArtboard is not { } artboard || LastViewportBounds.Width <= 0 || !float.IsFinite(x) || !float.IsFinite(y))
        {
            ZoomBy(factor);
            return;
        }

        DrawRect before = ComputeArtboardRect(LastViewportBounds, artboard, Zoom, PanX, PanY);
        float u = (x - before.X) / before.Width;
        float v = (y - before.Y) / before.Height;
        SetZoom(Zoom * factor);
        DrawRect after = ComputeArtboardRect(LastViewportBounds, artboard, Zoom, PanX, PanY);
        PanBy(x - u * after.Width - after.X, y - v * after.Height - after.Y);
    }

    /// <summary>Zooms out, never in, until the whole artboard fits the viewport with a small margin, and centres it.
    /// Returns false when it already fits at the current zoom.</summary>
    public bool FitIfLarger(DrawRect viewport, ArtboardSpec artboard)
    {
        if (viewport.Width <= 0 || viewport.Height <= 0 || artboard.Width <= 0 || artboard.Height <= 0)
        {
            return false;
        }

        const float margin = 16f;
        float fit = MathF.Min((viewport.Width - 2 * margin) / artboard.Width, (viewport.Height - 2 * margin) / artboard.Height);
        if (fit >= Zoom)
        {
            return false;
        }

        SetZoom(fit);
        PanX = 0f;
        PanY = 0f;
        return true;
    }

    public void ResetView()
    {
        Zoom = 1f;
        PanX = 0f;
        PanY = 0f;
    }

    public static IReadOnlyList<ElementDescription> BuildDescriptions(
        SceneDocument document,
        PreviewRuntimeState? runtimeState = null,
        LiveProjectAssemblyHost? liveAssemblyHost = null,
        PreviewWidgetResolver? widgetResolver = null) =>
        BuildDescriptions(document, out _, runtimeState, liveAssemblyHost, out _, widgetResolver);

    public static IReadOnlyList<ElementDescription> BuildDescriptions(
        SceneDocument document,
        out IReadOnlyList<string> logicalPaths,
        PreviewRuntimeState? runtimeState = null,
        PreviewWidgetResolver? widgetResolver = null) =>
        BuildDescriptions(document, out logicalPaths, runtimeState, liveAssemblyHost: null, out _, widgetResolver);

    public static IReadOnlyList<ElementDescription> BuildDescriptions(
        SceneDocument document,
        out IReadOnlyList<string> logicalPaths,
        PreviewRuntimeState? runtimeState,
        LiveProjectAssemblyHost? liveAssemblyHost,
        out HashSet<string> liveRenderedWidgetPaths,
        PreviewWidgetResolver? widgetResolver = null,
        UiViewport? viewport = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        // Live widgets read ui.Viewport the way they do in an app: the artboard, or the size being checked.
        var builder = new UiBuilder { Viewport = viewport ?? ArtboardViewport(document.Artboard) };
        List<string> paths = [];
        liveRenderedWidgetPaths = new HashSet<string>(StringComparer.Ordinal);
        var activeWidgetStack = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < document.RootNodes.Count; i++)
        {
            EmitNode(
                builder,
                document.RootNodes[i],
                string.Empty,
                i,
                paths,
                runtimeState,
                liveAssemblyHost,
                liveRenderedWidgetPaths,
                widgetResolver: widgetResolver,
                activeWidgetStack: activeWidgetStack,
                widgetDepth: 0);
        }

        logicalPaths = paths;
        return builder.Complete();
    }

    public static IReadOnlyList<ElementDescription> BuildOverlayDescriptions(
        SceneOverlay overlay,
        out IReadOnlyList<string> logicalPaths,
        PreviewRuntimeState? runtimeState = null,
        LiveProjectAssemblyHost? liveAssemblyHost = null,
        HashSet<string>? liveRenderedWidgetPaths = null,
        PreviewWidgetResolver? widgetResolver = null,
        UiViewport viewport = default)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        var builder = new UiBuilder { Viewport = viewport };
        List<string> paths = [];
        var activeWidgetStack = new HashSet<string>(StringComparer.Ordinal);
        EmitNode(
            builder,
            overlay.Root,
            string.Empty,
            0,
            paths,
            runtimeState,
            liveAssemblyHost,
            liveRenderedWidgetPaths,
            widgetResolver: widgetResolver,
            activeWidgetStack: activeWidgetStack,
            widgetDepth: 0);
        logicalPaths = paths;
        return builder.Complete();
    }

    /// <summary>The viewport a description sees on the artboard: its size in DIPs at scale 1.</summary>
    internal static UiViewport ArtboardViewport(ArtboardSpec artboard) =>
        new(Math.Max(1f, artboard.Width), Math.Max(1f, artboard.Height));

    public static DrawRect ComputeArtboardRect(
        DrawRect viewport,
        ArtboardSpec artboard,
        float zoom = 1f,
        float panX = 0f,
        float panY = 0f)
    {
        float safeZoom = float.IsFinite(zoom) ? Math.Clamp(zoom, MinZoom, MaxZoom) : 1f;
        float width = Math.Max(1f, artboard.Width * safeZoom);
        float height = Math.Max(1f, artboard.Height * safeZoom);
        float x = viewport.X + Math.Max(ViewportMargin, (viewport.Width - width) / 2f) + panX;
        float y = viewport.Y + Math.Max(ViewportMargin, (viewport.Height - height) / 2f) + panY;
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
        SurfaceAnimationSpec? activeSurfaceAnimation = null,
        LiveProjectAssemblyHost? liveAssemblyHost = null,
        PreviewWidgetResolver? widgetResolver = null,
        DesignerTheme? theme = null)
    {
        ArgumentNullException.ThrowIfNull(shellFrame);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(measurer);
        look = theme ?? DesignerTheme.Dark;

        if (shellFrame.Commands.Count != shellFrame.CommandSources.Count)
        {
            throw new InvalidOperationException("Command provenance must align before preview commands are composed.");
        }

        ArrangedElement viewport = shellFrame.Elements.SingleOrDefault(element => element.Id == ViewportElementId)
            ?? throw new InvalidOperationException($"The preview viewport '{ViewportElementId}' is missing from the frame.");

        LastViewportBounds = viewport.Bounds;
        LastArtboard = document.Artboard;
        DrawRect artboardRect = ComputeArtboardRect(viewport.Bounds, document.Artboard, Zoom, PanX, PanY);
        float effectiveScaleX = Zoom;
        float effectiveScaleY = Zoom;
        PreviewSurfacePresentation? surfacePres = animationEngine?.SampleSurfaceAnimation(activeSurfaceAnimation);
        LastSurfacePresentation = surfacePres;
        if (surfacePres is { } sp)
        {
            float sw = Math.Max(1f, artboardRect.Width * sp.ScaleX);
            float sh = Math.Max(1f, artboardRect.Height * sp.ScaleY);
            artboardRect = new DrawRect(
                artboardRect.X + (artboardRect.Width - sw) / 2f + sp.OffsetXDips * Zoom,
                artboardRect.Y + (artboardRect.Height - sh) / 2f + sp.OffsetYDips * Zoom,
                sw,
                sh);
            effectiveScaleX = Zoom * sp.ScaleX;
            effectiveScaleY = Zoom * sp.ScaleY;
        }

        // On whole pixels, so the parts of a painted piece meet without a hairline between them.
        float pixels = MathF.Max(PixelScale, 0.5f);
        artboardRect = artboardRect with { X = MathF.Round(artboardRect.X * pixels) / pixels, Y = MathF.Round(artboardRect.Y * pixels) / pixels };
        LastArtboardRect = artboardRect;
        lastScaleX = effectiveScaleX;
        lastScaleY = effectiveScaleY;
        lastOverlays = [];
        logicalPathToNode = new Dictionary<string, SceneNode>(StringComparer.Ordinal);
        CollectNodeLookup(document.RootNodes, string.Empty, logicalPathToNode);

        List<DrawCommand> previewCommands = [];
        previewCommands.Add(new PushClipCommand(viewport.Bounds));
        previewCommands.Add(new RoundedRectangleCommand(artboardRect, 6f * effectiveScaleX, document.Artboard.BackgroundColor.ToDrawColor()));
        previewCommands.Add(new RoundedBorderCommand(artboardRect, 6f * effectiveScaleX, 1f, look.ArtboardBorder));

        try
        {
            painter.Density = Zoom * PixelScale;
            LastLiveWidgetCount = 0;
            LastLiveAspectCommandCount = 0;
            UiLayout adapter = EnsureAdapter(measurer);
            IReadOnlyList<ElementDescription> descriptions = BuildDescriptions(
                document, out IReadOnlyList<string> logicalPaths, runtimeState, liveAssemblyHost, out HashSet<string> liveRenderedWidgetPaths, widgetResolver);
            LastLiveWidgetCount = liveRenderedWidgetPaths.Count;
            ElementFrame arranged = adapter.Arrange(descriptions, Math.Max(1f, document.Artboard.Width), Math.Max(1f, document.Artboard.Height));
            RebuildPathMaps(arranged, logicalPaths);
            LastOverflow = arranged.FindOverflow();
            if (animationEngine is not null)
            {
                arranged = animationEngine.ApplyToBaseFrame(arranged, document, logicalPathToClayPath, runtimeState);
            }

            LastPreviewFrame = arranged;
            LastError = null;

            previewCommands.Add(new PushClipCommand(artboardRect));
            foreach (DrawCommand command in arranged.Commands)
            {
                previewCommands.Add(TransformCommand(command, artboardRect.X, artboardRect.Y, effectiveScaleX, effectiveScaleY));
            }

            AppendNodeAspectOverlays(
                previewCommands,
                arranged,
                document,
                artboardRect.X,
                artboardRect.Y,
                effectiveScaleX,
                effectiveScaleY,
                liveAssemblyHost,
                liveRenderedWidgetPaths);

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
                    overlay, out IReadOnlyList<string> overlayPaths, runtimeState, liveAssemblyHost, liveRenderedWidgetPaths, widgetResolver,
                    ArtboardViewport(document.Artboard));
                if (overlayDescs.Count == 0)
                {
                    continue;
                }

                ElementFrame overlayFrame = adapter.Arrange(overlayDescs, Math.Max(1f, document.Artboard.Width), Math.Max(1f, document.Artboard.Height));
                DrawRect rootBounds = overlayFrame.Elements.Count > 0
                    ? overlayFrame.Elements[0].Bounds
                    : new DrawRect(0, 0, 0, 0);

                (float ox, float oy) = ResolveOverlayPosition(
                    overlay.Anchor, arranged, rootBounds, Math.Max(1f, document.Artboard.Width), Math.Max(1f, document.Artboard.Height));

                if (animationEngine is not null)
                {
                    overlayFrame = animationEngine.ApplyToOverlayFrame(overlayFrame, overlay.Id, document, runtimeState);
                }

                var overlayMap = BuildPathMap(overlayFrame, overlayPaths);
                lastOverlays.Add(new ComposedOverlay(overlay.Id, overlayFrame, ox, oy, overlayMap));

                foreach (DrawCommand cmd in overlayFrame.Commands)
                {
                    previewCommands.Add(TransformCommand(
                        cmd,
                        artboardRect.X + ox * effectiveScaleX,
                        artboardRect.Y + oy * effectiveScaleY,
                        effectiveScaleX,
                        effectiveScaleY));
                }

                if (liveAssemblyHost is { IsLoaded: true })
                {
                    foreach (ArrangedElement ovElement in overlayFrame.Elements)
                    {
                        IReadOnlyList<DrawCommand> ovAspectCmds = liveAssemblyHost.RenderElementAspects(ovElement);
                        foreach (DrawCommand cmd in ovAspectCmds)
                        {
                            previewCommands.Add(TransformCommand(
                                cmd,
                                artboardRect.X + ox * effectiveScaleX,
                                artboardRect.Y + oy * effectiveScaleY,
                                effectiveScaleX,
                                effectiveScaleY));
                            LastLiveAspectCommandCount++;
                        }
                    }
                }
            }

            if (showDesignGuides && !string.IsNullOrWhiteSpace(selectedElementPath))
            {
                AppendSelectionGuides(previewCommands, arranged, selectedElementPath, artboardRect.X, artboardRect.Y, effectiveScaleX, effectiveScaleY);
            }

            previewCommands.Add(new PopClipCommand());

            // Outside the artboard's clip, so content that runs past the artboard's edge shows where it goes.
            if (showDesignGuides && ShowOverflow)
            {
                AppendOverflowOutlines(previewCommands, LastOverflow, artboardRect.X, artboardRect.Y, effectiveScaleX, effectiveScaleY);
            }
        }
        catch (Exception ex)
        {
            LastPreviewFrame = null;
            LastOverflow = Array.Empty<LayoutOverflow>();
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

        double localX = (viewportXDips - LastArtboardRect.X) / Math.Max(0.05, lastScaleX);
        double localY = (viewportYDips - LastArtboardRect.Y) / Math.Max(0.05, lastScaleY);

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
        int count = Math.Min(arranged.Elements.Count, logicalPaths.Count);
        for (int i = 0; i < count; i++)
        {
            // Keep the first (root) Clay element for a logical path so selection guides
            // surround the entire expanded widget rather than its last leaf descendant.
            logicalPathToClayPath.TryAdd(logicalPaths[i], arranged.Elements[i].Path);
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
        float originY,
        float scaleX,
        float scaleY)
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

        DrawRect bounds = TransformRect(selected.Bounds, originX, originY, scaleX, scaleY);
        float radius = (selected.Options.Background?.Radius ?? selected.Options.Border?.Radius ?? 0f) * Math.Min(scaleX, scaleY);
        commands.Add(new RoundedBorderCommand(bounds, radius, 2f, look.Selection));

        float padding = selected.Options.Layout.Padding;
        float padX = padding * scaleX;
        float padY = padding * scaleY;
        if (padding > 0f && bounds.Width > padX * 2f && bounds.Height > padY * 2f)
        {
            DrawRect inner = new(
                bounds.X + padX,
                bounds.Y + padY,
                bounds.Width - padX * 2f,
                bounds.Height - padY * 2f);
            commands.Add(new RoundedBorderCommand(inner, Math.Max(0f, radius - Math.Min(padX, padY)), 1f, look.PaddingGuide));
        }
    }

    private static void AppendOverflowOutlines(
        List<DrawCommand> commands,
        IReadOnlyList<LayoutOverflow> findings,
        float originX,
        float originY,
        float scaleX,
        float scaleY)
    {
        foreach (LayoutOverflow finding in findings)
        {
            DrawColor color = finding.Grade == LayoutOverflowGrade.Overflow ? OverflowOutlineColor : WarningOutlineColor;
            if (finding.Container is { } container)
            {
                commands.Add(new RoundedBorderCommand(
                    TransformRect(container.Bounds, originX, originY, scaleX, scaleY), 0f, 1f, color));
            }

            foreach (ArrangedElement element in finding.Elements)
            {
                commands.Add(new RoundedBorderCommand(
                    TransformRect(element.Bounds, originX, originY, scaleX, scaleY), 0f, 2f, color));
            }
        }
    }

    /// <summary>The scene path of an element of the last preview frame, or null when it has none.</summary>
    public string? LogicalPathOf(ArrangedElement element) =>
        clayPathToLogicalPath.TryGetValue(element.Path, out string? logical) ? logical : null;

    /// <summary>
    /// Lays the scene out at each size, without drawing, and counts what doesn't fit. Overlays aren't included.
    /// </summary>
    public IReadOnlyList<SizeCheckResult> CheckSizes(
        SceneDocument document,
        ITextLayoutMeasurer measurer,
        IReadOnlyList<ArtboardPreset> presets,
        PreviewRuntimeState? runtimeState = null,
        LiveProjectAssemblyHost? liveAssemblyHost = null,
        PreviewWidgetResolver? widgetResolver = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(measurer);
        ArgumentNullException.ThrowIfNull(presets);

        UiLayout adapter = EnsureAdapter(measurer);
        var results = new List<SizeCheckResult>(presets.Count);
        foreach (ArtboardPreset preset in presets)
        {
            try
            {
                // Described again at each size, so a live widget that switches layout on ui.Viewport is checked in
                // the layout it shows at that size.
                IReadOnlyList<ElementDescription> descriptions = BuildDescriptions(document, out _, runtimeState,
                    liveAssemblyHost, out _, widgetResolver, new UiViewport(preset.Width, preset.Height));
                IReadOnlyList<LayoutOverflow> findings = adapter.Arrange(descriptions, preset.Width, preset.Height).FindOverflow();
                results.Add(new SizeCheckResult(
                    preset,
                    findings.Count(finding => finding.Grade == LayoutOverflowGrade.Overflow),
                    findings.Count(finding => finding.Grade == LayoutOverflowGrade.Warning),
                    Error: null));
            }
            catch (Exception ex)
            {
                results.Add(new SizeCheckResult(preset, 0, 0, ex.Message));
            }
        }

        return results;
    }

    internal static bool Contains(DrawRect rect, double x, double y) =>
        x >= rect.X && x <= rect.Right && y >= rect.Y && y <= rect.Bottom;

    private UiLayout EnsureAdapter(ITextLayoutMeasurer measurer)
    {
        if (layoutAdapter is not null && ReferenceEquals(layoutMeasurer, measurer))
        {
            return layoutAdapter;
        }

        layoutAdapter?.Dispose();
        layoutAdapter = new UiLayout(measurer, painter);
        layoutMeasurer = measurer;
        return layoutAdapter;
    }

    // A widget that asks whether it is hovered or pressed is told.
    private static WidgetInvocationSpec ToldOfPointer(WidgetInvocationSpec widget, PreviewRuntimeState? state, string path) =>
        widget.Arguments is { } arguments && arguments.Values.Any(PointerLooks.IsState)
            ? widget with
            {
                Arguments = arguments.ToDictionary(argument => argument.Key, argument => !PointerLooks.IsState(argument.Value) ? argument.Value :
                    state?.EvaluateCondition(PointerLooks.When(argument.Value), path) == true ? "true" : "false", StringComparer.Ordinal)
            }
            : widget;

    private static void EmitNode(
        UiBuilder builder,
        SceneNode node,
        string parentPath,
        int siblingIndex,
        List<string> logicalPaths,
        PreviewRuntimeState? runtimeState,
        LiveProjectAssemblyHost? liveAssemblyHost,
        HashSet<string>? liveRenderedWidgetPaths,
        string? itemVariableName = null,
        IReadOnlyDictionary<string, string>? itemValues = null,
        int? itemIndex = null,
        string? idSuffix = null,
        PreviewWidgetResolver? widgetResolver = null,
        HashSet<string>? activeWidgetStack = null,
        int widgetDepth = 0,
        string? ownerLogicalPathOverride = null)
    {
        string segment = SceneDocumentMutations.GetSegment(node, siblingIndex);
        string currentPath = SceneDocumentMutations.CombinePath(parentPath, segment);
        string reportedPath = ownerLogicalPathOverride ?? currentPath;
        if (runtimeState is not null && !runtimeState.IsNodeVisible(node, currentPath))
        {
            return;
        }

        SceneNode effective = runtimeState is not null
            ? runtimeState.ResolveNode(node, currentPath, itemVariableName, itemValues, itemIndex)
            : node;
        string? normalizedId = string.IsNullOrWhiteSpace(effective.Id)
            ? null
            : (string.IsNullOrEmpty(idSuffix) ? effective.Id.Trim() : $"{effective.Id.Trim()}{idSuffix}");

        if (effective.Widget is { } called)
        {
            WidgetInvocationSpec widget = ToldOfPointer(called, runtimeState, currentPath);
            if (liveAssemblyHost is { IsLoaded: true } &&
                liveAssemblyHost.TryInvokeWidget(builder, widget, normalizedId, out int emittedCount, out _))
            {
                for (int e = 0; e < emittedCount; e++)
                {
                    logicalPaths.Add(reportedPath);
                }

                liveRenderedWidgetPaths?.Add(reportedPath);
                return;
            }

            if (widgetResolver is not null &&
                widgetDepth < MaxWidgetRecursionDepth &&
                widgetResolver.TryResolve(widget, out string widgetKey, out WidgetDescriptor? descriptor, out WidgetImportResult? imported) &&
                imported?.Document is { RootNodes.Count: > 0 } importedDoc &&
                (activeWidgetStack is null || activeWidgetStack.Add(widgetKey)))
            {
                try
                {
                    PreviewRuntimeState nestedState = PreviewWidgetResolver.CreateNestedRuntimeState(
                        imported,
                        widget,
                        runtimeState,
                        itemVariableName,
                        itemValues,
                        itemIndex,
                        descriptorAcceptsId: descriptor?.AcceptsId ?? true,
                        callSiteId: effective.Id);
                    string widgetSuffix = $"{idSuffix}-w{siblingIndex}";
                    for (int r = 0; r < importedDoc.RootNodes.Count; r++)
                    {
                        EmitNode(
                            builder,
                            importedDoc.RootNodes[r],
                            string.Empty,
                            r,
                            logicalPaths,
                            nestedState,
                            liveAssemblyHost,
                            liveRenderedWidgetPaths,
                            itemVariableName: null,
                            itemValues: null,
                            itemIndex: null,
                            idSuffix: widgetSuffix,
                            widgetResolver: widgetResolver,
                            activeWidgetStack: activeWidgetStack,
                            widgetDepth: widgetDepth + 1,
                            ownerLogicalPathOverride: reportedPath);
                    }

                    liveRenderedWidgetPaths?.Add(reportedPath);
                    return;
                }
                finally
                {
                    activeWidgetStack?.Remove(widgetKey);
                }
            }
        }

        logicalPaths.Add(reportedPath);

        using (builder.OpenElement(normalizedId, effective.ToElementOptions()))
        {
            if (effective.Repeat is { } repeater && !string.IsNullOrWhiteSpace(repeater.CollectionProperty))
            {
                int count = Math.Clamp(repeater.PreviewCount, 0, 50);
                string varName = string.IsNullOrWhiteSpace(repeater.ItemVariableName) ? "item" : repeater.ItemVariableName.Trim();
                for (int r = 0; r < count; r++)
                {
                    IReadOnlyDictionary<string, string>? sampleItem = repeater.SampleItems is { Count: > 0 }
                        ? repeater.SampleItems[r % repeater.SampleItems.Count]
                        : null;
                    string childSuffix = $"{idSuffix}-{r}";
                    for (int i = 0; i < effective.Children.Count; i++)
                    {
                        EmitNode(
                            builder,
                            effective.Children[i],
                            currentPath,
                            i,
                            logicalPaths,
                            runtimeState,
                            liveAssemblyHost,
                            liveRenderedWidgetPaths,
                            varName,
                            sampleItem,
                            r,
                            childSuffix,
                            widgetResolver,
                            activeWidgetStack,
                            widgetDepth,
                            ownerLogicalPathOverride);
                    }
                }
            }
            else
            {
                for (int i = 0; i < effective.Children.Count; i++)
                {
                    EmitNode(
                        builder,
                        effective.Children[i],
                        currentPath,
                        i,
                        logicalPaths,
                        runtimeState,
                        liveAssemblyHost,
                        liveRenderedWidgetPaths,
                        itemVariableName,
                        itemValues,
                        itemIndex,
                        idSuffix,
                        widgetResolver,
                        activeWidgetStack,
                        widgetDepth,
                        ownerLogicalPathOverride);
                }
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

    private void AppendNodeAspectOverlays(
        List<DrawCommand> commands,
        ElementFrame arranged,
        SceneDocument document,
        float originX,
        float originY,
        float scaleX,
        float scaleY,
        LiveProjectAssemblyHost? liveAssemblyHost,
        HashSet<string>? liveRenderedWidgetPaths)
    {
        Dictionary<string, CustomShapeSpec>? shapesById = document.Shapes.Count > 0
            ? document.Shapes.GroupBy(s => s.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal)
            : null;

        foreach (ArrangedElement element in arranged.Elements)
        {
            if (liveAssemblyHost is { IsLoaded: true } && element.Options.PaintAspects.Count > 0)
            {
                IReadOnlyList<DrawCommand> liveAspectCmds = liveAssemblyHost.RenderElementAspects(element);
                foreach (DrawCommand cmd in liveAspectCmds)
                {
                    commands.Add(TransformCommand(cmd, originX, originY, scaleX, scaleY));
                    LastLiveAspectCommandCount++;
                }
            }

            if (!clayPathToLogicalPath.TryGetValue(element.Path, out string? logicalPath) ||
                !logicalPathToNode.TryGetValue(logicalPath, out SceneNode? node))
            {
                continue;
            }

            DrawRect rect = TransformRect(element.Bounds, originX, originY, scaleX, scaleY);
            if (shapesById is not null && !string.IsNullOrWhiteSpace(node.ShapeId) &&
                shapesById.TryGetValue(node.ShapeId, out CustomShapeSpec? shape))
            {
                commands.AddRange(ShapeGeometryMapper.ToDrawCommands(shape, rect));
            }

            if (node.ProjectShape is { } projShape)
            {
                if (liveAssemblyHost is { IsLoaded: true } &&
                    liveAssemblyHost.TryRenderProjectShape(projShape.TypeName, projShape.Namespace, element, out IReadOnlyList<DrawCommand> projCmds, out _))
                {
                    foreach (DrawCommand cmd in projCmds)
                    {
                        commands.Add(TransformCommand(cmd, originX, originY, scaleX, scaleY));
                        LastLiveAspectCommandCount++;
                    }
                }
                else if (rect.Width >= 12f && rect.Height >= 12f)
                {
                    string shapeLabel = string.IsNullOrWhiteSpace(projShape.DisplayName)
                        ? $"[Shape] {projShape.TypeName}"
                        : $"[Shape] {projShape.DisplayName}";
                    commands.Add(new TextBoxCommand(
                        shapeLabel,
                        PlaceholderStyle,
                        new DrawRect(rect.X + 6f, rect.Y + 4f, Math.Max(0f, rect.Width - 12f), Math.Max(0f, rect.Height - 8f)),
                        Wrap: false,
                        new DrawColor(0.56f, 0.92f, 0.76f)));
                }
            }
            if (node.Image is { } img && rect.Width >= 8f && rect.Height >= 8f)
            {
                commands.Add(new RoundedRectangleCommand(rect, Math.Max(0f, img.Radius * Math.Min(scaleX, scaleY)), ImagePlaceholderFill));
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

            if (node.Widget is { } widget &&
                (liveRenderedWidgetPaths is null || !liveRenderedWidgetPaths.Contains(logicalPath)) &&
                rect.Width >= 12f && rect.Height >= 12f)
            {
                string label = string.IsNullOrWhiteSpace(widget.DisplayName)
                    ? $"[Widget] {widget.DeclaringType}.{widget.MethodName}"
                    : $"[Widget] {widget.DisplayName}";
                commands.Add(new TextBoxCommand(
                    label,
                    PlaceholderStyle,
                    new DrawRect(rect.X + 6f, rect.Y + 4f, Math.Max(0f, rect.Width - 12f), Math.Max(0f, rect.Height - 8f)),
                    Wrap: false,
                    new DrawColor(0.76f, 0.89f, 1.00f)));
            }

            if (node.EditableText is { } editable && rect.Height >= 12f)
            {
                float pad = Math.Max(4f, node.Layout.Padding) * scaleX;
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

    internal static DrawCommand TranslateCommand(DrawCommand command, float dx, float dy) =>
        TransformCommand(command, dx, dy, 1f, 1f);

    internal static DrawCommand TransformCommand(DrawCommand command, float originX, float originY, float scaleX, float scaleY)
    {
        float radiusScale = Math.Min(scaleX, scaleY);
        return command switch
        {
            RoundedRectangleCommand rect => rect with
            {
                Bounds = TransformRect(rect.Bounds, originX, originY, scaleX, scaleY),
                Radius = rect.Radius * radiusScale
            },
            RoundedBorderCommand border => border with
            {
                Bounds = TransformRect(border.Bounds, originX, originY, scaleX, scaleY),
                Radius = border.Radius * radiusScale,
                Width = Math.Max(0.5f, border.Width * radiusScale)
            },
            TextBoxCommand text => text with
            {
                Bounds = TransformRect(text.Bounds, originX, originY, scaleX, scaleY),
                Style = text.Style with { Size = Math.Max(4f, text.Style.Size * radiusScale) }
            },
            ImageCommand image => image with
            {
                Bounds = TransformRect(image.Bounds, originX, originY, scaleX, scaleY)
            },
            TextEditorCommand editor => editor with
            {
                Bounds = TransformRect(editor.Bounds, originX, originY, scaleX, scaleY)
            },
            PushClipCommand clip => clip with
            {
                Bounds = TransformRect(clip.Bounds, originX, originY, scaleX, scaleY)
            },
            PushTransformCommand transform => transform with
            {
                Origin = new DrawPoint(originX + transform.Origin.X * scaleX, originY + transform.Origin.Y * scaleY)
            },
            LineSegmentCommand line => line with
            {
                StartX = originX + line.StartX * scaleX,
                StartY = originY + line.StartY * scaleY,
                EndX = originX + line.EndX * scaleX,
                EndY = originY + line.EndY * scaleY
            },
            EllipseCommand ellipse => ellipse with
            {
                Bounds = TransformRect(ellipse.Bounds, originX, originY, scaleX, scaleY),
                StrokeWidth = ellipse.StrokeWidth > 0f ? Math.Max(0.5f, ellipse.StrokeWidth * radiusScale) : 0f
            },
            PathCommand path => path with
            {
                Figures = path.Figures
                    .Select(figure => new PathFigure(
                        new DrawPoint(originX + figure.Start.X * scaleX, originY + figure.Start.Y * scaleY),
                        figure.Segments.Select(seg => TransformSegment(seg, originX, originY, scaleX, scaleY)).ToArray(),
                        figure.IsClosed))
                    .ToArray(),
                StrokeWidth = path.StrokeWidth > 0f ? Math.Max(0.5f, path.StrokeWidth * radiusScale) : 0f
            },
            _ => command
        };
    }

    private static PathSegment TransformSegment(PathSegment segment, float originX, float originY, float scaleX, float scaleY) => segment switch
    {
        LineToSegment line => new LineToSegment(originX + line.X * scaleX, originY + line.Y * scaleY),
        QuadraticBezierToSegment quad => new QuadraticBezierToSegment(
            originX + quad.ControlX * scaleX,
            originY + quad.ControlY * scaleY,
            originX + quad.EndX * scaleX,
            originY + quad.EndY * scaleY),
        CubicBezierToSegment cubic => new CubicBezierToSegment(
            originX + cubic.Control1X * scaleX,
            originY + cubic.Control1Y * scaleY,
            originX + cubic.Control2X * scaleX,
            originY + cubic.Control2Y * scaleY,
            originX + cubic.EndX * scaleX,
            originY + cubic.EndY * scaleY),
        ArcToSegment arc => arc with
        {
            EndX = originX + arc.EndX * scaleX,
            EndY = originY + arc.EndY * scaleY,
            RadiusX = arc.RadiusX * scaleX,
            RadiusY = arc.RadiusY * scaleY
        },
        _ => segment
    };

    private static DrawRect TransformRect(DrawRect rect, float originX, float originY, float scaleX, float scaleY) =>
        new(
            originX + rect.X * scaleX,
            originY + rect.Y * scaleY,
            rect.Width * scaleX,
            rect.Height * scaleY);

    private static DrawRect TranslateRect(DrawRect rect, float dx, float dy) =>
        new(rect.X + dx, rect.Y + dy, rect.Width, rect.Height);
}
