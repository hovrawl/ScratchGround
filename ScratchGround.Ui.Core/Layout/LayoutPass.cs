// Adapted from Clay (https://github.com/nicbarker/clay), (c) 2024 Nic Barker, zlib licence, through its managed port
// Hovrawl.Clay.Net. This is an altered version of Clay's sizing and positioning, not the original. See NOTICE.md in
// this folder.

using System.Runtime.InteropServices;

namespace ScratchGround;

/// <summary>
/// Works out every node's size and position in a <see cref="LayoutTree"/>, in the frame's own pass: content sizes from
/// the leaves up, widths from the roots down, heights from the leaves up again, heights from the roots down, then
/// positions. It keeps Clay's rules: a container's minimum is the sum (along its direction) or the largest (across it)
/// of its children's minimums, a clipped axis doesn't take its children's minimums, Fit and Grow children shrink
/// toward their minimums when there isn't room (the largest first), Grow children share what is left (the smallest
/// first), percent children take a share of the parent's content area, wrapped text is measured once its width is
/// settled, and floating nodes are separate roots placed against their target.
/// </summary>
internal sealed class LayoutPass
{
    private const float Epsilon = 0.01f;
    private const float MaxFloat = float.MaxValue;

    private readonly List<int> resizable = [];
    private readonly List<int> breadthFirst = [];

    /// <summary>
    /// How many times a shrink or grow step changed nothing and was stopped. Clay would repeat such a step forever
    /// (Clay.Net PORTING.md D5); tests read this to find those layouts.
    /// </summary>
    internal int StalledStepCount { get; private set; }

    /// <summary>Sizes and positions every node of <paramref name="tree"/>.</summary>
    public void Run(LayoutTree tree)
    {
        Span<LayoutNode> nodes = tree.NodeSpan;
        ReadOnlySpan<int> roots = tree.RootSpan;

        // Content sizes, from the leaves up. Descendants have larger indices than their ancestors.
        for (int index = nodes.Length - 1; index >= 0; index--)
        {
            Close(nodes, index);
        }

        SizeAlongAxis(nodes, roots, xAxis: true);

        // Widths are settled: wrapped text can be measured at its width.
        if (tree.WrappedSpan.Length > 0)
        {
            WrapText(tree, nodes);
        }

        // Elements that keep an aspect ratio take their height from their width, and can't grow taller.
        for (int index = 1; tree.HasAspectRatio && index < nodes.Length; index++)
        {
            ref LayoutNode node = ref nodes[index];
            if (node.AspectRatio != 0 && !node.IsFloating)
            {
                node.Height = (1 / node.AspectRatio) * node.Width;
                node.HeightRule.Max = node.Height;
            }
        }

        // Heights that depend on widths move up the tree.
        for (int index = nodes.Length - 1; index >= 0; index--)
        {
            ref LayoutNode node = ref nodes[index];
            if (node.ChildCount == 0)
            {
                continue;
            }

            if (node.HeightRule.Kind == LayoutSizeKind.Percent)
            {
                // A percent height comes from the parent, so it adds nothing to the parent's content.
                node.Height = 0;
                continue;
            }

            float padding = node.PaddingTop + node.PaddingBottom;
            if (node.Row)
            {
                for (int child = node.FirstChild; child >= 0; child = nodes[child].NextSibling)
                {
                    float childHeightWithPadding = Max(nodes[child].Height + padding, node.Height);
                    node.Height = Min(Max(childHeightWithPadding, node.HeightRule.Min), node.HeightRule.Max);
                }
            }
            else
            {
                float contentHeight = padding;
                for (int child = node.FirstChild; child >= 0; child = nodes[child].NextSibling)
                {
                    contentHeight += nodes[child].Height;
                }

                contentHeight += Math.Max(node.ChildCount - 1, 0) * node.Gap;
                node.Height = Min(Max(contentHeight, node.HeightRule.Min), node.HeightRule.Max);
            }
        }

        SizeAlongAxis(nodes, roots, xAxis: false);

        for (int index = 1; tree.HasAspectRatio && index < nodes.Length; index++)
        {
            ref LayoutNode node = ref nodes[index];
            if (node.AspectRatio != 0 && !node.IsFloating)
            {
                node.Width = node.AspectRatio * node.Height;
            }
        }

        Position(nodes);
    }

