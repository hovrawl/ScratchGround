namespace ScratchGround;

/// <summary>
/// Turns a laid-out <see cref="LayoutTree"/> into an <see cref="ElementFrame"/>: works out paint order, records which
/// clipping ancestors each element is drawn inside, and emits each element's drawing commands through an
/// <see cref="ElementAspectRenderer"/>.
/// </summary>
/// <remarks>
/// Paint order is tree order, except that a floating subtree is lifted out of it and painted after everything not
/// floating, floating subtrees in ascending z-index (ties keep tree order); one floating inside another is painted
/// after that round.
/// </remarks>
internal sealed class FramePainter
{
    private const int MaxCachedSingleClips = 512;
    private static readonly PopClipCommand SharedPopClip = new();
    private static readonly PopTransformCommand SharedPopTransform = new();

    private readonly ElementAspectRenderer aspectRenderer;
    private readonly bool isDefaultAspectRenderer;
    private readonly List<int> paintOrder = [];
    private readonly List<PaintStep> steps = [];
    private readonly List<int> pendingFloating = [];
    private readonly List<int> roundFloating = [];
    private readonly Dictionary<string, IReadOnlyList<string>> singleClipCache = new(StringComparer.Ordinal);

    public FramePainter(ElementAspectRenderer? aspectRenderer)
    {
        this.aspectRenderer = aspectRenderer ?? new ElementAspectRenderer();
        isDefaultAspectRenderer = this.aspectRenderer.GetType() == typeof(ElementAspectRenderer);
    }

    /// <summary>The paint order worked out by the last <see cref="BuildPaintOrder"/>, as node indices.</summary>
    public IReadOnlyList<int> PaintOrder => paintOrder;

    /// <summary>Works out paint order. It depends only on the tree's shape, so it can run before the layout pass.</summary>
    public void BuildPaintOrder(LayoutTree tree)
    {
        paintOrder.Clear();
        steps.Clear();
        pendingFloating.Clear();
        roundFloating.Clear();
        Span<LayoutNode> nodes = tree.NodeSpan;

        for (int child = nodes[0].FirstAnyChild; child >= 0; child = nodes[child].NextAnySibling)
        {
            if (nodes[child].IsFloating)
            {
                pendingFloating.Add(child);
            }
            else
            {
                Walk(nodes, child);
            }
        }

        while (pendingFloating.Count > 0)
        {
            roundFloating.Clear();
            roundFloating.AddRange(pendingFloating);
            pendingFloating.Clear();

            // A stable insertion sort keeps tree order on equal z-indexes.
            for (int i = 1; i < roundFloating.Count; i++)
            {
                int current = roundFloating[i];
                short currentZ = nodes[current].ZIndex;
                int j = i - 1;
                while (j >= 0 && nodes[roundFloating[j]].ZIndex > currentZ)
                {
                    roundFloating[j + 1] = roundFloating[j];
                    j--;
                }

                roundFloating[j + 1] = current;
            }

            for (int i = 0; i < roundFloating.Count; i++)
            {
                Walk(nodes, roundFloating[i]);
            }
        }
    }

    /// <summary>Builds the frame from the laid-out tree, in the paint order from <see cref="BuildPaintOrder"/>.</summary>
    public ElementFrame Paint(LayoutTree tree, float width, float height)
    {
        Span<LayoutNode> nodes = tree.NodeSpan;
        for (int child = nodes[0].FirstAnyChild; child >= 0; child = nodes[child].NextAnySibling)
        {
            AssignClipAncestors(nodes, child, Array.Empty<string>(), Array.Empty<string>());
        }

        int count = paintOrder.Count;
        var elements = new List<ArrangedElement>(count);
        for (int i = 0; i < count; i++)
        {
            ref LayoutNode node = ref nodes[paintOrder[i]];
            node.ArrangedIndex = elements.Count;
            elements.Add(new(node.Path, node.LocalId, new DrawRect(node.X, node.Y, node.Width, node.Height), node.Options)
            {
                ClipAncestors = node.ClipAncestors,
                TransformAncestors = node.TransformAncestors
            });
        }

        return Commands(nodes, width, height, elements);
    }

    /// <summary>Drops the cached single-clip ancestor lists.</summary>
    public void TrimCaches() => singleClipCache.Clear();

