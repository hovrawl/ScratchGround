namespace ScratchGround.Tests;

public sealed class FramePresentationTests
{
    private static readonly DrawColor Ink = new(1, 1, 1, 1);
    private static readonly DrawColor Accent = new(0.2f, 0.5f, 0.9f, 1);
    private static readonly DrawColor Shadow = new(0, 0, 0, 0.35f);
    private static readonly TextStyle Body = new("Segoe UI", 14);

    private sealed class FixedText : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 7, 16);
        public TextSize Measure(string text, TextStyle style, TextShape shape) => new(text.Length * 7, 16);
    }

    private static ElementFrame ArrangeWithFloating(out ArrangedElement card, out ArrangedElement badge, out ArrangedElement popup)
    {
        var ui = new UiBuilder();
        using (ui.OpenElement("root", new()
               {
                   Layout = new(ElementDirection.Column, Padding: 10, Gap: 8)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow
                   },
                   Background = new(new DrawColor(0.1f, 0.1f, 0.12f))
               }))
        {
            using (ui.OpenElement("card", new()
                   {
                       Layout = new(ElementDirection.Column, Padding: 8, Gap: 4)
                       {
                           Width = ElementSize.Fixed(200),
                           Height = ElementSize.Fixed(80)
                       },
                       Background = new(Accent, 8),
                       Interaction = new("card", 8)
                   }))
            {
                using (ui.OpenElement("label", new()
                       {
                           Text = new ElementText("Card", Body, Ink)
                       }))
                {
                }
            }

            using (ui.OpenElement("badge", new()
                   {
                       Layout = new() { Width = ElementSize.Fixed(60), Height = ElementSize.Fixed(24) },
                       Background = new(Ink, 4),
                       Interaction = new("badge", 4)
                   }))
            {
            }

            using (ui.OpenElement("popup", new()
                   {
                       Layout = new() { Width = ElementSize.Fixed(120), Height = ElementSize.Fixed(40) },
                       Background = new(new DrawColor(0.2f, 0.2f, 0.25f), 6),
                       Floating = new ElementFloating(OffsetX: 20, OffsetY: 20, ZIndex: 5)
                   }))
            {
            }
        }

        using var layout = new ClayLayoutAdapter(new FixedText());
        ElementFrame frame = layout.Arrange(ui, 400, 300);
        card = frame.Elements.Single(e => e.Id == "card");
        badge = frame.Elements.Single(e => e.Id == "badge");
        popup = frame.Elements.Single(e => e.Id == "popup");
        return frame;
    }

    [Fact]
    public void EmptyPassReturnsOriginalFrameReference()
    {
        ElementFrame frame = ArrangeWithFloating(out _, out _, out _);
        var presentation = new FramePresentation();
        ElementFrame result = presentation.Begin(frame).Build();
        Assert.Same(frame, result);
    }

    [Fact]
    public void BatchedTransformsMatchSequentialElementPresentation()
    {
        ElementFrame frame = ArrangeWithFloating(out ArrangedElement card, out ArrangedElement badge, out _);
        DrawRect targetBadge = new(badge.Bounds.X + 12, badge.Bounds.Y + 6, badge.Bounds.Width * 1.1f, badge.Bounds.Height);

        ElementFrame expected = ElementPresentation.MapSubtreeToBounds(
            ElementPresentation.TranslateSubtree(frame, card.Path, 15, -4),
            badge.Path,
            targetBadge);

        ElementFrame actual = new FramePresentation(frame)
            .TranslateSubtree(card.Path, 15, -4)
            .MapSubtreeToBounds(badge.Path, targetBadge)
            .Build();

        Assert.Equal(expected.Elements, actual.Elements);
        Assert.Equal(expected.Commands, actual.Commands);
        Assert.Equal(expected.CommandSources, actual.CommandSources);
    }

    [Fact]
    public void CustomDrawsPlaceBeforeElementAfterSubtreeInFlowBeforeFloatingAndOnTop()
    {
        ElementFrame frame = ArrangeWithFloating(out ArrangedElement card, out ArrangedElement badge, out ArrangedElement popup);

        var shadowCmd = new RoundedRectangleCommand(new DrawRect(0, 0, 210, 90), 10, Shadow);
        var afterCardCmd = new RoundedBorderCommand(card.Bounds, 8, 2, Ink);
        var inFlowCmd = new LineSegmentCommand(0, 0, 100, 100, 1, Accent);
        var onTopCmd = new RoundedRectangleCommand(new DrawRect(10, 10, 40, 20), 4, Ink);

        var presentation = new FramePresentation();
        ElementFrame presented = presentation
            .Begin(frame)
            .DrawOnTop(popup.Path, onTopCmd)
            .DrawInFlow(badge.Path, inFlowCmd)
            .DrawAfterElement(card.Path, afterCardCmd)
            .DrawBeforeElement(card.Path, shadowCmd)
            .Build();

        Assert.Equal(frame.Commands.Count + 4, presented.Commands.Count);
        Assert.Equal(presented.Commands.Count, presented.CommandSources.Count);

        int shadowIdx = IndexOfCommand(presented.Commands, shadowCmd);
        int cardBgIdx = FindFirstSourceIndex(presented.CommandSources, card.Path, skipIndex: shadowIdx);
        int labelIdx = presented.CommandSources.Select((s, i) => (s, i)).First(p => p.s.ElementPath.EndsWith("label", StringComparison.Ordinal)).i;
        int afterCardIdx = IndexOfCommand(presented.Commands, afterCardCmd);
        int inFlowIdx = IndexOfCommand(presented.Commands, inFlowCmd);
        int popupIdx = FindFirstSourceIndex(presented.CommandSources, popup.Path, skipIndex: -1);
        int onTopIdx = IndexOfCommand(presented.Commands, onTopCmd);

        Assert.True(shadowIdx < cardBgIdx, "Shadow should appear before card background.");
        Assert.True(labelIdx < afterCardIdx, "AfterElement should appear after card's child label.");
        Assert.True(afterCardIdx < inFlowIdx, "InFlow should appear after card and before floating popup.");
        Assert.True(inFlowIdx < popupIdx, "InFlow must stay underneath floating elements.");
        Assert.True(popupIdx < onTopIdx, "OnTop must appear after floating elements.");
        Assert.Equal(presented.Commands.Count - 1, onTopIdx);

        // Reusable across frames and trimmable when idle.
        presentation.TrimExcess();
        ElementFrame second = presentation.Begin(frame).DrawOnTop(popup.Path, onTopCmd).Build();
        Assert.Equal(frame.Commands.Count + 1, second.Commands.Count);
    }

    [Fact]
    public void BuildWithoutBeginAndUnknownAnchoredPathThrow()
    {
        ElementFrame frame = ArrangeWithFloating(out _, out _, out _);
        var presentation = new FramePresentation();
        Assert.Throws<InvalidOperationException>(() => presentation.Build());
        Assert.Throws<ArgumentException>(() =>
            presentation.Begin(frame).DrawBeforeElement("/missing", new LineSegmentCommand(0, 0, 1, 1, 1, Ink)).Build());
    }

    [Fact]
    public void NullableOptionStructsPreserveDefaultParameterlessValues()
    {
        ElementClip clip = new();
        Assert.True(clip.Horizontal);
        Assert.True(clip.Vertical);
        Assert.Equal(0, clip.OffsetX);
        Assert.Equal(0, clip.OffsetY);

        ElementFloating floating = new();
        Assert.True(floating.CapturesPointer);
        Assert.Equal(0, floating.ZIndex);

        Assert.True(typeof(UiBuilder.ElementScope).IsValueType);
        Assert.True(typeof(ElementBackground).IsValueType);
        Assert.True(typeof(ElementBorder).IsValueType);
        Assert.True(typeof(ElementText).IsValueType);
        Assert.True(typeof(ElementImage).IsValueType);
        Assert.True(typeof(ElementSharedTexture).IsValueType);
        Assert.True(typeof(ElementClip).IsValueType);
        Assert.True(typeof(ElementFloating).IsValueType);
        Assert.True(typeof(ElementInteraction).IsValueType);
    }

    [Fact]
    public void UiBuilderHostPassPreventsCompleteAndResetAndReusesAcrossFrames()
    {
        var ui = new UiBuilder();
        using var layout = new ClayLayoutAdapter(new FixedText());

        ui.BeginHostPass();
        try
        {
            using (ui.OpenElement("root", new() { Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Grow } }))
            {
                using (ui.OpenElement("a", new() { Text = new ElementText("Hello", Body, Ink) })) { }
            }

            Assert.Throws<InvalidOperationException>(() => ui.Complete());
            Assert.Throws<InvalidOperationException>(() => ui.Reset());

            ElementFrame direct = layout.Arrange(ui, 300, 200);
            Assert.Equal(2, direct.Elements.Count);
        }
        finally
        {
            ui.EndHostPass();
        }

        // Next frame reuses the same UiBuilder cleanly.
        ui.BeginHostPass();
        try
        {
            using (ui.OpenElement("root", new() { Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Grow } }))
            {
                using (ui.OpenElement("b", new() { Text = new ElementText("World", Body, Ink) })) { }
            }

            ElementFrame second = layout.Arrange(ui, 300, 200);
            Assert.Contains(second.Elements, e => e.Id == "b");
            Assert.DoesNotContain(second.Elements, e => e.Id == "a");
        }
        finally
        {
            ui.EndHostPass();
        }

        ui.TrimExcess();
    }

    [Fact]
    public void FrameCoreDoubleBufferedDirtyRegionWorksWithAndWithoutPriorDirtyCall()
    {
        var ui = new UiBuilder();
        using var layout = new ClayLayoutAdapter(new FixedText());
        var core = new FrameCore();

        void DescribePanel(UiBuilder b, DrawColor color)
        {
            using (b.OpenElement("root", new()
                   {
                       Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Grow },
                       Background = new(color)
                   }))
            {
            }
        }

        ui.Reset();
        DescribePanel(ui, Accent);
        core.Arrange(layout, ui, 400, 300, 96, null);
        // MarkRendered directly without calling DirtyRegion first must still encode previousCommandBuffer.
        core.MarkRendered();
        Assert.Equal(1, core.EncodedCommands.Length);

        ui.Reset();
        DescribePanel(ui, Accent);
        core.Arrange(layout, ui, 400, 300, 96, null);
        DirtyRegionResult same = core.DirtyRegion(false, 400, 300, 96);
        Assert.Equal(DirtyRegionKind.Unchanged, same.Kind);

        ui.Reset();
        DescribePanel(ui, Ink);
        core.Arrange(layout, ui, 400, 300, 96, null);
        DirtyRegionResult changed = core.DirtyRegion(false, 400, 300, 96);
        Assert.NotEqual(DirtyRegionKind.Unchanged, changed.Kind);

        core.ForgetRendered();
        DirtyRegionResult afterForget = core.DirtyRegion(false, 400, 300, 96);
        Assert.Equal(DirtyRegionKind.FullSurface, afterForget.Kind);
    }

    [Fact]
    public void IdleCacheTrimPolicyEscalatesAndComputesNextDelay()
    {
        var policy = new IdleCacheTrimPolicy(shallowDelaySeconds: 2, deepDelaySeconds: 30);

        Assert.Null(policy.Advance(isHidden: false, nowSeconds: 1));
        Assert.Null(policy.NextDelaySeconds(1));

        // Window becomes hidden at t=10 -> shallow scheduled in 2s.
        Assert.Null(policy.Advance(isHidden: true, nowSeconds: 10));
        Assert.Equal(2, policy.NextDelaySeconds(10)!.Value, 3);

        Assert.Null(policy.Advance(isHidden: true, nowSeconds: 11));
        Assert.Equal(1, policy.NextDelaySeconds(11)!.Value, 3);

        Assert.Equal(CacheTrimStage.Shallow, policy.Advance(isHidden: true, nowSeconds: 12));
        Assert.Equal(28, policy.NextDelaySeconds(12)!.Value, 3);

        Assert.Null(policy.Advance(isHidden: true, nowSeconds: 20));
        Assert.Equal(CacheTrimStage.Deep, policy.Advance(isHidden: true, nowSeconds: 40));
        Assert.Null(policy.NextDelaySeconds(40));

        // Returning to visible resets stage to Active.
        Assert.Equal(CacheTrimStage.Active, policy.Advance(isHidden: false, nowSeconds: 45));
        Assert.Null(policy.NextDelaySeconds(45));
    }

    [Fact]
    public void WindowsTextLayoutCacheTrimRetainsMostRecentlyUsedEntries()
    {
        var evicted = new List<string>();
        var cache = new WindowsTextLayoutCache<string, string>(capacity: 8, onEvict: evicted.Add);
        cache.Add("a", "A");
        cache.Add("b", "B");
        cache.Add("c", "C");
        cache.Add("d", "D");

        // Touch "a" so order from MRU to LRU is a, d, c, b.
        Assert.True(cache.TryGetValue("a", out string? hit));
        Assert.Equal("A", hit);

        cache.Trim(maxEntries: 2);
        Assert.Equal(2, cache.Count);
        Assert.Equal(["B", "C"], evicted);
        Assert.True(cache.TryGetValue("a", out _));
        Assert.True(cache.TryGetValue("d", out _));

        cache.Trim(maxEntries: 0);
        Assert.Equal(0, cache.Count);
        Assert.Equal(4, evicted.Count);
    }

    private static int IndexOfCommand(IReadOnlyList<DrawCommand> commands, DrawCommand target)
    {
        for (int i = 0; i < commands.Count; i++)
        {
            if (ReferenceEquals(commands[i], target))
            {
                return i;
            }
        }

        return -1;
    }

    private static int FindFirstSourceIndex(IReadOnlyList<DrawCommandSource> sources, string path, int skipIndex)
    {
        for (int i = 0; i < sources.Count; i++)
        {
            if (i != skipIndex && sources[i].ElementPath == path)
            {
                return i;
            }
        }

        return -1;
    }
}