    /// <summary>
    /// Measures each wrapped text's height at the width the pass gave it, then works out heights up the tree again
    /// from the new text heights.
    /// </summary>
    private static void WrapText(LayoutTree tree, Span<LayoutNode> nodes)
    {
        var measurer = (ITextLayoutMeasurer)tree.Text;
        ReadOnlySpan<int> wrapped = tree.WrappedSpan;
        for (int index = 0; index < wrapped.Length; index++)
        {
            ref LayoutNode node = ref nodes[wrapped[index]];
            ElementText label = node.Options.Text!.Value;
            float contentWidth = node.Width - node.PaddingLeft - node.PaddingRight;
            float textHeight = 0;
            if (contentWidth > 0)
            {
                TextSize measured = measurer.Measure(label.Content, label.Style, TextShape.WrappedTo(contentWidth), label.Runs);
                LayoutTree.NonNegative(measured.Width, "measured width");
                LayoutTree.NonNegative(measured.Height, "measured height");
                textHeight = measured.Height;
            }

            float outer = textHeight + node.PaddingTop + node.PaddingBottom;
            LayoutTree.NonNegative(outer, "measured outer height");
            ElementSize requested = node.Options.Layout.Height;
            outer = Max(outer, requested.Min);
            if (requested.Max > 0)
            {
                outer = Min(outer, requested.Max);
            }

            node.HeightRule = LayoutAxisRule.Fixed(outer);
        }

        for (int index = nodes.Length - 1; index >= 0; index--)
        {
            CloseHeight(nodes, index);
        }
    }

    /// <summary>A node's size and minimum from its children (Clay's CloseElement).</summary>
    private static void Close(Span<LayoutNode> nodes, int index)
    {
        ref LayoutNode node = ref nodes[index];
        float leftRight = node.PaddingLeft + node.PaddingRight;
        float topBottom = node.PaddingTop + node.PaddingBottom;
        int count = node.ChildCount + (node.HasContent ? 1 : 0);

        if (node.Row)
        {
            node.Width = leftRight;
            node.MinWidth = leftRight;
            node.Height = 0;
            node.MinHeight = 0;
            if (node.HasContent)
            {
                // Content is a Fixed box: its width, no height.
                node.Width += node.ContentWidth;
                node.Height = Max(node.Height, topBottom);
                if (!node.ClipX)
                {
                    node.MinWidth += node.ContentWidth;
                }

                if (!node.ClipY)
                {
                    node.MinHeight = Max(node.MinHeight, topBottom);
                }
            }

            for (int child = node.FirstChild; child >= 0; child = nodes[child].NextSibling)
            {
                ref readonly LayoutNode item = ref nodes[child];
                node.Width += item.Width;
                node.Height = Max(node.Height, item.Height + topBottom);
                if (!node.ClipX)
                {
                    node.MinWidth += item.MinWidth;
                }

                if (!node.ClipY)
                {
                    node.MinHeight = Max(node.MinHeight, item.MinHeight + topBottom);
                }
            }

            float gaps = Math.Max(count - 1, 0) * node.Gap;
            node.Width += gaps;
            if (!node.ClipX)
            {
                node.MinWidth += gaps;
            }
        }
        else
        {
            node.Height = topBottom;
            node.MinHeight = topBottom;
            node.Width = 0;
            node.MinWidth = 0;
            if (node.HasContent)
            {
                node.Width = Max(node.Width, node.ContentWidth + leftRight);
                if (!node.ClipX)
                {
                    node.MinWidth = Max(node.MinWidth, node.ContentWidth + leftRight);
                }
            }

            for (int child = node.FirstChild; child >= 0; child = nodes[child].NextSibling)
            {
                ref readonly LayoutNode item = ref nodes[child];
                node.Height += item.Height;
                node.Width = Max(node.Width, item.Width + leftRight);
                if (!node.ClipY)
                {
                    node.MinHeight += item.MinHeight;
                }

                if (!node.ClipX)
                {
                    node.MinWidth = Max(node.MinWidth, item.MinWidth + leftRight);
                }
            }

            float gaps = Math.Max(count - 1, 0) * node.Gap;
            node.Height += gaps;
            if (!node.ClipY)
            {
                node.MinHeight += gaps;
            }
        }

        ref LayoutAxisRule width = ref node.WidthRule;
        ref LayoutAxisRule height = ref node.HeightRule;
        node.Width = Min(Max(node.Width, width.Min), width.Max);
        node.MinWidth = Min(Max(node.MinWidth, width.Min), width.Max);
        node.Height = Min(Max(node.Height, height.Min), height.Max);
        node.MinHeight = Min(Max(node.MinHeight, height.Min), height.Max);

        if (width.ShrinkPastContent)
        {
            node.MinWidth = Min(width.Min, width.Max);
        }

        if (height.ShrinkPastContent)
        {
            node.MinHeight = Min(height.Min, height.Max);
        }

        // A percent size comes from the parent, so it adds nothing to the parent's content.
        if (width.Kind == LayoutSizeKind.Percent)
        {
            node.Width = 0;
            node.MinWidth = 0;
        }

        if (height.Kind == LayoutSizeKind.Percent)
        {
            node.Height = 0;
            node.MinHeight = 0;
        }

        UpdateAspectRatio(ref node);
    }

