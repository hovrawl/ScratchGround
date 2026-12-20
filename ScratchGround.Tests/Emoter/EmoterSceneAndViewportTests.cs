using ScratchGround.Emoter.Data;
using ScratchGround.Emoter.Storage;
using ScratchGround.Emoter.Ui;
using ScratchGround.Emoter.Windows;

namespace ScratchGround.Tests.Emoter;

public sealed class EmoterSceneAndViewportTests
{
    [Fact]
    public void Viewport_ComputesVisibleRowWindowAndScrollbarFractions()
    {
        EmojiGridViewport viewport = new(columns: 8, visibleRows: 6);

        GridWindow initial = viewport.ComputeWindow(totalItems: 100);
        Assert.Equal(0, initial.FirstRow);
        Assert.Equal(13, initial.TotalRows);
        Assert.Equal(0, initial.StartIndex);
        Assert.Equal(48, initial.EndExclusive);
        Assert.Equal(0f, initial.ThumbOffsetFraction);
        Assert.InRange(initial.ThumbHeightFraction, 0.12f, 1f);

        Assert.True(viewport.EnsureIndexVisible(index: 56, totalItems: 100, animate: false)); // row 7
        GridWindow scrolled = viewport.ComputeWindow(totalItems: 100);
        Assert.Equal(2, scrolled.FirstRow); // rows 2..7 visible
        Assert.Equal(16, scrolled.StartIndex);
        Assert.Equal(64, scrolled.EndExclusive);
        Assert.True(scrolled.ThumbOffsetFraction > 0f);

        Assert.True(viewport.ScrollByWheel(wheelDelta: -120, totalItems: 100, rowsPerNotch: 2));
        Assert.Equal(4, viewport.ScrollRow);
        Assert.True(viewport.IsAnimating);

        Assert.True(viewport.ScrollByRows(100, totalItems: 100, animate: false));
        Assert.Equal(7, viewport.ScrollRow); // max scroll = 13 - 6 = 7
        Assert.False(viewport.ScrollByRows(1, totalItems: 100));
    }

