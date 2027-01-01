using ScratchGround;
using ScratchGround.Kit;

namespace ScratchGround.Tests.Kit;

public class KitPaletteTests
{
    private static readonly KitTheme Theme = KitThemes.Light;

    private static readonly KitPaletteItem[] Commands =
    [
        new("Open File", "file.open") { Keys = "Ctrl+O" },
        new("Save File", "file.save") { Keys = "Ctrl+S" },
        new("Toggle Sidebar", "view.sidebar"),
        new("Format Document", "edit.format"),
    ];

    private static KitPalette Make()
    {
        KitPalette palette = null!;
        palette = new KitPalette(
            new KitPaletteMode(">", "Type a command", query => KitPalette.Filter(Commands, query, palette.Recent)),
            new KitPaletteMode(":", "Go to line", query => [new KitPaletteItem("Go to line " + query, "line:" + query)]),
            new KitPaletteMode("", "Type a file name", query => KitPalette.Filter(
                [new("Program.cs", "p") { Detail = "src" }, new("Readme.md", "r")], query)))
        {
            Layout = new KitOverlayTestsLayout(),
        };
        return palette;
    }

    private static UiInputEvent Key(UiKey key) => new(UiInputKind.KeyDown, null, null, key, 0, 0, 0);

    private static UiInputEvent Typed(string text) => new(UiInputKind.Text, null, null, null, 0, 0, 0, Text: text);