    /// <summary>Works out a node's height and minimum height from its children again, as <see cref="Close"/> does.</summary>
    private static void CloseHeight(Span<LayoutNode> nodes, int index)
    {
        ref LayoutNode node = ref nodes[index];
        float topBottom = node.PaddingTop + node.PaddingBottom;
        int count = node.ChildCount + (node.HasContent ? 1 : 0);
        if (node.Row)
        {
            node.Height = 0;
            node.MinHeight = 0;
            if (node.HasContent)
            {
                node.Height = Max(node.Height, topBottom);
                if (!node.ClipY)
                {
                    node.MinHeight = Max(node.MinHeight, topBottom);
                }
            }

            for (int child = node.FirstChild; child >= 0; child = nodes[child].NextSibling)
            {
                ref readonly LayoutNode item = ref nodes[child];
                node.Height = Max(node.Height, item.Height + topBottom);
                if (!node.ClipY)
                {
                    node.MinHeight = Max(node.MinHeight, item.MinHeight + topBottom);
                }
            }
        }
        else
        {
            node.Height = topBottom;
            node.MinHeight = topBottom;
            for (int child = node.FirstChild; child >= 0; child = nodes[child].NextSibling)
            {
                ref readonly LayoutNode item = ref nodes[child];
                node.Height += item.Height;
                if (!node.ClipY)
                {
                    node.MinHeight += item.MinHeight;
                }
            }

            float gaps = Math.Max(count - 1, 0) * node.Gap;
            node.Height += gaps;
            if (!node.ClipY)
            {
                node.MinHeight += gaps;
            }
        }

        ref LayoutAxisRule height = ref node.HeightRule;
        node.Height = Min(Max(node.Height, height.Min), height.Max);
        node.MinHeight = Min(Max(node.MinHeight, height.Min), height.Max);
        if (height.ShrinkPastContent)
        {
            node.MinHeight = Min(height.Min, height.Max);
        }

        if (height.Kind == LayoutSizeKind.Percent)
        {
            node.Height = 0;
            node.MinHeight = 0;
        }
    }

    /// <summary>Fills in a missing width or height from the other through the aspect ratio.</summary>
    private static void UpdateAspectRatio(ref LayoutNode node)
    {
        float ratio = node.AspectRatio;
        if (ratio == 0)
        {
            return;
        }

        if (node.Width == 0 && node.Height != 0)
        {
            node.Width = node.Height * ratio;
        }
        else if (node.Width != 0 && node.Height == 0)
        {
            node.Height = node.Width * (1 / ratio);
        }
    }

    /// <summary>Sizes every node's children on one axis, root by root and breadth first (Clay's SizeContainersAlongAxis).</summary>
    private void SizeAlongAxis(Span<LayoutNode> nodes, ReadOnlySpan<int> roots, bool xAxis)
    {
        for (int rootIndex = 0; rootIndex < roots.Length; rootIndex++)
        {
            int root = roots[rootIndex];
            ref LayoutNode rootNode = ref nodes[root];

            // A floating Grow node takes its target's size.
            if (rootNode.IsFloating)
            {
                ref readonly LayoutNode target = ref nodes[rootNode.FloatTarget];
                if (rootNode.WidthRule.Kind == LayoutSizeKind.Grow)
                {
                    rootNode.Width = target.Width;
                }
                else if (rootNode.WidthRule.Kind == LayoutSizeKind.Percent)
                {
                    rootNode.Width = target.Width * rootNode.WidthRule.Fraction;
                }

                if (rootNode.HeightRule.Kind == LayoutSizeKind.Grow)
                {
                    rootNode.Height = target.Height;
                }
                else if (rootNode.HeightRule.Kind == LayoutSizeKind.Percent)
                {
                    rootNode.Height = target.Height * rootNode.HeightRule.Fraction;
                }
            }

            rootNode.Width = Min(Max(rootNode.Width, rootNode.WidthRule.Min), rootNode.WidthRule.Max);
            rootNode.Height = Min(Max(rootNode.Height, rootNode.HeightRule.Min), rootNode.HeightRule.Max);

            breadthFirst.Clear();
            breadthFirst.Add(root);
            for (int queued = 0; queued < breadthFirst.Count; queued++)
            {
                SizeChildren(nodes, breadthFirst[queued], xAxis);
            }
        }
    }

