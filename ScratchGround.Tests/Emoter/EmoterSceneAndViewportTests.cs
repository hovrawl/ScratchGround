using ScratchGround.Emoter.Data;
using ScratchGround.Emoter.Storage;
using ScratchGround.Emoter.Ui;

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
        Assert.Equal(card.Options.Background!.Radius, card.Options.Border!.Radius);

        Assert.True(presented.Commands.Count > arranged.Commands.Count);
        Assert.Equal(presented.Commands.Count, presented.CommandSources.Count);
        int shadowCount = presented.Commands.Count - arranged.Commands.Count;
        Assert.True(shadowCount >= 16);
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
