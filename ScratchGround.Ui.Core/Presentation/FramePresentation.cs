using System.Runtime.InteropServices;

namespace ScratchGround;

/// <summary>
/// Single-pass presentation builder over an arranged <see cref="ElementFrame"/>.
/// </summary>
/// <remarks>
/// Retain one <see cref="FramePresentation"/> instance on a window or scene and call <see cref="Begin"/> each frame
/// inside <c>PresentFrame</c> to batch subtree transforms and custom drawing commands without cloning the frame per
/// animated item or shifting command lists with repeated insertions. Calling <see cref="Build"/> applies all queued
/// subtree transforms once and merges injected commands in a single linear pass with aligned
/// <see cref="ElementFrame.CommandSources"/>.
/// </remarks>
public sealed class FramePresentation
{
    private readonly List<SubtreeTransform> transforms = [];
    private readonly List<PendingCommand> pendingCommands = [];
    private readonly List<ResolvedCommand> resolvedCommands = [];
    private readonly List<string> floatingRootsScratch = [];
    private ElementFrame? sourceFrame;

    /// <summary>Creates a reusable presentation builder. Call <see cref="Begin"/> before queueing work.</summary>
    public FramePresentation()
    {
    }

    /// <summary>Creates a presentation builder bound to <paramref name="arrangedFrame"/>.</summary>
    /// <param name="arrangedFrame">The arranged frame to transform or augment.</param>
    public FramePresentation(ElementFrame arrangedFrame)
    {
        Begin(arrangedFrame);
    }

    /// <summary>
    /// Resets any queued transforms and commands and binds this builder to <paramref name="arrangedFrame"/>.
    /// </summary>
    /// <param name="arrangedFrame">The arranged frame for the current presentation pass.</param>
    /// <returns>This builder for chaining.</returns>
    public FramePresentation Begin(ElementFrame arrangedFrame)
    {
        sourceFrame = arrangedFrame ?? throw new ArgumentNullException(nameof(arrangedFrame));
        transforms.Clear();
        pendingCommands.Clear();
        resolvedCommands.Clear();
        floatingRootsScratch.Clear();
        return this;
    }

    /// <summary>Queues a translation of <paramref name="elementPath"/> and its slash-delimited descendants.</summary>
    /// <param name="elementPath">The <see cref="ArrangedElement.Path"/> of the subtree root.</param>
    /// <param name="offsetX">Horizontal translation in logical units (DIPs).</param>
    /// <param name="offsetY">Vertical translation in logical units (DIPs).</param>
    /// <returns>This builder for chaining.</returns>
    public FramePresentation TranslateSubtree(string elementPath, float offsetX, float offsetY)
    {
        EnsureBegun();
        ValidateElementPath(elementPath, nameof(elementPath));
        if (!float.IsFinite(offsetX))
        {
            throw new ArgumentOutOfRangeException(nameof(offsetX), offsetX, "Translation must be finite.");
        }

        if (!float.IsFinite(offsetY))
        {
            throw new ArgumentOutOfRangeException(nameof(offsetY), offsetY, "Translation must be finite.");
        }

        transforms.Add(SubtreeTransform.Translate(elementPath, offsetX, offsetY));
        return this;
    }

    /// <summary>
    /// Queues a bounds-mapping transform of <paramref name="elementPath"/> and its slash-delimited descendants.
    /// </summary>
    /// <param name="elementPath">The <see cref="ArrangedElement.Path"/> of the subtree root.</param>
    /// <param name="targetBounds">The presented bounds in logical units (DIPs).</param>
    /// <returns>This builder for chaining.</returns>
    public FramePresentation MapSubtreeToBounds(string elementPath, DrawRect targetBounds)
    {
        EnsureBegun();
        ValidateElementPath(elementPath, nameof(elementPath));
        if (!float.IsFinite(targetBounds.X) || !float.IsFinite(targetBounds.Y) ||
            !float.IsFinite(targetBounds.Width) || !float.IsFinite(targetBounds.Height) ||
            targetBounds.Width < 0 || targetBounds.Height < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(targetBounds), targetBounds,
                "Target bounds must be finite with non-negative size.");
        }