    private void SizeChildren(Span<LayoutNode> nodes, int parentIndex, bool xAxis)
    {
        ref LayoutNode parent = ref nodes[parentIndex];
        int growCount = 0;
        float parentSize = parent.Size(xAxis);
        float parentPadding = xAxis ? parent.PaddingLeft + parent.PaddingRight : parent.PaddingTop + parent.PaddingBottom;
        float innerContentSize = 0;
        float totalPaddingAndGaps = parentPadding;
        bool alongAxis = xAxis == parent.Row;
        bool clipped = xAxis ? parent.ClipX : parent.ClipY;
        float gap = parent.Gap;
        bool first = true;
        bool hasPercent = false;
        resizable.Clear();

        for (int child = parent.FirstChild; child >= 0; child = nodes[child].NextSibling)
        {
            ref readonly LayoutNode item = ref nodes[child];
            LayoutSizeKind kind = xAxis ? item.WidthRule.Kind : item.HeightRule.Kind;
            float childSize = item.Size(xAxis);
            if (item.ChildCount > 0)
            {
                breadthFirst.Add(child);
            }

            if (kind == LayoutSizeKind.Percent)
            {
                hasPercent = true;
            }
            else if (kind != LayoutSizeKind.Fixed)
            {
                resizable.Add(child);
            }

            if (alongAxis)
            {
                innerContentSize += kind == LayoutSizeKind.Percent ? 0 : childSize;
                if (kind == LayoutSizeKind.Grow)
                {
                    growCount++;
                }

                if (!first)
                {
                    innerContentSize += gap;
                    totalPaddingAndGaps += gap;
                }
            }
            else
            {
                innerContentSize = Max(childSize, innerContentSize);
            }

            first = false;
        }

        if (hasPercent)
        {
            // Percent children take their share of the content area: the parent less its padding and gaps.
            for (int child = parent.FirstChild; child >= 0; child = nodes[child].NextSibling)
            {
                ref LayoutNode item = ref nodes[child];
                ref LayoutAxisRule rule = ref xAxis ? ref item.WidthRule : ref item.HeightRule;
                if (rule.Kind != LayoutSizeKind.Percent)
                {
                    continue;
                }

                ref float childSize = ref xAxis ? ref item.Width : ref item.Height;
                childSize = rule.Clamp((parentSize - totalPaddingAndGaps) * rule.Fraction);
                if (alongAxis)
                {
                    innerContentSize += childSize;
                }

                UpdateAspectRatio(ref item);
            }
        }

        if (!alongAxis)
        {
            // Across the direction: Grow children fill the parent, everything stays within it and above its minimum.
            for (int index = 0; index < resizable.Count; index++)
            {
                ref LayoutNode item = ref nodes[resizable[index]];
                ref LayoutAxisRule rule = ref xAxis ? ref item.WidthRule : ref item.HeightRule;
                float minSize = xAxis ? item.MinWidth : item.MinHeight;
                ref float childSize = ref xAxis ? ref item.Width : ref item.Height;
                float maxSize = parentSize - parentPadding;
                // In a clipped parent, Grow children fill the content, not the visible box.
                if (clipped)
                {
                    maxSize = Max(maxSize, innerContentSize);
                }

                if (rule.Kind == LayoutSizeKind.Grow)
                {
                    childSize = Min(maxSize, rule.Max);
                }

                childSize = Max(minSize, Min(childSize, maxSize));
            }

            return;
        }

        float sizeToDistribute = parentSize - parentPadding - innerContentSize;
        if (sizeToDistribute < 0)
        {
            // A clipped parent leaves its children their size and hides what doesn't fit.
            if (clipped)
            {
                return;
            }

            Shrink(nodes, xAxis, sizeToDistribute);
        }
        else if (sizeToDistribute > 0 && growCount > 0)
        {
            for (int index = 0; index < resizable.Count; index++)
            {
                ref LayoutNode item = ref nodes[resizable[index]];
                if ((xAxis ? item.WidthRule.Kind : item.HeightRule.Kind) != LayoutSizeKind.Grow)
                {
                    RemoveSwapback(resizable, index--);
                }
            }

            Grow(nodes, xAxis, sizeToDistribute);
        }
    }