    private ElementFrame Commands(Span<LayoutNode> nodes, float width, float height, List<ArrangedElement> elements)
    {
        var commands = new List<DrawCommand>(elements.Count * 2);
        var commandSources = new List<DrawCommandSource>(elements.Count * 2);

        if (isDefaultAspectRenderer)
        {
            for (int i = 0; i < steps.Count; i++)
            {
                PaintStep step = steps[i];
                ref readonly LayoutNode node = ref nodes[step.NodeIndex];
                ArrangedElement element = elements[node.ArrangedIndex];
                ElementOptions options = node.Options;
                string path = node.Path;

                if (!step.IsExit)
                {
                    EnterTransforms(nodes, step.NodeIndex, element, commands, commandSources);
                    if (options.Shadow is { } shadow)
                    {
                        CornerRadii corners = shadow.Corners ?? options.Background?.EffectiveCorners ?? CornerRadii.Zero;
                        commands.Add(new BoxShadowCommand(element.Bounds, corners, shadow.OffsetX, shadow.OffsetY,
                            shadow.BlurRadius, shadow.Spread, shadow.Color));
                        commandSources.Add(new(path));
                    }

                    if (options.Background is { } background)
                    {
                        commands.Add(ElementAspectRenderer.CreateBackgroundCommand(element.Bounds, background));
                        commandSources.Add(new(path));
                    }

                    if (options.PaintAspects.Count > 0)
                    {
                        for (int aspectIndex = 0; aspectIndex < options.PaintAspects.Count; aspectIndex++)
                        {
                            if (options.PaintAspects[aspectIndex] is SurfaceAspect surfaceAspect)
                            {
                                commands.Add(new SurfaceCommand(element.Bounds, surfaceAspect.Style));
                                commandSources.Add(new(path));
                                break;
                            }
                        }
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
                        DrawRect bounds = element.Bounds;
                        commands.Add(new TextBoxCommand(textOption.Content, textOption.Style,
                            TextBounds(bounds, node),
                            textOption.Wrap, textOption.Color, textOption.CacheBitmap && textOption.Runs is null,
                            textOption.Runs));
                        commandSources.Add(new(path));
                    }

                    if (options.Clip is { } clip)
                    {
                        // Its children are drawn inside its bounds; its own border, drawn on exit, is not cut.
                        CornerRadii clipCorners = clip.EffectiveCorners;
                        commands.Add(clipCorners.HasRadius
                            ? new PushRoundedClipCommand(element.Bounds, clipCorners)
                            : new PushClipCommand(element.Bounds));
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
                        commands.Add(ElementAspectRenderer.CreateBorderCommand(element.Bounds, border));
                        commandSources.Add(new(path));
                    }

                    ExitTransforms(nodes, step.NodeIndex, commands, commandSources);
                }
            }
        }
        else
        {
            for (int i = 0; i < steps.Count; i++)
            {
                PaintStep step = steps[i];
                ref readonly LayoutNode node = ref nodes[step.NodeIndex];
                ArrangedElement element = elements[node.ArrangedIndex];
                string path = node.Path;

                if (!step.IsExit)
                {
                    EnterTransforms(nodes, step.NodeIndex, element, commands, commandSources);
                    AppendCommands(aspectRenderer.CreateBackgroundCommands(element), path, commands, commandSources);
                    AppendCommands(aspectRenderer.CreateUnderlayCommands(element), path, commands, commandSources);
                    AppendCommands(aspectRenderer.CreateTextCommands(element), path, commands, commandSources);
                    if (node.Options.Clip is { } customClip)
                    {
                        CornerRadii clipCorners = customClip.EffectiveCorners;
                        commands.Add(clipCorners.HasRadius
                            ? new PushRoundedClipCommand(element.Bounds, clipCorners)
                            : new PushClipCommand(element.Bounds));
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
                    ExitTransforms(nodes, step.NodeIndex, commands, commandSources);
                }
            }
        }

        return new ElementFrame(new(0, 0, width, height), commands.AsReadOnly(), elements.AsReadOnly())
        {
            CommandSources = commandSources.AsReadOnly()
        };
    }

    /// <summary>
    /// Opens the element's own transform. A floating root painted after its ancestors closed first reopens the
    /// transforms of the ancestors it is drawn through, outermost first, each credited to that ancestor so moving
    /// the ancestor's subtree moves it too.
    /// </summary>
    private static void EnterTransforms(Span<LayoutNode> nodes, int nodeIndex, ArrangedElement element,
        List<DrawCommand> commands, List<DrawCommandSource> commandSources)
    {
        ref readonly LayoutNode node = ref nodes[nodeIndex];
        if (node.IsFloating && node.TransformAncestors.Count > 0)
        {
            int depth = node.TransformAncestors.Count;
            Span<int> chain = depth <= 32 ? stackalloc int[depth] : new int[depth];
            int found = 0;
            for (int ancestor = node.Parent; ancestor > 0 && found < depth; ancestor = nodes[ancestor].Parent)
            {
                if (nodes[ancestor].Options.Transform is not null)
                {
                    chain[depth - 1 - found] = ancestor;
                    found++;
                }
            }

            for (int i = depth - found; i < depth; i++)
            {
                ref readonly LayoutNode owner = ref nodes[chain[i]];
                commands.Add(PushFor(owner.Options.Transform!, new DrawRect(owner.X, owner.Y, owner.Width, owner.Height)));
                commandSources.Add(new(owner.Path));
            }
        }

        if (node.Options.Transform is { } own)
        {
            commands.Add(PushFor(own, element.Bounds));
            commandSources.Add(new(node.Path));
        }
    }

    private static void ExitTransforms(Span<LayoutNode> nodes, int nodeIndex, List<DrawCommand> commands,
        List<DrawCommandSource> commandSources)
    {
        ref readonly LayoutNode node = ref nodes[nodeIndex];
        int pops = (node.Options.Transform is not null ? 1 : 0) + (node.IsFloating ? node.TransformAncestors.Count : 0);
        for (int i = 0; i < pops; i++)
        {
            commands.Add(SharedPopTransform);
            commandSources.Add(new(node.Path));
        }
    }

    private static PushTransformCommand PushFor(ElementTransform transform, DrawRect bounds) =>
        new(transform.Matrix, transform.OriginPoint(bounds));

    private static DrawRect TextBounds(DrawRect bounds, in LayoutNode node) =>
        new(bounds.X + node.PaddingLeft, bounds.Y + node.PaddingTop,
            Math.Max(0, bounds.Width - (node.PaddingLeft + node.PaddingRight)),
            Math.Max(0, bounds.Height - (node.PaddingTop + node.PaddingBottom)));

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
    private void AssignClipAncestors(Span<LayoutNode> nodes, int nodeIndex, IReadOnlyList<string> inherited,
        IReadOnlyList<string> inheritedTransforms)
    {
        ref LayoutNode node = ref nodes[nodeIndex];
        IReadOnlyList<string> own = node.IsFloating ? Array.Empty<string>() : inherited;
        node.ClipAncestors = own;
        // Floating elements placed against the viewport are drawn outside their ancestors' transforms.
        IReadOnlyList<string> ownTransforms = node.IsFloating && node.FloatTarget == 0
            ? Array.Empty<string>()
            : inheritedTransforms;
        node.TransformAncestors = ownTransforms;

        int childIndex = node.FirstAnyChild;
        if (childIndex < 0)
        {
            return;
        }

        IReadOnlyList<string> transformsForChildren = ownTransforms;
        if (node.Options.Transform is not null)
        {
            string[] extendedTransforms = new string[ownTransforms.Count + 1];
            for (int index = 0; index < ownTransforms.Count; index++)
            {
                extendedTransforms[index] = ownTransforms[index];
            }

            extendedTransforms[^1] = node.Path;
            transformsForChildren = Array.AsReadOnly(extendedTransforms);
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
            int next = nodes[childIndex].NextAnySibling;
            AssignClipAncestors(nodes, childIndex, forChildren, transformsForChildren);
            childIndex = next;
        }
    }

    private void Walk(Span<LayoutNode> nodes, int nodeIndex)
    {
        paintOrder.Add(nodeIndex);
        steps.Add(new PaintStep(nodeIndex, IsExit: false));

        for (int child = nodes[nodeIndex].FirstAnyChild; child >= 0; child = nodes[child].NextAnySibling)
        {
            if (nodes[child].IsFloating)
            {
                pendingFloating.Add(child);
            }
            else
            {
                Walk(nodes, child);
            }
        }

        steps.Add(new PaintStep(nodeIndex, IsExit: true));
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

    private readonly record struct PaintStep(int NodeIndex, bool IsExit);
}