    private static ElementFrame Arrange(KitPalette palette)
    {
        using var layout = new UiLayout(new ApproximateTextMeasurer(), new KitAspectRenderer());
        var ui = new UiBuilder { Viewport = new UiViewport(800, 600) };
        using (ui.OpenElement("root", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column) { Width = ElementSize.Grow, Height = ElementSize.Grow },
               }))
        {
            KitButtons.Describe(ui, "behind", new KitButton("behind") { Label = "Behind" }, Theme);
            palette.Describe(ui, Theme);
        }

        return layout.Arrange(ui, 800, 600);
    }

    private static UiInputEvent At(ElementFrame frame, string id, UiInputKind kind)
    {
        ArrangedElement element = frame.Elements.First(e => e.Id == id);
        return new UiInputEvent(kind, frame, element.Path, null, element.Bounds.X + 1, element.Bounds.Y + 1, 0);
    }

    [Fact]
    public void TheScoreNeedsEveryCharacterInOrderAndPrefersWordStarts()
    {
        Assert.True(KitPalette.Score("Toggle Sidebar", "tsb") > 0);
        Assert.Equal(-1, KitPalette.Score("Toggle Sidebar", "bts"));
        Assert.True(KitPalette.Score("Save File", "sf") > KitPalette.Score("Unsafe", "sf"));
        Assert.True(KitPalette.Score("Format", "for") > KitPalette.Score("Platform", "for"));
        Assert.Equal("Format Document", KitPalette.Filter(Commands, "fmt")[0].Text);
        Assert.Equal(Commands.Length, KitPalette.Filter(Commands, "").Count);
    }

    [Fact]
    public void ThePrefixPicksTheModeAndTypingFiltersTheRows()
    {
        KitPalette palette = Make();
        palette.Open(">", Theme.Type.Body);
        Assert.Equal(">", palette.Mode.Prefix);
        Assert.Equal(4, palette.Rows.Count);
        Assert.Equal(0, palette.Selected);

        Assert.True(palette.Update(Typed("save")));
        Assert.Equal(">save", palette.Query);
        Assert.Single(palette.Rows);
        Assert.Equal("file.save", palette.Rows[0].Id);

        palette.Update(Key(UiKey.Backspace));
        palette.Update(Key(UiKey.Backspace));
        palette.Update(Key(UiKey.Backspace));
        palette.Update(Key(UiKey.Backspace));
        palette.Update(Key(UiKey.Backspace));
        Assert.Equal("", palette.Query);
        Assert.Equal("", palette.Mode.Prefix);
        Assert.Equal("Program.cs", palette.Rows[0].Text);

        palette.Update(Typed(":42"));
        Assert.Equal("line:42", palette.Rows[0].Id);
    }

    [Fact]
    public void ArrowsMoveEnterChoosesAndTheChoiceBecomesRecent()
    {
        KitPalette palette = Make();
        palette.Open(">", Theme.Type.Body);
        palette.Update(Key(UiKey.Down));
        palette.Update(Key(UiKey.Down));
        Assert.Equal(2, palette.Selected);
        palette.Update(Key(UiKey.Up));
        Assert.Equal(1, palette.Selected);

        Assert.True(palette.Update(Key(UiKey.Enter)));
        Assert.False(palette.IsOpen);
        Assert.Equal("file.save", palette.Chosen!.Value.Item.Id);
        Assert.Equal(">", palette.Chosen!.Value.Mode.Prefix);
        Assert.Equal(["file.save"], palette.Recent);

        palette.Open(">", Theme.Type.Body);
        Assert.Equal("file.save", palette.Rows[0].Id);
        Assert.True(palette.Update(Key(UiKey.Escape)));
        Assert.False(palette.IsOpen);
        Assert.Null(palette.Chosen);
        Assert.False(palette.Update(Key(UiKey.Enter)));
    }

    [Fact]
    public void HeadingsAreSkippedAndNeverChosen()
    {
        var palette = new KitPalette(new KitPaletteMode("", "Pick", _ =>
        [
            new("Recent", "h1") { Heading = true },
            new("One", "one"),
            new("Others", "h2") { Heading = true },
            new("Two", "two"),
        ]))
        { Layout = new KitOverlayTestsLayout() };
        palette.Open("", Theme.Type.Body);
        Assert.Equal(1, palette.Selected);
        palette.Update(Key(UiKey.Down));
        Assert.Equal(3, palette.Selected);
        palette.Update(Key(UiKey.Down));
        Assert.Equal(3, palette.Selected);
        palette.Update(Key(UiKey.PageUp));
        Assert.Equal(1, palette.Selected);
    }

    [Fact]
    public void APressOnARowChoosesItAndAPressOutsideCloses()
    {
        KitPalette palette = Make();
        palette.Open(">", Theme.Type.Body);
        ElementFrame frame = Arrange(palette);
        ArrangedElement card = frame.Elements.First(e => e.Id == KitPalette.CardId);
        Assert.Equal(620, card.Bounds.Width);
        Assert.Equal(400 - 310, card.Bounds.X);

        Assert.True(palette.Update(At(frame, "row-2", UiInputKind.PointerDown)));
        Assert.Equal("view.sidebar", palette.Chosen!.Value.Item.Id);

        palette.Open(">", Theme.Type.Body);
        frame = Arrange(palette);
        Assert.True(palette.Update(At(frame, "field-kit-palette-query", UiInputKind.PointerDown)));
        Assert.True(palette.IsOpen);
        Assert.True(palette.Update(At(frame, "behind", UiInputKind.PointerDown)));
        Assert.False(palette.IsOpen);
        Assert.Null(palette.Chosen);
    }

    [Fact]
    public void LongListsScrollWithTouchDragAndWheelWithoutOverflowingViewport()
    {
        KitPaletteItem[] many = Enumerable.Range(0, 30)
            .Select(i => new KitPaletteItem($"Command {i:00}", $"cmd.{i}") { Detail = $"Detail for {i}" })
            .ToArray();
        var palette = new KitPalette(new KitPaletteMode("", "Search commands", q => KitPalette.Filter(many, q)))
        {
            Layout = new KitOverlayTestsLayout(),
        };
        palette.Open("", Theme.Type.Body);

        var pointer = new KitPointer();
        pointer.Update(new UiInputEvent(UiInputKind.PointerMoved, null, null, null, 10, 10, 0, PointerKind: UiPointerKind.Touch));

        using var layout = new UiLayout(new ApproximateTextMeasurer(), new KitAspectRenderer());
        var ui = new UiBuilder { Viewport = new UiViewport(390, 844) { BottomInset = 280 } };
        using (ui.OpenElement("root", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column) { Width = ElementSize.Grow, Height = ElementSize.Grow },
               }))
        {
            palette.Describe(ui, Theme, pointer);
        }

        ElementFrame frame = layout.Arrange(ui, 390, 844);
        Assert.Empty(frame.FindOverflow());
        ArrangedElement card = Assert.Single(frame.Elements, e => e.Id == KitPalette.CardId);
        Assert.True(card.Bounds.Bottom <= 844 - 280);

        ArrangedElement row1 = frame.Elements.First(e => e.Id == "row-1");
        float rx = row1.Bounds.X + 20f;
        float ry = row1.Bounds.Y + 10f;

        // Touch drag scrolls instead of choosing immediately
        Assert.True(palette.Update(new UiInputEvent(UiInputKind.PointerDown, frame, row1.Path, null, rx, ry, 1.0, PointerKind: UiPointerKind.Touch)));
        Assert.True(palette.IsOpen);
        Assert.Null(palette.Chosen);
        Assert.True(palette.Update(new UiInputEvent(UiInputKind.PointerMoved, frame, row1.Path, null, rx, ry - 120f, 1.05, PointerKind: UiPointerKind.Touch)));
        Assert.True(palette.Update(new UiInputEvent(UiInputKind.PointerUp, frame, row1.Path, null, rx, ry - 120f, 1.1, PointerKind: UiPointerKind.Touch)));
        Assert.True(palette.IsOpen);
        Assert.Null(palette.Chosen);
        Assert.True(palette.ScrollOffset > 80f);

        // Clean touch tap selects the row
        Assert.True(palette.Update(new UiInputEvent(UiInputKind.PointerDown, frame, row1.Path, null, rx, ry, 2.0, PointerKind: UiPointerKind.Touch)));
        Assert.True(palette.Update(new UiInputEvent(UiInputKind.PointerUp, frame, row1.Path, null, rx, ry, 2.05, PointerKind: UiPointerKind.Touch)));
        Assert.False(palette.IsOpen);
        Assert.Equal("cmd.1", palette.Chosen!.Value.Item.Id);
    }
}

internal sealed class KitOverlayTestsLayout : ITextEditorLayout
{
    public TextSize Measure(string text, TextStyle style) => new(text.Length * 8, 16);

    public TextSize Measure(string text, TextStyle style, TextShape shape) => new(text.Length * 8, 16);

    public (int Index, bool Trailing) HitTest(string text, TextStyle style, TextShape shape, float x, float y) =>
        (text.Length, false);

    public int CharacterAt(string text, TextStyle style, TextShape shape, float x, float y) => text.Length;

    public CaretPosition CaretAt(string text, TextStyle style, TextShape shape, int index, bool trailing = false) =>
        new(index * 8, 0, 16);

    public (int Index, bool Trailing) VerticalCaretIndex(
        string text, TextStyle style, TextShape shape, int index, bool trailing, bool down, float preferredX) =>
        (index, false);

    public IReadOnlyList<TextRect> RangeRects(string text, TextStyle style, TextShape shape, int start, int length) =>
        [new(start * 8, 0, length * 8, 16)];

    public float MaxLineHeight(string text, TextStyle style, TextShape shape) => 16;
}