    /// <summary>Takes the overflow from the largest resizable children first, down to their minimums.</summary>
    private void Shrink(Span<LayoutNode> nodes, bool xAxis, float sizeToDistribute)
    {
        while (sizeToDistribute < -Epsilon && resizable.Count > 0)
        {
            float largest = 0;
            float secondLargest = 0;
            float sizeToAdd = sizeToDistribute;
            for (int index = 0; index < resizable.Count; index++)
            {
                float childSize = nodes[resizable[index]].Size(xAxis);
                if (FloatEqual(childSize, largest))
                {
                    continue;
                }

                if (childSize > largest)
                {
                    secondLargest = largest;
                    largest = childSize;
                }

                if (childSize < largest)
                {
                    secondLargest = Max(secondLargest, childSize);
                    sizeToAdd = secondLargest - largest;
                }
            }

            sizeToAdd = Max(sizeToAdd, sizeToDistribute / resizable.Count);
            float distributeBefore = sizeToDistribute;
            int countBefore = resizable.Count;
            for (int index = 0; index < resizable.Count; index++)
            {
                ref LayoutNode item = ref nodes[resizable[index]];
                ref float childSize = ref xAxis ? ref item.Width : ref item.Height;
                float minSize = xAxis ? item.MinWidth : item.MinHeight;
                float previous = childSize;
                if (FloatEqual(childSize, largest))
                {
                    childSize += sizeToAdd;
                    if (childSize <= minSize)
                    {
                        childSize = minSize;
                        RemoveSwapback(resizable, index--);
                    }

                    sizeToDistribute -= childSize - previous;
                }
            }

            if (sizeToDistribute == distributeBefore && resizable.Count == countBefore)
            {
                // A step that changes nothing would repeat forever (a child with a negative size); stop.
                StalledStepCount++;
                break;
            }
        }
    }

    /// <summary>Gives the free space to the smallest Grow children first, up to their maximums.</summary>
    private void Grow(Span<LayoutNode> nodes, bool xAxis, float sizeToDistribute)
    {
        while (sizeToDistribute > Epsilon && resizable.Count > 0)
        {
            float smallest = MaxFloat;
            float secondSmallest = MaxFloat;
            float sizeToAdd = sizeToDistribute;
            for (int index = 0; index < resizable.Count; index++)
            {
                float childSize = nodes[resizable[index]].Size(xAxis);
                if (FloatEqual(childSize, smallest))
                {
                    continue;
                }

                if (childSize < smallest)
                {
                    secondSmallest = smallest;
                    smallest = childSize;
                }

                if (childSize > smallest)
                {
                    secondSmallest = Min(secondSmallest, childSize);
                    sizeToAdd = secondSmallest - smallest;
                }
            }

            sizeToAdd = Min(sizeToAdd, sizeToDistribute / resizable.Count);
            float distributeBefore = sizeToDistribute;
            int countBefore = resizable.Count;
            for (int index = 0; index < resizable.Count; index++)
            {
                ref LayoutNode item = ref nodes[resizable[index]];
                ref float childSize = ref xAxis ? ref item.Width : ref item.Height;
                float maxSize = xAxis ? item.WidthRule.Max : item.HeightRule.Max;
                float previous = childSize;
                if (FloatEqual(childSize, smallest))
                {
                    childSize += sizeToAdd;
                    if (childSize >= maxSize)
                    {
                        childSize = maxSize;
                        RemoveSwapback(resizable, index--);
                    }

                    sizeToDistribute -= childSize - previous;
                }
            }

            if (sizeToDistribute == distributeBefore && resizable.Count == countBefore)
            {
                StalledStepCount++;
                break;
            }
        }
    }