    [Fact]
    public void Scene_Describe_VirtualizesFullCatalogToVisibleCellsAndArrangesInClay()
    {
        TestTextLayout layout = new();
        EmoterScene scene = new(EmojiCatalog.Default, new RecentEmojiStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json")), new DummyClipboard());
        scene.ResetForSummon();

        IReadOnlyList<ElementDescription> description = scene.Describe(layout);
        using ClayLayoutAdapter adapter = new(layout);
        ElementFrame frame = adapter.Arrange(description, EmoterScene.WindowWidth, EmoterScene.WindowHeight);

        int emojiCellCount = frame.Elements.Count(e => e.Options.Interaction?.Action?.StartsWith("emoji:", StringComparison.Ordinal) == true);
        Assert.Equal(EmoterScene.GridColumns * EmoterScene.VisibleGridRows, emojiCellCount);
    }

    [Fact]
    public void Scene_TypingNavigationInsertCopyAndDismiss_WorkEndToEnd()
    {
        TestTextLayout layout = new();
        EmoterScene scene = new(EmojiCatalog.Default, new RecentEmojiStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json")), new DummyClipboard());
        scene.ResetForSummon();
        scene.SetEditorLayout(layout);

        foreach (char ch in "fire")
        {
            Assert.True(scene.HandleInput(CharEvent(ch)));
        }

        Assert.Equal("fire", scene.Query);
        Assert.NotEmpty(scene.Matches);
        Assert.Equal("🔥", scene.SelectedEntry?.Glyph);

        // Enter emits Insert command
        Assert.True(scene.HandleInput(KeyEvent(WindowsUiKey.Enter)));
        EmoterCommand insertCmd = scene.TakePendingCommand();
        Assert.Equal(EmoterCommandKind.Insert, insertCmd.Kind);
        Assert.Equal("🔥", insertCmd.Glyph);

        // Ctrl+Enter emits Copy command
        Assert.True(scene.HandleInput(KeyEvent(WindowsUiKey.Enter, control: true)));
        EmoterCommand copyCmd = scene.TakePendingCommand();
        Assert.Equal(EmoterCommandKind.Copy, copyCmd.Kind);
        Assert.Equal("🔥", copyCmd.Glyph);

        // Ctrl+C without text selection emits Copy command
        Assert.True(scene.HandleInput(KeyEvent(WindowsUiKey.C, control: true)));
        EmoterCommand ctrlCCmd = scene.TakePendingCommand();
        Assert.Equal(EmoterCommandKind.Copy, ctrlCCmd.Kind);
        Assert.Equal("🔥", ctrlCCmd.Glyph);

        // Escape emits Dismiss command
        Assert.True(scene.HandleInput(KeyEvent(WindowsUiKey.Escape)));
        Assert.Equal(EmoterCommandKind.Dismiss, scene.TakePendingCommand().Kind);
    }

    [Fact]
    public void Scene_ArrowAndPageNavigation_AutoScrollsViewport()
    {
        TestTextLayout layout = new();
        EmoterScene scene = new(EmojiCatalog.Default, new RecentEmojiStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json")), new DummyClipboard());
        scene.ResetForSummon();
        scene.SetEditorLayout(layout);

        Assert.Equal(0, scene.SelectedIndex);
        Assert.Equal(0, scene.Viewport.ScrollRow);

        Assert.True(scene.HandleInput(KeyEvent(WindowsUiKey.PageDown)));
        Assert.Equal(EmoterScene.GridColumns * EmoterScene.VisibleGridRows, scene.SelectedIndex);
        Assert.True(scene.Viewport.ScrollRow > 0);

        Assert.True(scene.HandleInput(KeyEvent(WindowsUiKey.PageUp)));
        Assert.Equal(0, scene.SelectedIndex);
        Assert.Equal(0, scene.Viewport.ScrollRow);
    }

    [Fact]
    public void Scene_EmptySearchResults_RendersEmptyStateAndIgnoresEnter()
    {
        TestTextLayout layout = new();
        EmoterScene scene = new(EmojiCatalog.Default, new RecentEmojiStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json")), new DummyClipboard());
        scene.ResetForSummon();
        scene.SetEditorLayout(layout);

        foreach (char ch in "zzzzzznotanemoji")
        {
            scene.HandleInput(CharEvent(ch));
        }

        Assert.Empty(scene.Matches);
        Assert.Null(scene.SelectedEntry);
        Assert.False(scene.HandleInput(KeyEvent(WindowsUiKey.Enter)));
        Assert.Equal(EmoterCommandKind.None, scene.TakePendingCommand().Kind);

        IReadOnlyList<ElementDescription> description = scene.Describe(layout);
        using ClayLayoutAdapter adapter = new(layout);
        ElementFrame frame = adapter.Arrange(description, EmoterScene.WindowWidth, EmoterScene.WindowHeight);
        Assert.Contains(frame.Elements, e => e.Id == "empty-state");
    }

    [Fact]
    public void Scene_TypingBeforePointerEnters_KeepsHorizontalScrollAtZero()
    {
        TestTextLayout layout = new();
        EmoterScene scene = new(EmojiCatalog.Default, new RecentEmojiStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json")), new DummyClipboard());
        scene.SetEditorLayout(layout);
        scene.ResetForSummon();

        foreach (char ch in "fire")
        {
            Assert.True(scene.HandleInput(CharEvent(ch)));
        }

        IReadOnlyList<ElementDescription> description = scene.Describe(layout);
        using ClayLayoutAdapter adapter = new(layout);
        ElementFrame arranged = adapter.Arrange(description, EmoterScene.WindowWidth, EmoterScene.WindowHeight);
        ElementFrame presented = scene.PresentFrame(arranged);

        ArrangedElement searchElement = Assert.Single(presented.Elements, e => e.Id == "search-input");
        Assert.NotNull(searchElement.Options.EditableText);
        Assert.Equal("fire", searchElement.Options.EditableText!.Text);
        Assert.Equal(0f, searchElement.Options.EditableText.HorizontalScroll);
    }

    [Fact]
    public void Scene_PresentFrame_AddsDropShadowAndNoSquareWindowBorder()
    {
        TestTextLayout layout = new();
        EmoterScene scene = new(EmojiCatalog.Default, new RecentEmojiStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json")), new DummyClipboard());
        scene.ResetForSummon();

        IReadOnlyList<ElementDescription> description = scene.Describe(layout);
        using ClayLayoutAdapter adapter = new(layout);
        ElementFrame arranged = adapter.Arrange(description, EmoterScene.WindowWidth, EmoterScene.WindowHeight);
        ElementFrame presented = scene.PresentFrame(arranged);

        ArrangedElement root = Assert.Single(presented.Elements, e => e.Id == "emoter-root");
        Assert.Null(root.Options.Border);
        Assert.Null(root.Options.Background);

        ArrangedElement card = Assert.Single(presented.Elements, e => e.Id == "emoter-card");
        Assert.NotNull(card.Options.Background);
        Assert.NotNull(card.Options.Border);
        Assert.Equal(card.Options.Background!.Value.Radius, card.Options.Border!.Value.Radius);

        Assert.True(presented.Commands.Count > arranged.Commands.Count);
        Assert.Equal(presented.Commands.Count, presented.CommandSources.Count);
        const int shadowCount = 20;
        for (int i = 0; i < shadowCount; i++)
        {
            RoundedRectangleCommand shadow = Assert.IsType<RoundedRectangleCommand>(presented.Commands[i]);
            Assert.True(shadow.Bounds.X >= 0f, $"Shadow layer {i} clipped on left: {shadow.Bounds.X}");
            Assert.True(shadow.Bounds.Y >= 0f, $"Shadow layer {i} clipped on top: {shadow.Bounds.Y}");
            Assert.True(shadow.Bounds.Right <= EmoterScene.WindowWidth, $"Shadow layer {i} clipped on right: {shadow.Bounds.Right}");
            Assert.True(shadow.Bounds.Bottom <= EmoterScene.WindowHeight, $"Shadow layer {i} clipped on bottom: {shadow.Bounds.Bottom}");
        }
    }

    [Fact]
    public void Scene_SmoothScrollAnimation_InterpolatesSubRowOffsetClipsGridAndSettles()
    {
        TestTextLayout layout = new();
        EmoterScene scene = new(EmojiCatalog.Default, new RecentEmojiStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json")), new DummyClipboard());
        scene.ResetForSummon();
        scene.SetEditorLayout(layout);

        WindowsUiInputEvent wheelDown = new(
            WindowsUiInputKind.PointerWheel,
            null,
            null,
            null,
            100,
            100,
            96,
            0.1,
            WheelDelta: -120);

        Assert.True(scene.HandleInput(wheelDown));
        Assert.True(scene.HasActiveAnimations);
        Assert.Equal(3, scene.Viewport.ScrollRow);

        // Advance one 60Hz frame — should be mid-scroll with fractional row offset and clipped grid.
        Assert.True(scene.AdvanceAnimations(1.0 / 60.0));
        GridWindow midWindow = scene.Viewport.ComputeWindow(scene.Matches.Count);
        Assert.True(midWindow.SubRowFraction > 0f);
        Assert.Equal(EmoterScene.VisibleGridRows + 1, midWindow.RenderRows);

        IReadOnlyList<ElementDescription> midDesc = scene.Describe(layout);
        using ClayLayoutAdapter adapter = new(layout);
        ElementFrame arranged = adapter.Arrange(midDesc, EmoterScene.WindowWidth, EmoterScene.WindowHeight);
        ElementFrame presented = scene.PresentFrame(arranged);

        int midCellCount = presented.Elements.Count(e => e.Options.Interaction?.Action?.StartsWith("emoji:", StringComparison.Ordinal) == true);
        Assert.Equal(EmoterScene.GridColumns * (EmoterScene.VisibleGridRows + 1), midCellCount);
        int cachedEmojiCommandCount = presented.Commands.OfType<TextBoxCommand>().Count(c => c.CacheBitmap);
        Assert.Equal(midCellCount, cachedEmojiCommandCount);
        Assert.Contains(presented.Commands, c => c is PushClipCommand);
        Assert.Contains(presented.Commands, c => c is PopClipCommand);
        Assert.Equal(presented.Commands.Count, presented.CommandSources.Count);

        ArrangedElement gridRows = Assert.Single(presented.Elements, e => e.Id == "grid-rows");
        foreach (ArrangedElement cell in presented.Elements.Where(e => e.Options.Interaction?.Action?.StartsWith("emoji:", StringComparison.Ordinal) == true))
        {
            Assert.True(cell.Bounds.Y >= gridRows.Bounds.Y - 0.01f);
            Assert.True(cell.Bounds.Bottom <= gridRows.Bounds.Bottom + 0.01f);
        }

        // Advance until settled.
        for (int i = 0; i < 60 && scene.HasActiveAnimations; i++)
        {
            scene.AdvanceAnimations(1.0 / 60.0);
        }

        Assert.False(scene.HasActiveAnimations);
        GridWindow settled = scene.Viewport.ComputeWindow(scene.Matches.Count);
        Assert.Equal(0f, settled.SubRowFraction);
        Assert.Equal(EmoterScene.VisibleGridRows, settled.RenderRows);
        Assert.Equal(3, settled.FirstRow);
    }

    [Fact]
    public void Visibility_SummonAnimation_TransitionsFromHiddenToVisibleRest()
    {
        EmoterVisibility visibility = new();
        Assert.False(visibility.TargetVisible);
        Assert.False(visibility.CurrentPresentation.IsVisible);

        visibility.RequestSummon();
        Assert.True(visibility.TargetVisible);

        WindowsUiSurfaceAnimation? animation = visibility.TakePendingAnimation(nowSeconds: 1.0);
        Assert.NotNull(animation);
        Assert.True(visibility.IsAnimating);
        Assert.Null(visibility.TakePendingAnimation(nowSeconds: 1.01));
        Assert.False(animation!.StartPresentation.IsVisible);
        Assert.True(animation.EndPresentation.IsVisible);
        Assert.True(animation.EndPresentation.AcceptsInput);

        visibility.CompleteAnimation(nowSeconds: 1.0 + EmoterVisibility.SummonDurationSeconds);
        Assert.False(visibility.IsAnimating);
        Assert.Equal(WindowsUiSurfacePresentation.VisibleRest, visibility.CurrentPresentation);

        visibility.DismissImmediate();
        Assert.False(visibility.TargetVisible);
        Assert.False(visibility.CurrentPresentation.IsVisible);
    }

    [Fact]
    public void Visibility_DismissAnimation_KeepsSurfaceVisibleUntilCompletionThenHides()
    {
        EmoterVisibility visibility = new();
        visibility.RequestSummon();
        Assert.NotNull(visibility.TakePendingAnimation(nowSeconds: 1.0));
        visibility.CompleteAnimation(nowSeconds: 1.0 + EmoterVisibility.SummonDurationSeconds);

        visibility.RequestDismiss();
        Assert.False(visibility.TargetVisible);
        Assert.True(visibility.IsVisible);
        Assert.True(visibility.CurrentPresentation.IsVisible);
        Assert.False(visibility.CurrentPresentation.AcceptsInput);

        WindowsUiSurfaceAnimation? dismiss = visibility.TakePendingAnimation(nowSeconds: 2.0);
        Assert.NotNull(dismiss);
        Assert.True(visibility.IsAnimating);
        Assert.True(visibility.IsVisible);
        Assert.True(dismiss!.StartPresentation.IsVisible);
        Assert.False(dismiss.StartPresentation.AcceptsInput);
        Assert.Equal(1f, dismiss.StartPresentation.Opacity);
        Assert.False(dismiss.EndPresentation.IsVisible);
        Assert.Equal(0f, dismiss.EndPresentation.Opacity);

        // Repeated RequestDismiss while already dismissing is a no-op.
        visibility.RequestDismiss();
        Assert.Null(visibility.TakePendingAnimation(nowSeconds: 2.02));

        WindowsUiSurfacePresentation midpoint = dismiss.Evaluate(2.0 + EmoterVisibility.DismissDurationSeconds * 0.5);
        Assert.InRange(midpoint.Opacity, 0.01f, 0.99f);

        visibility.CompleteAnimation(nowSeconds: 2.0 + EmoterVisibility.DismissDurationSeconds);
        Assert.False(visibility.IsAnimating);
        Assert.False(visibility.IsVisible);
        Assert.False(visibility.CurrentPresentation.IsVisible);
    }

    [Fact]
    public void Visibility_SummonMidDismiss_ReversesSmoothlyFromCurrentPose()
    {
        EmoterVisibility visibility = new();
        visibility.RequestSummon();
        Assert.NotNull(visibility.TakePendingAnimation(nowSeconds: 1.0));
        visibility.CompleteAnimation(nowSeconds: 1.0 + EmoterVisibility.SummonDurationSeconds);

        visibility.RequestDismiss();
        WindowsUiSurfaceAnimation? dismiss = visibility.TakePendingAnimation(nowSeconds: 2.0);
        Assert.NotNull(dismiss);

        double interruptTime = 2.0 + EmoterVisibility.DismissDurationSeconds * 0.5;
        WindowsUiSurfacePresentation expectedStart = dismiss!.Evaluate(interruptTime);

        visibility.RequestSummon();
        Assert.True(visibility.TargetVisible);
        WindowsUiSurfaceAnimation? recover = visibility.TakePendingAnimation(nowSeconds: interruptTime);
        Assert.NotNull(recover);
        Assert.True(recover!.StartPresentation.IsVisible);
        Assert.Equal(expectedStart.Opacity, recover.StartPresentation.Opacity, precision: 3);
        Assert.Equal(expectedStart.OffsetYDips, recover.StartPresentation.OffsetYDips, precision: 3);
        Assert.Equal(WindowsUiSurfacePresentation.VisibleRest, recover.EndPresentation);

        visibility.CompleteAnimation(nowSeconds: interruptTime + EmoterVisibility.SummonDurationSeconds);
        Assert.False(visibility.IsAnimating);
        Assert.Equal(WindowsUiSurfacePresentation.VisibleRest, visibility.CurrentPresentation);
    }

    [Fact]
    public void EmojiFontSupport_FiltersUnsupportedGlyphsAndKeepsStandardEmojis()
    {
        EmojiCatalog filtered = EmojiFontSupport.FilterSupported(EmojiCatalog.Default);

        Assert.True(filtered.Entries.Count > 1500, $"Expected > 1500 supported emojis, got {filtered.Entries.Count}.");
        Assert.True(filtered.Entries.Count <= EmojiCatalog.Default.Entries.Count);
        Assert.True(filtered.TryGetByGlyph("🔥", out _));
        Assert.True(filtered.TryGetByGlyph("😀", out _));
        Assert.True(filtered.TryGetByGlyph("👨‍💻", out _));
        Assert.True(filtered.TryGetByGlyph("🇬🇧", out _));
        Assert.True(filtered.TryGetByGlyph("0️⃣", out _));
        Assert.True(filtered.TryGetByGlyph("☀️", out _));
        Assert.True(filtered.TryGetByGlyph("❤️", out _));
        // U+1FAEB ("cracking face") is a newer Unicode emoji not present in current Windows 11 Segoe UI Emoji.
        Assert.False(filtered.TryGetByGlyph("\U0001FAEB", out _));
    }

    [Fact]
    public void Scene_ScrollbarTrackClickAnimatesAndDragTracksDirectlyUntilPointerUp()
    {
        TestTextLayout layout = new();
        EmoterScene scene = new(EmojiCatalog.Default, new RecentEmojiStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json")), new DummyClipboard());
        scene.SetEditorLayout(layout);
        scene.ResetForSummon();

        using ClayLayoutAdapter adapter = new(layout);
        ElementFrame frame = scene.PresentFrame(adapter.Arrange(scene.Describe(layout), EmoterScene.WindowWidth, EmoterScene.WindowHeight));
        ArrangedElement track = Assert.Single(frame.Elements, e => e.Id == "scrollbar-track");

        int trackX = (int)MathF.Round(track.Bounds.X + track.Bounds.Width * 0.5f);
        int nearBottomY = (int)MathF.Round(track.Bounds.Bottom - 4f);
        int midY = (int)MathF.Round(track.Bounds.Y + track.Bounds.Height * 0.5f);
        int topY = (int)MathF.Round(track.Bounds.Y + 2f);

        // Clicking the track sets the target and animates smoothly rather than snapping immediately.
        Assert.True(scene.HandleInput(PointerEvent(WindowsUiInputKind.PointerDown, trackX, nearBottomY, track.Path, frame, WindowsUiPointerButton.Primary)));
        Assert.True(scene.IsDraggingScrollbar);
        int maxScroll = scene.Viewport.MaxScrollRowFor(scene.Matches.Count);
        Assert.True(scene.Viewport.TargetScrollRows > maxScroll * 0.8f);
        Assert.Equal(0f, scene.Viewport.CurrentScrollRows);
        Assert.True(scene.Viewport.IsAnimating);
        Assert.True(scene.HasActiveAnimations);

        // Sub-threshold jitter does not cancel the smooth click animation.
        Assert.False(scene.HandleInput(PointerEvent(WindowsUiInputKind.PointerMoved, trackX, nearBottomY - 1, track.Path, frame)));
        Assert.True(scene.Viewport.IsAnimating);

        // Advancing animation interpolates CurrentScrollRows toward TargetScrollRows.
        scene.AdvanceAnimations(1.0 / 60.0);
        Assert.True(scene.Viewport.CurrentScrollRows > 0f);
        Assert.True(scene.Viewport.CurrentScrollRows < scene.Viewport.TargetScrollRows);

        // Dragging past the threshold switches to immediate 1:1 tracking.
        Assert.True(scene.HandleInput(PointerEvent(WindowsUiInputKind.PointerMoved, trackX, midY, track.Path, frame)));
        Assert.InRange(scene.Viewport.CurrentScrollRows, maxScroll * 0.35f, maxScroll * 0.65f);
        Assert.False(scene.Viewport.IsAnimating);

        Assert.True(scene.HandleInput(PointerEvent(WindowsUiInputKind.PointerMoved, trackX, topY, track.Path, frame)));
        Assert.Equal(0f, scene.Viewport.CurrentScrollRows);

        Assert.True(scene.HandleInput(PointerEvent(WindowsUiInputKind.PointerUp, trackX, topY, track.Path, frame, WindowsUiPointerButton.Primary)));
        Assert.False(scene.IsDraggingScrollbar);
    }

    [Fact]
    public void Scene_ScrollbarThumbDrag_TracksDirectlyFromGrabOffset()
    {
        TestTextLayout layout = new();
        EmoterScene scene = new(EmojiCatalog.Default, new RecentEmojiStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json")), new DummyClipboard());
        scene.SetEditorLayout(layout);
        scene.ResetForSummon();

        using ClayLayoutAdapter adapter = new(layout);
        ElementFrame frame = scene.PresentFrame(adapter.Arrange(scene.Describe(layout), EmoterScene.WindowWidth, EmoterScene.WindowHeight));
        ArrangedElement thumb = Assert.Single(frame.Elements, e => e.Id == "scrollbar-thumb");
        ArrangedElement track = Assert.Single(frame.Elements, e => e.Id == "scrollbar-track");

        int thumbX = (int)MathF.Round(thumb.Bounds.X + thumb.Bounds.Width * 0.5f);
        int thumbCenterY = (int)MathF.Round(thumb.Bounds.Y + thumb.Bounds.Height * 0.5f);
        int midY = (int)MathF.Round(track.Bounds.Y + track.Bounds.Height * 0.5f);

        Assert.True(scene.HandleInput(PointerEvent(WindowsUiInputKind.PointerDown, thumbX, thumbCenterY, thumb.Path, frame, WindowsUiPointerButton.Primary)));
        Assert.True(scene.IsDraggingScrollbar);
        Assert.Equal(0f, scene.Viewport.CurrentScrollRows);

        int maxScroll = scene.Viewport.MaxScrollRowFor(scene.Matches.Count);
        Assert.True(scene.HandleInput(PointerEvent(WindowsUiInputKind.PointerMoved, thumbX, midY, track.Path, frame)));
        Assert.InRange(scene.Viewport.CurrentScrollRows, maxScroll * 0.35f, maxScroll * 0.65f);
        Assert.False(scene.Viewport.IsAnimating);

        Assert.True(scene.HandleInput(PointerEvent(WindowsUiInputKind.PointerUp, thumbX, midY, track.Path, frame, WindowsUiPointerButton.Primary)));
        Assert.False(scene.IsDraggingScrollbar);
    }

    [Fact]
    public void Scene_DelayedHoverTooltip_AppearsAfterDelayAndHidesOnLeave()
    {
        TestTextLayout layout = new();
        EmoterScene scene = new(EmojiCatalog.Default, new RecentEmojiStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json")), new DummyClipboard());
        scene.SetEditorLayout(layout);
        scene.ResetForSummon();

        using ClayLayoutAdapter adapter = new(layout);
        ElementFrame frame = scene.PresentFrame(adapter.Arrange(scene.Describe(layout), EmoterScene.WindowWidth, EmoterScene.WindowHeight));
        ArrangedElement cell = Assert.Single(frame.Elements, e => e.Id == "cell-3");
        int cellX = (int)MathF.Round(cell.Bounds.X + cell.Bounds.Width * 0.5f);
        int cellY = (int)MathF.Round(cell.Bounds.Y + cell.Bounds.Height * 0.5f);

        Assert.True(scene.HandleInput(PointerEvent(WindowsUiInputKind.PointerMoved, cellX, cellY, cell.Path, frame)));
        Assert.Equal(3, scene.SelectedIndex);
        Assert.False(scene.IsTooltipVisible);
        Assert.True(scene.HasActiveAnimations);

        // Advance partway through the delay — tooltip must still be hidden.
        scene.AdvanceAnimations(0.05);
        Assert.False(scene.IsTooltipVisible);

        // Advance past TooltipDelaySeconds (and let highlight spring settle).
        for (int i = 0; i < 30; i++)
        {
            scene.AdvanceAnimations(0.03);
        }

        Assert.True(scene.IsTooltipVisible);
        Assert.Equal(scene.Matches[3].Entry.Name, scene.TooltipText);
        Assert.False(scene.HasActiveAnimations);

        ElementFrame tooltipFrame = scene.PresentFrame(adapter.Arrange(scene.Describe(layout), EmoterScene.WindowWidth, EmoterScene.WindowHeight));
        ArrangedElement card = Assert.Single(tooltipFrame.Elements, e => e.Id == "emoter-card");
        TextBoxCommand tooltipText = Assert.Single(
            tooltipFrame.Commands.OfType<TextBoxCommand>(),
            c => c.Text == scene.Matches[3].Entry.Name && c.Bounds.Y < cell.Bounds.Y);
        Assert.True(tooltipText.Bounds.X >= card.Bounds.X);
        Assert.True(tooltipText.Bounds.Right <= card.Bounds.Right);

        Assert.True(scene.HandleInput(PointerEvent(WindowsUiInputKind.PointerLeft, -1, -1, null, tooltipFrame)));
        Assert.False(scene.IsTooltipVisible);
        Assert.Null(scene.TooltipText);
    }

    [Fact]
    public void SelectionHighlightSpring_OvershootsAndSettlesWithJumpySlide()
    {
        TestTextLayout layout = new();
        EmoterScene scene = new(EmojiCatalog.Default, new RecentEmojiStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json")), new DummyClipboard());
        scene.SetEditorLayout(layout);
        scene.ResetForSummon();

        Assert.False(scene.HighlightSpring.IsAnimating);
        Assert.Equal(0f, scene.HighlightSpring.CurrentX);

        Assert.True(scene.HandleInput(KeyEvent(WindowsUiKey.Right)));
        Assert.Equal(1, scene.SelectedIndex);
        Assert.True(scene.HighlightSpring.IsAnimating);
        Assert.True(scene.HasActiveAnimations);

        float targetX = scene.HighlightSpring.TargetX;
        float maxX = 0f;
        bool sawHopOrStretch = false;
        for (int i = 0; i < 60 && scene.HighlightSpring.IsAnimating; i++)
        {
            scene.AdvanceAnimations(1.0 / 60.0);
            if (scene.HighlightSpring.CurrentX > maxX)
            {
                maxX = scene.HighlightSpring.CurrentX;
            }

            DrawRect rect = scene.HighlightSpring.GetPresentedRect(0f, 0f, 39f, 36f);
            if (rect.Y < -0.1f || rect.Width > 39.2f)
            {
                sawHopOrStretch = true;
            }
        }

        Assert.True(maxX > targetX, $"Expected underdamped overshoot past {targetX}, max was {maxX}.");
        Assert.True(sawHopOrStretch, "Expected subtle hop or elastic stretch during horizontal slide.");
        Assert.False(scene.HighlightSpring.IsAnimating);
        Assert.Equal(targetX, scene.HighlightSpring.CurrentX);
        Assert.Equal(0f, scene.HighlightSpring.CurrentY);
    }

    [Fact]
    public void SettingsStore_PersistsKeepOpenAndThemeAndHandlesCorruptFile()
    {
        string path = Path.Combine(Path.GetTempPath(), $"emoter-settings-{Guid.NewGuid():N}.json");
        try
        {
            EmoterSettingsStore store = new(path);
            store.Load();
            Assert.False(store.KeepOpen);
            Assert.Equal(EmoterThemePreference.System, store.Theme);

            store.SetKeepOpen(true);
            store.SetTheme(EmoterThemePreference.Light);

            EmoterSettingsStore reloaded = new(path);
            reloaded.Load();
            Assert.True(reloaded.KeepOpen);
            Assert.Equal(EmoterThemePreference.Light, reloaded.Theme);

            File.WriteAllText(path, "{ broken json");
            reloaded.Load();
            Assert.False(reloaded.KeepOpen);
            Assert.Equal(EmoterThemePreference.System, reloaded.Theme);
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Fact]
    public void SettingsView_TogglesModeUpdatesThemeAndKeepOpenAndVirtualizesList()
    {
        string settingsPath = Path.Combine(Path.GetTempPath(), $"emoter-scene-settings-{Guid.NewGuid():N}.json");
        string recentsPath = Path.Combine(Path.GetTempPath(), $"emoter-scene-recents-{Guid.NewGuid():N}.json");
        try
        {
            bool systemLight = true;
            EmoterSettingsStore settings = new(settingsPath);
            EmoterScene scene = new(
                EmojiCatalog.Default,
                new RecentEmojiStore(recentsPath),
                new DummyClipboard(),
                settings,
                isSystemLightTheme: () => systemLight);
            TestTextLayout layout = new();
            using ClayLayoutAdapter adapter = new(layout);
            scene.SetEditorLayout(layout);

            // System theme resolves to Light when OS reports light mode.
            scene.ResetForSummon();
            Assert.Equal(EmoterViewMode.Picker, scene.ViewMode);
            Assert.True(scene.ActiveTheme.IsLight);

            // Summon directly in Settings mode (tray menu entry).
            scene.ResetForSummon(EmoterViewMode.Settings);
            Assert.Equal(EmoterViewMode.Settings, scene.ViewMode);
            Assert.False(scene.HasFocusedTextEditor);

            // Virtualized list renders only VisibleSettingsRows (3) at rest out of 4 total items.
            ElementFrame restFrame = scene.PresentFrame(
                adapter.Arrange(scene.Describe(layout), EmoterScene.WindowWidth, EmoterScene.WindowHeight));
            int restRows = restFrame.Elements.Count(e => e.Id is not null && e.Id.StartsWith("setting-row-", StringComparison.Ordinal));
            Assert.Equal(EmoterScene.VisibleSettingsRows, restRows);
            Assert.Contains(restFrame.Elements, e => e.Id == "footer-settings-toggle");

            // Wheel scroll smoothly interpolates and emits 4 virtualized rows with clip commands.
            Assert.True(scene.HandleInput(new WindowsUiInputEvent(
                WindowsUiInputKind.PointerWheel, restFrame, null, null, 180, 180, 96, 0.2, WheelDelta: -120)));
            Assert.True(scene.HasActiveAnimations);
            scene.AdvanceAnimations(0.016);
            ElementFrame midScrollFrame = scene.PresentFrame(
                adapter.Arrange(scene.Describe(layout), EmoterScene.WindowWidth, EmoterScene.WindowHeight));
            int midRows = midScrollFrame.Elements.Count(e => e.Id is not null && e.Id.StartsWith("setting-row-", StringComparison.Ordinal));
            Assert.Equal(EmoterScene.VisibleSettingsRows + 1, midRows);
            Assert.Contains(midScrollFrame.Commands, c => c is PushClipCommand);
            Assert.Contains(midScrollFrame.Commands, c => c is PopClipCommand);

            // Toggle Keep open and switch Theme to Dark, then back to System (with OS dark).
            Assert.True(scene.ActivateAction(EmoterScene.KeepOpenSettingAction));
            Assert.True(settings.KeepOpen);

            Assert.True(scene.ActivateAction(EmoterScene.ThemeDarkAction));
            Assert.Equal(EmoterThemePreference.Dark, settings.Theme);
            Assert.False(scene.ActiveTheme.IsLight);

            systemLight = false;
            Assert.True(scene.ActivateAction(EmoterScene.ThemeSystemAction));
            Assert.Equal(EmoterThemePreference.System, settings.Theme);
            Assert.False(scene.ActiveTheme.IsLight);

            systemLight = true;
            scene.RefreshTheme();
            Assert.True(scene.ActiveTheme.IsLight);

            // Escape in Settings returns to Picker without emitting Dismiss.
            Assert.True(scene.HandleInput(KeyEvent(WindowsUiKey.Escape)));
            Assert.Equal(EmoterViewMode.Picker, scene.ViewMode);
            Assert.Equal(EmoterCommandKind.None, scene.TakePendingCommand().Kind);
        }
        finally
        {
            if (File.Exists(settingsPath))
            {
                File.Delete(settingsPath);
            }

            if (File.Exists(recentsPath))
            {
                File.Delete(recentsPath);
            }
        }
    }

    [Fact]
    public void Scene_HoverThenArrowKeyThenEnter_InsertsHighlightedSelectionAndIgnoresStationaryPointer()
    {
        TestTextLayout layout = new();
        EmoterScene scene = new(
            EmojiCatalog.Default,
            new RecentEmojiStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json")),
            new DummyClipboard());
        scene.SetEditorLayout(layout);
        scene.ResetForSummon();

        using ClayLayoutAdapter adapter = new(layout);
        ElementFrame frame = scene.PresentFrame(
            adapter.Arrange(scene.Describe(layout), EmoterScene.WindowWidth, EmoterScene.WindowHeight));

        ArrangedElement cell3 = Assert.Single(frame.Elements, e => e.Id == "cell-3");
        int cx = (int)MathF.Round(cell3.Bounds.X + cell3.Bounds.Width * 0.5f);
        int cy = (int)MathF.Round(cell3.Bounds.Y + cell3.Bounds.Height * 0.5f);

        // Hover moves selection box to cell 3.
        Assert.True(scene.HandleInput(PointerEvent(WindowsUiInputKind.PointerMoved, cx, cy, cell3.Path, frame)));
        Assert.Equal(3, scene.SelectedIndex);

        // Arrow right moves selection box to cell 4 and clears hover/tooltip.
        Assert.True(scene.HandleInput(KeyEvent(WindowsUiKey.Right)));
        Assert.Equal(4, scene.SelectedIndex);

        // A stationary synthetic PointerMoved at the old coordinates does not hijack selection back to cell 3.
        Assert.False(scene.HandleInput(PointerEvent(WindowsUiInputKind.PointerMoved, cx, cy, cell3.Path, frame)));
        Assert.Equal(4, scene.SelectedIndex);

        // Enter inserts cell 4 — the exact emoji inside the selection box.
        string expectedGlyph = scene.Matches[4].Entry.Glyph;
        Assert.True(scene.HandleInput(KeyEvent(WindowsUiKey.Enter)));
        EmoterCommand cmd = scene.TakePendingCommand();
        Assert.Equal(EmoterCommandKind.Insert, cmd.Kind);
        Assert.Equal(expectedGlyph, cmd.Glyph);
    }

    [Fact]
    public void Scene_InsertWhileKeepOpen_FollowsInsertedEmojiToMostRecentIndex()
    {
        string recentsPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
        try
        {
            RecentEmojiStore recents = new(recentsPath);
            EmoterScene scene = new(EmojiCatalog.Default, recents, new DummyClipboard());
            scene.SetEditorLayout(new TestTextLayout());
            scene.ResetForSummon();

            // Navigate to index 5 and insert it.
            for (int i = 0; i < 5; i++)
            {
                Assert.True(scene.HandleInput(KeyEvent(WindowsUiKey.Right)));
            }

            Assert.Equal(5, scene.SelectedIndex);
            string insertedGlyph = scene.Matches[5].Entry.Glyph;

            recents.Record(insertedGlyph);
            scene.OnEmojiInsertedWhileOpen(insertedGlyph);

            // Inserted emoji moved to index 0 (most recent), and selection + highlight target follow it to index 0.
            Assert.Equal(0, scene.SelectedIndex);
            Assert.Equal(insertedGlyph, scene.SelectedEntry?.Glyph);
            Assert.Equal(0f, scene.HighlightSpring.TargetX);
            Assert.Equal(0f, scene.HighlightSpring.TargetY);

            // Pressing Enter again inserts the emoji inside the selection box (index 0).
            Assert.True(scene.HandleInput(KeyEvent(WindowsUiKey.Enter)));
            EmoterCommand next = scene.TakePendingCommand();
            Assert.Equal(EmoterCommandKind.Insert, next.Kind);
            Assert.Equal(insertedGlyph, next.Glyph);
        }
        finally
        {
            if (File.Exists(recentsPath))
            {
                File.Delete(recentsPath);
            }
        }
    }

    [Fact]
    public void Scene_ClickEmojiCell_InsertsOnlyOnceOnActivateNotPointerDown()
    {
        TestTextLayout layout = new();
        EmoterScene scene = new(
            EmojiCatalog.Default,
            new RecentEmojiStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json")),
            new DummyClipboard());
        scene.SetEditorLayout(layout);
        scene.ResetForSummon();

        using ClayLayoutAdapter adapter = new(layout);
        ElementFrame frame = scene.PresentFrame(
            adapter.Arrange(scene.Describe(layout), EmoterScene.WindowWidth, EmoterScene.WindowHeight));

        ArrangedElement cell2 = Assert.Single(frame.Elements, e => e.Id == "cell-2");
        int cx = (int)MathF.Round(cell2.Bounds.X + cell2.Bounds.Width * 0.5f);
        int cy = (int)MathF.Round(cell2.Bounds.Y + cell2.Bounds.Height * 0.5f);

        // PointerDown selects the cell without emitting a duplicate Insert command.
        Assert.True(scene.HandleInput(PointerEvent(WindowsUiInputKind.PointerDown, cx, cy, cell2.Path, frame)));
        Assert.Equal(2, scene.SelectedIndex);
        Assert.Equal(EmoterCommandKind.None, scene.TakePendingCommand().Kind);

        // ActivateAction (PointerUp on the same cell) emits Insert exactly once.
        string expectedGlyph = scene.Matches[2].Entry.Glyph;
        Assert.True(scene.ActivateAction(cell2.Options.Interaction?.Action));
        EmoterCommand cmd = scene.TakePendingCommand();
        Assert.Equal(EmoterCommandKind.Insert, cmd.Kind);
        Assert.Equal(expectedGlyph, cmd.Glyph);
    }

    private static WindowsUiInputEvent PointerEvent(
        WindowsUiInputKind kind,
        int x,
        int y,
        string? elementPath,
        ElementFrame? frame,
        WindowsUiPointerButton button = WindowsUiPointerButton.Primary) =>
        new(kind, frame, elementPath, null, x, y, 96, 0.1, Button: button);

    private static WindowsUiInputEvent KeyEvent(WindowsUiKey key, bool control = false, bool shift = false) =>
        new(WindowsUiInputKind.KeyDown, null, null, key, 0, 0, 96, 0.1, Control: control, Shift: shift);

    private static WindowsUiInputEvent CharEvent(char ch) =>
        new(WindowsUiInputKind.Character, null, null, null, 0, 0, 96, 0.1, Character: ch);

    private sealed class DummyClipboard : ITextClipboard
    {
        public string? ReadText() => null;
        public bool TryWriteText(string text) => true;
    }

    private sealed class TestTextLayout : ITextEditorLayout
    {
        private const float CharacterWidth = 8;
        private const float RowHeight = 16;

        public TextSize Measure(string text, TextStyle style) => new(text.Length * CharacterWidth, RowHeight);

        public TextSize Measure(string text, TextStyle style, TextShape shape) =>
            new(Math.Min(text.Length * CharacterWidth, shape.MaxWidth), RowHeight);

        public (int Index, bool Trailing) HitTest(string text, TextStyle style, TextShape shape, float x, float y) =>
            (text.Length, false);

        public int CharacterAt(string text, TextStyle style, TextShape shape, float x, float y) => text.Length;

        public CaretPosition CaretAt(string text, TextStyle style, TextShape shape, int index, bool trailing = false) =>
            new(Math.Clamp(index, 0, text.Length) * CharacterWidth, 0, RowHeight);

        public (int Index, bool Trailing) VerticalCaretIndex(
            string text, TextStyle style, TextShape shape, int index, bool trailing, bool down, float preferredX) =>
            (Math.Clamp(index, 0, text.Length), false);

        public IReadOnlyList<TextRect> RangeRects(string text, TextStyle style, TextShape shape, int start, int length) =>
            [new(start * CharacterWidth, 0, length * CharacterWidth, RowHeight)];

        public float MaxLineHeight(string text, TextStyle style, TextShape shape) => RowHeight;
    }
}