        transforms.Add(SubtreeTransform.MapToBounds(elementPath, targetBounds));
        return this;
    }

    /// <summary>
    /// Queues a custom drawing command in normal flow order, immediately before the first floating element's commands
    /// so menus, popups, and tooltips remain above it.
    /// </summary>
    /// <param name="elementPath">The source element path recorded in <see cref="ElementFrame.CommandSources"/>.</param>
    /// <param name="command">The drawing command to emit.</param>
    /// <returns>This builder for chaining.</returns>
    public FramePresentation DrawInFlow(string elementPath, DrawCommand command)
    {
        EnsureBegun();
        ValidateElementPath(elementPath, nameof(elementPath));
        ArgumentNullException.ThrowIfNull(command);
        pendingCommands.Add(new PendingCommand(InsertionAnchor.InFlow, elementPath, command, pendingCommands.Count));
        return this;
    }

    /// <summary>
    /// Queues a custom drawing command after all arranged and floating commands (for overlays, tooltips, or carets).
    /// </summary>
    /// <param name="elementPath">The source element path recorded in <see cref="ElementFrame.CommandSources"/>.</param>
    /// <param name="command">The drawing command to emit.</param>
    /// <returns>This builder for chaining.</returns>
    public FramePresentation DrawOnTop(string elementPath, DrawCommand command)
    {
        EnsureBegun();
        ValidateElementPath(elementPath, nameof(elementPath));
        ArgumentNullException.ThrowIfNull(command);
        pendingCommands.Add(new PendingCommand(InsertionAnchor.OnTop, elementPath, command, pendingCommands.Count));
        return this;
    }

    /// <summary>
    /// Queues a custom drawing command immediately before <paramref name="elementPath"/>'s first command (for example,
    /// a drop shadow behind a card or popup).
    /// </summary>
    /// <param name="elementPath">The <see cref="ArrangedElement.Path"/> of an element in the frame.</param>
    /// <param name="command">The drawing command to emit.</param>
    /// <returns>This builder for chaining.</returns>
    public FramePresentation DrawBeforeElement(string elementPath, DrawCommand command)
    {
        EnsureBegun();
        ValidateElementPath(elementPath, nameof(elementPath));
        ArgumentNullException.ThrowIfNull(command);
        pendingCommands.Add(new PendingCommand(InsertionAnchor.BeforeElement, elementPath, command, pendingCommands.Count));
        return this;
    }

    /// <summary>
    /// Queues a custom drawing command immediately after the last command belonging to <paramref name="elementPath"/>
    /// or its descendants (for example, vector art, selection highlights, or badges anchored to a container).
    /// </summary>
    /// <param name="elementPath">The <see cref="ArrangedElement.Path"/> of an element in the frame.</param>
    /// <param name="command">The drawing command to emit.</param>
    /// <returns>This builder for chaining.</returns>
    public FramePresentation DrawAfterElement(string elementPath, DrawCommand command)
    {
        EnsureBegun();
        ValidateElementPath(elementPath, nameof(elementPath));
        ArgumentNullException.ThrowIfNull(command);
        pendingCommands.Add(new PendingCommand(InsertionAnchor.AfterElement, elementPath, command, pendingCommands.Count));
        return this;
    }

    /// <summary>
    /// Applies all queued subtree transforms and custom drawing commands in a single pass and returns the resulting
    /// <see cref="ElementFrame"/>.
    /// </summary>
    /// <returns>
    /// The original arranged frame unchanged when nothing was queued; otherwise a new frame with transformed elements,
    /// merged drawing commands, and aligned <see cref="ElementFrame.CommandSources"/>.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// <see cref="Begin"/> has not been called, or the frame's command sources do not align with its commands.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// A queued transform or element-anchored draw references an element path not present in the frame.
    /// </exception>
    public ElementFrame Build()
    {
        ElementFrame frame = EnsureBegun();
        try
        {
            if (transforms.Count == 0 && pendingCommands.Count == 0)
            {
                return frame;
            }

            if (transforms.Count > 0)
            {
                frame = ElementPresentation.Apply(frame, CollectionsMarshal.AsSpan(transforms));
            }

            if (pendingCommands.Count == 0)
            {
                return frame;
            }

            return MergeCommands(frame);
        }
        finally
        {
            sourceFrame = null;
            transforms.Clear();
            pendingCommands.Clear();
            resolvedCommands.Clear();
            floatingRootsScratch.Clear();
        }
    }

    /// <summary>Shrinks internal scratch buffers when idle.</summary>
    public void TrimExcess()
    {
        if (sourceFrame is not null)
        {
            throw new InvalidOperationException("Cannot trim a FramePresentation while a pass is in progress.");
        }

        transforms.TrimExcess();
        pendingCommands.TrimExcess();
        resolvedCommands.TrimExcess();
        floatingRootsScratch.TrimExcess();
    }

    private ElementFrame EnsureBegun() =>
        sourceFrame ?? throw new InvalidOperationException("Call Begin(arrangedFrame) before queueing or building presentation work.");

    private static void ValidateElementPath(string elementPath, string paramName)
    {
        if (string.IsNullOrWhiteSpace(elementPath))
        {
            throw new ArgumentException("An element path is required.", paramName);
        }
    }

    private ElementFrame MergeCommands(ElementFrame frame)
    {
        int commandCount = frame.Commands.Count;
        if (commandCount != frame.CommandSources.Count)
        {
            throw new InvalidOperationException(
                "Command provenance must align with the frame's drawing commands before custom commands can be merged.");
        }

        int firstFloatingIndex = -1;
        bool floatingComputed = false;

        resolvedCommands.Clear();
        for (int i = 0; i < pendingCommands.Count; i++)
        {
            PendingCommand item = pendingCommands[i];
            int slot;
            int orderBucket;

            switch (item.Anchor)
            {
                case InsertionAnchor.InFlow:
                    if (!floatingComputed)
                    {
                        firstFloatingIndex = FindFirstFloatingCommandIndex(frame);
                        floatingComputed = true;
                    }

                    slot = firstFloatingIndex;
                    orderBucket = 1;
                    break;

                case InsertionAnchor.OnTop:
                    slot = commandCount;
                    orderBucket = 3;
                    break;

                case InsertionAnchor.BeforeElement:
                    if (!ElementExists(frame, item.ElementPath, out bool isFloatingBefore))
                    {
                        throw new ArgumentException(
                            $"The frame does not contain element path '{item.ElementPath}'.", nameof(item.ElementPath));
                    }

                    int firstIndex = FindFirstSubtreeCommandIndex(frame.CommandSources, item.ElementPath);
                    if (firstIndex >= 0)
                    {
                        slot = firstIndex;
                    }
                    else if (isFloatingBefore)
                    {
                        slot = commandCount;
                    }
                    else
                    {
                        if (!floatingComputed)
                        {
                            firstFloatingIndex = FindFirstFloatingCommandIndex(frame);
                            floatingComputed = true;
                        }

                        slot = firstFloatingIndex;
                    }

                    orderBucket = 2;
                    break;

                case InsertionAnchor.AfterElement:
                    if (!ElementExists(frame, item.ElementPath, out bool isFloatingAfter))
                    {
                        throw new ArgumentException(
                            $"The frame does not contain element path '{item.ElementPath}'.", nameof(item.ElementPath));
                    }

                    int lastIndex = FindLastSubtreeCommandIndex(frame.CommandSources, item.ElementPath);
                    if (lastIndex >= 0)
                    {
                        slot = lastIndex + 1;
                    }
                    else if (isFloatingAfter)
                    {
                        slot = commandCount;
                    }
                    else
                    {
                        if (!floatingComputed)
                        {
                            firstFloatingIndex = FindFirstFloatingCommandIndex(frame);
                            floatingComputed = true;
                        }

                        slot = firstFloatingIndex;
                    }

                    orderBucket = 0;
                    break;

                default:
                    throw new InvalidOperationException($"Unsupported insertion anchor '{item.Anchor}'.");
            }

            resolvedCommands.Add(new ResolvedCommand(slot, orderBucket, item.Sequence, item.ElementPath, item.Command));
        }

        // Stable insertion sort by (Slot, OrderBucket, Sequence).
        for (int i = 1; i < resolvedCommands.Count; i++)
        {
            ResolvedCommand current = resolvedCommands[i];
            int j = i - 1;
            while (j >= 0 && CompareResolved(resolvedCommands[j], current) > 0)
            {
                resolvedCommands[j + 1] = resolvedCommands[j];
                j--;
            }

            resolvedCommands[j + 1] = current;
        }

        int total = commandCount + resolvedCommands.Count;
        var commands = new DrawCommand[total];
        var sources = new DrawCommandSource[total];
        int write = 0;
        int injected = 0;

        for (int i = 0; i <= commandCount; i++)
        {
            while (injected < resolvedCommands.Count && resolvedCommands[injected].Slot == i)
            {
                ResolvedCommand next = resolvedCommands[injected++];
                commands[write] = next.Command;
                sources[write] = new DrawCommandSource(next.ElementPath);
                write++;
            }

            if (i < commandCount)
            {
                commands[write] = frame.Commands[i];
                sources[write] = frame.CommandSources[i];
                write++;
            }
        }

        return frame with
        {
            Commands = Array.AsReadOnly(commands),
            CommandSources = Array.AsReadOnly(sources)
        };
    }

    private int FindFirstFloatingCommandIndex(ElementFrame frame)
    {
        floatingRootsScratch.Clear();
        IReadOnlyList<ArrangedElement> elements = frame.Elements;
        for (int i = 0; i < elements.Count; i++)
        {
            if (elements[i].Options.Floating is not null)
            {
                floatingRootsScratch.Add(elements[i].Path);
            }
        }

        if (floatingRootsScratch.Count == 0)
        {
            return frame.Commands.Count;
        }

        IReadOnlyList<DrawCommandSource> sources = frame.CommandSources;
        for (int i = 0; i < sources.Count; i++)
        {
            string path = sources[i].ElementPath;
            for (int f = 0; f < floatingRootsScratch.Count; f++)
            {
                if (IsInSubtree(path, floatingRootsScratch[f]))
                {
                    return i;
                }
            }
        }

        return frame.Commands.Count;
    }

    private static bool ElementExists(ElementFrame frame, string elementPath, out bool isFloating)
    {
        IReadOnlyList<ArrangedElement> elements = frame.Elements;
        for (int i = 0; i < elements.Count; i++)
        {
            if (elements[i].Path == elementPath)
            {
                isFloating = elements[i].Options.Floating is not null;
                return true;
            }
        }

        isFloating = false;
        return false;
    }

    private static int FindFirstSubtreeCommandIndex(IReadOnlyList<DrawCommandSource> sources, string elementPath)
    {
        for (int i = 0; i < sources.Count; i++)
        {
            if (IsInSubtree(sources[i].ElementPath, elementPath))
            {
                return i;
            }
        }

        return -1;
    }

    private static int FindLastSubtreeCommandIndex(IReadOnlyList<DrawCommandSource> sources, string elementPath)
    {
        for (int i = sources.Count - 1; i >= 0; i--)
        {
            if (IsInSubtree(sources[i].ElementPath, elementPath))
            {
                return i;
            }
        }

        return -1;
    }

    private static bool IsInSubtree(string candidatePath, string rootPath) =>
        candidatePath.Length >= rootPath.Length &&
        candidatePath.StartsWith(rootPath, StringComparison.Ordinal) &&
        (candidatePath.Length == rootPath.Length || candidatePath[rootPath.Length] == '/');

    private static int CompareResolved(in ResolvedCommand left, in ResolvedCommand right)
    {
        int slotCompare = left.Slot.CompareTo(right.Slot);
        if (slotCompare != 0)
        {
            return slotCompare;
        }

        int bucketCompare = left.OrderBucket.CompareTo(right.OrderBucket);
        return bucketCompare != 0 ? bucketCompare : left.Sequence.CompareTo(right.Sequence);
    }

    private enum InsertionAnchor : byte
    {
        InFlow,
        OnTop,
        BeforeElement,
        AfterElement
    }

    private readonly record struct PendingCommand(
        InsertionAnchor Anchor,
        string ElementPath,
        DrawCommand Command,
        int Sequence);

    private readonly record struct ResolvedCommand(
        int Slot,
        int OrderBucket,
        int Sequence,
        string ElementPath,
        DrawCommand Command);
}