    /// <summary>
    /// Places every node: children one after another from the parent's padding, moved by the parent's child offset;
    /// floating nodes on their target's anchor point plus their offset. Nodes are placed in tree order, so a floating
    /// node's target is always placed first.
    /// </summary>
    private static void Position(Span<LayoutNode> nodes)
    {
        nodes[0].X = 0;
        nodes[0].Y = 0;
        for (int index = 0; index < nodes.Length; index++)
        {
            ref LayoutNode node = ref nodes[index];
            if (node.IsFloating)
            {
                PlaceFloating(nodes, ref node);
            }

            if (node.ChildCount == 0)
            {
                continue;
            }

            float innerWidth = node.Width - (node.PaddingLeft + node.PaddingRight);
            float innerHeight = node.Height - (node.PaddingTop + node.PaddingBottom);
            float nextX = node.PaddingLeft;
            float nextY = node.PaddingTop;

            // Along the direction, the whole run of children moves when it doesn't fill the element.
            if (node.Row ? node.AlignX != ElementAlign.Start : node.AlignY != ElementAlign.Start)
            {
                float content = 0;
                for (int child = node.FirstChild; child >= 0; child = nodes[child].NextSibling)
                {
                    content += node.Row ? nodes[child].Width : nodes[child].Height;
                }

                content += Math.Max(node.ChildCount - 1, 0) * node.Gap;
                float extra = (node.Row ? innerWidth : innerHeight) - content;
                if ((node.Row ? node.AlignX : node.AlignY) == ElementAlign.Center)
                {
                    extra /= 2;
                }

                extra = Max(0, extra);
                if (node.Row)
                {
                    nextX += extra;
                }
                else
                {
                    nextY += extra;
                }
            }

            for (int child = node.FirstChild; child >= 0; child = nodes[child].NextSibling)
            {
                ref LayoutNode item = ref nodes[child];
                // Across the direction, each child is placed on its own.
                if (node.Row)
                {
                    nextY = node.AlignY == ElementAlign.Start
                        ? node.PaddingTop
                        : node.PaddingTop + Across(node.AlignY, innerHeight - item.Height);
                }
                else
                {
                    nextX = node.AlignX == ElementAlign.Start
                        ? node.PaddingLeft
                        : node.PaddingLeft + Across(node.AlignX, innerWidth - item.Width);
                }

                item.X = node.X + nextX + node.ChildOffsetX;
                item.Y = node.Y + nextY + node.ChildOffsetY;
                if (node.Row)
                {
                    nextX += item.Width + node.Gap;
                }
                else
                {
                    nextY += item.Height + node.Gap;
                }
            }
        }
    }

    private static float Across(ElementAlign align, float whiteSpace) => align switch
    {
        ElementAlign.Center => whiteSpace / 2,
        ElementAlign.End => whiteSpace,
        _ => 0
    };

    private static void PlaceFloating(Span<LayoutNode> nodes, ref LayoutNode node)
    {
        ref readonly LayoutNode target = ref nodes[node.FloatTarget];
        float x = Horizontal(node.ParentPoint) switch
        {
            0 => target.X,
            1 => target.X + target.Width / 2,
            _ => target.X + target.Width
        };
        switch (Horizontal(node.ElementPoint))
        {
            case 1:
                x -= node.Width / 2;
                break;
            case 2:
                x -= node.Width;
                break;
        }

        float y = Vertical(node.ParentPoint) switch
        {
            0 => target.Y,
            1 => target.Y + target.Height / 2,
            _ => target.Y + target.Height
        };
        switch (Vertical(node.ElementPoint))
        {
            case 1:
                y -= node.Height / 2;
                break;
            case 2:
                y -= node.Height;
                break;
        }

        node.X = x + node.FloatOffsetX;
        node.Y = y + node.FloatOffsetY;
    }

    private static int Horizontal(ElementAnchor anchor) => anchor switch
    {
        ElementAnchor.LeftTop or ElementAnchor.LeftCenter or ElementAnchor.LeftBottom => 0,
        ElementAnchor.CenterTop or ElementAnchor.CenterCenter or ElementAnchor.CenterBottom => 1,
        _ => 2
    };

    private static int Vertical(ElementAnchor anchor) => anchor switch
    {
        ElementAnchor.LeftTop or ElementAnchor.CenterTop or ElementAnchor.RightTop => 0,
        ElementAnchor.LeftCenter or ElementAnchor.CenterCenter or ElementAnchor.RightCenter => 1,
        _ => 2
    };

    private static bool FloatEqual(float left, float right)
    {
        float subtracted = left - right;
        return subtracted < Epsilon && subtracted > -Epsilon;
    }

    // Clay's ternaries: on equal or NaN inputs they return the second argument.
    private static float Max(float x, float y) => x > y ? x : y;

    private static float Min(float x, float y) => x < y ? x : y;

    private static void RemoveSwapback(List<int> list, int index)
    {
        int last = list.Count - 1;
        list[index] = list[last];
        list.RemoveAt(last);
    }
}
