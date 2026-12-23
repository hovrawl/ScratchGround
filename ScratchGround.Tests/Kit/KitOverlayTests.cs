using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ScratchGround;
using ScratchGround.Kit;

namespace ScratchGround.Tests.Kit;

public class KitOverlayTests
{
    private static readonly KitTheme Theme = KitThemes.Light;

    private static ElementFrame Arrange(Action<UiBuilder> describe, float width = 400, float height = 300)
    {
        using var layout = new UiLayout(new ApproximateTextMeasurer(), new KitAspectRenderer());
        var ui = new UiBuilder { Viewport = new UiViewport(width, height) };
        using (ui.OpenElement("root", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column, Gap: 4) { Width = ElementSize.Grow, Height = ElementSize.Grow },
               }))
        {
            describe(ui);
        }

        return layout.Arrange(ui, width, height);
    }

    private static UiInputEvent At(ElementFrame frame, string id, UiInputKind kind, double time = 0,
        UiPointerKind pointer = UiPointerKind.Mouse)
    {
        ArrangedElement element = frame.Elements.First(e => e.Id == id);
        return new UiInputEvent(kind, frame, element.Path, null, element.Bounds.X + 1, element.Bounds.Y + 1, time,
            PointerKind: pointer);
    }

    private static UiInputEvent Key(UiKey key, ElementFrame? frame = null) =>
        new(UiInputKind.KeyDown, frame, null, key, 0, 0, 0);

    private static UiInputEvent Typed(string text) => new(UiInputKind.Text, null, null, null, 0, 0, 0, Text: text);

    private static ArrangedElement? Find(ElementFrame frame, string id) => frame.Elements.FirstOrDefault(e => e.Id == id);

    private static void Button(UiBuilder ui, string action) =>
        KitButtons.Describe(ui, action, new KitButton(action) { Label = action }, Theme);

    [Fact]
    public void ATooltipShowsAfterTheDelayAndGoesOnAPress()
    {
        ElementFrame frame = Arrange(ui => Button(ui, "save"));
        var tips = new KitTooltips();

        Assert.False(tips.Update(At(frame, "save", UiInputKind.PointerMoved, 1.0)));
        Assert.True(tips.IsWaiting);
        Assert.False(tips.Advance(1.0 + KitTooltips.DelaySeconds / 2));
        Assert.True(tips.Advance(1.0 + KitTooltips.DelaySeconds));
        Assert.Equal("save", tips.VisibleAction);

        ElementFrame shown = Arrange(ui =>
        {
            Button(ui, "save");
            tips.Describe(ui, Theme, action => action == "save" ? "Save the file" : null);
        });
        ArrangedElement tip = Find(shown, "kit-tooltip")!;
        ArrangedElement button = Find(shown, "save")!;
        Assert.True(tip.Bounds.Y >= button.Bounds.Bottom);
        Assert.True(tip.Bounds.X >= 0);

        Assert.True(tips.Update(At(frame, "save", UiInputKind.PointerDown, 2.0)));
        Assert.Null(tips.VisibleAction);
        Assert.False(tips.IsWaiting);
    }

    [Fact]
    public void ATooltipNearTheBottomOpensAboveAndAFingerShowsNone()
    {
        ElementFrame frame = Arrange(ui =>
        {
            using (ui.OpenElement("fill", new ElementOptions { Layout = new ElementLayout { Height = ElementSize.Grow } }))
            {
            }

            Button(ui, "save");
        });
        var tips = new KitTooltips();
        tips.Update(At(frame, "save", UiInputKind.PointerMoved, 0));
        tips.Advance(1);
        ElementFrame shown = Arrange(ui =>
        {
            using (ui.OpenElement("fill", new ElementOptions { Layout = new ElementLayout { Height = ElementSize.Grow } }))
            {
            }

            Button(ui, "save");
            tips.Describe(ui, Theme, _ => "Save");
        });
        Assert.True(Find(shown, "kit-tooltip")!.Bounds.Bottom <= Find(shown, "save")!.Bounds.Y);

        var touch = new KitTooltips();
        touch.Update(At(frame, "save", UiInputKind.PointerMoved, 0, UiPointerKind.Touch));
        Assert.False(touch.Advance(5));
    }

    [Fact]
    public void APopupClosesOnAnOutsidePressEscapeAndFocusLossButNotAPressInside()
    {
        var popups = new KitPopups();
        ElementFrame frame = Arrange(ui => { Button(ui, "menu"); Button(ui, "other"); });
        popups.Open("file", At(frame, "menu", UiInputKind.PointerDown));
        Assert.True(popups.IsOpen("file"));

        var items = new[] { new KitMenuItem("Open", "open"), new KitMenuItem("Delete", "delete") { Danger = true } };
        ElementFrame open = Arrange(ui =>
        {
            Button(ui, "menu");
            Button(ui, "other");
            popups.DescribeMenu(ui, Theme, items);
        });
        ArrangedElement card = Find(open, KitPopups.CardId)!;
        Assert.True(card.Bounds.Y >= Find(open, "menu")!.Bounds.Bottom);

        Assert.False(popups.Update(At(open, "item-0", UiInputKind.PointerDown)));
        Assert.True(popups.IsOpen("file"));
        Assert.True(popups.Update(At(open, "other", UiInputKind.PointerDown)));
        Assert.Null(popups.OpenId);

        popups.Open("file", At(frame, "menu", UiInputKind.PointerDown));
        Assert.True(popups.Update(Key(UiKey.Escape)));
        popups.Open("file", At(frame, "menu", UiInputKind.PointerDown));
        Assert.True(popups.Update(new UiInputEvent(UiInputKind.FocusLost, null, null, null, 0, 0, 0)));

        popups.Open("file", At(frame, "menu", UiInputKind.PointerDown));
        // A press on the control that opened it closes it and goes no further, so the control toggles the popup.
        Assert.True(popups.Update(At(open, "menu", UiInputKind.PointerDown)));
        Assert.Null(popups.OpenId);
        popups.Toggle("file", At(open, "menu", UiInputKind.PointerDown));
        Assert.True(popups.IsOpen("file"));
        popups.Toggle("file", At(open, "menu", UiInputKind.PointerDown));
        Assert.Null(popups.OpenId);
    }

    [Fact]
    public void APopupStaysInsideTheWindow()
    {
        var popups = new KitPopups();
        popups.Open("menu", new DrawRect(370, 270, 20, 20));
        ElementFrame frame = Arrange(ui => popups.DescribeMenu(ui, Theme, [new KitMenuItem("One", "one")], width: 200));
        ArrangedElement card = Find(frame, KitPopups.CardId)!;
        Assert.True(card.Bounds.Right <= 400);
        Assert.True(card.Bounds.Bottom <= 270);
    }

    [Fact]
    public void FieldsFocusTypeAndCommit()
    {
        var fields = new KitFields { Layout = new FixedTextLayout() };
        fields.Add("name", "Ada", Theme.Type.Body, theme: Theme);
        fields.Add("notes", "", Theme.Type.Body, multiLine: true, theme: Theme);
        ElementFrame frame = Arrange(ui =>
        {
            fields.Describe(ui, "name", Theme);
            fields.Describe(ui, "notes", Theme);
            Button(ui, "other");
        });

        Assert.True(fields.Update(At(frame, "field-name", UiInputKind.PointerDown)));
        Assert.Equal("name", fields.FocusedId);
        fields.Update(new UiInputEvent(UiInputKind.PointerUp, frame, null, null, 0, 0, 0));
        Assert.True(fields.Update(Key(UiKey.End)));
        Assert.True(fields.Update(Typed("!")));
        Assert.Equal("name", fields.Committed);
        Assert.Equal("Ada!", fields.Text("name"));

        Assert.False(fields.Update(Key(UiKey.Tab)));
        Assert.True(fields.Update(Key(UiKey.Enter)));
        Assert.Equal("name", fields.Committed);
        Assert.Null(fields.FocusedId);
        Assert.True(fields.Update(Typed("\r")));
        Assert.Equal("Ada!", fields.Text("name"));

        fields.Update(At(frame, "field-notes", UiInputKind.PointerDown));
        fields.Update(Typed("a"));
        Assert.True(fields.Update(Key(UiKey.Enter)));
        Assert.True(fields.Update(Typed("\r")));
        fields.Update(Typed("b"));
        Assert.Equal("a\nb", fields.Text("notes"));
        Assert.Equal("notes", fields.FocusedId);

        Assert.False(fields.Update(At(frame, "other", UiInputKind.PointerDown)));
        Assert.Null(fields.FocusedId);
    }

    [Fact]
    public void AFocusedFieldDrawsTheThemesFocusBorder()
    {
        var fields = new KitFields { Layout = new FixedTextLayout() };
        fields.Add("name", "Ada", Theme.Type.Body, theme: Theme);
        fields.Focus("name");
        ElementFrame frame = Arrange(ui => fields.Describe(ui, "name", Theme, touch: true));
        ArrangedElement field = Find(frame, "field-name")!;
        Assert.Equal(Theme.Focus, field.Options.Border!.Value.Color);
        Assert.Equal(Theme.TouchControlHeight, field.Bounds.Height);
        Assert.Equal(3, field.Options.EditableText!.SelectionLength);
    }

    [Fact]
    public void AThumbShowsOverTheListAndDragsIt()
    {
        var area = new ScrollArea(ElementAddress.Root("root").Child("list"));
        var bar = new KitScrollbar(area, "list");
        ElementFrame? last = null;
        ElementFrame Frame() => Arrange(ui =>
        {
            using (ui.OpenElement("list", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Column) { Width = ElementSize.Grow, Height = ElementSize.Fixed(200) },
                       Clip = area.Clip(horizontal: false),
                   }))
            {
                using (ui.OpenElement("tall", new ElementOptions { Layout = new ElementLayout { Height = ElementSize.Fixed(1000) } }))
                {
                }
            }

            bar.Describe(ui, Theme, last);
        });

        last = Frame();
        area.Measure(last);
        last = Frame();
        area.Measure(last);
        ArrangedElement thumb = Find(last, bar.ElementId)!;
        Assert.Equal(KitScrollbar.Width, thumb.Bounds.Width);
        Assert.True(thumb.Bounds.Right <= 400);

        Assert.True(bar.Update(At(last, bar.ElementId, UiInputKind.PointerMoved)));
        Assert.True(bar.IsActive);
        Assert.True(bar.Update(At(last, bar.ElementId, UiInputKind.PointerDown)));
        Assert.True(bar.Update(new UiInputEvent(UiInputKind.PointerMoved, last, null, null, thumb.Bounds.X, thumb.Bounds.Y + 60, 0)));
        Assert.True(area.Offset > 0);
        Assert.True(bar.Update(new UiInputEvent(UiInputKind.PointerUp, last, null, null, 0, 0, 0)));
        Assert.False(area.IsDraggingThumb);
    }

    [Fact]
    public void SettingsRoundTripUpgradeAndSetABadFileAside()
    {
        string folder = Path.Combine(Path.GetTempPath(), "kit-settings-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(folder, "settings.json");
            var store = new KitSettingsStore<TestSettings>(path, TestSettingsContext.Default.TestSettings,
                () => new TestSettings(), version: 2,
                upgrade: (node, from) =>
                {
                    if (from < 2 && node is JsonObject old && old["size"] is JsonNode size)
                    {
                        old.Remove("size");
                        old["Size"] = size.GetValue<int>() * 2;
                    }

                    return node;
                });

            Assert.Equal("light", store.Load().Theme);
            store.Save(new TestSettings { Theme = "mocha", Size = 3 });
            Assert.False(File.Exists(path + ".tmp"));
            TestSettings loaded = store.Load();
            Assert.Equal("mocha", loaded.Theme);
            Assert.Equal(3, loaded.Size);
            Assert.Contains("\"version\": 2", File.ReadAllText(path));

            File.WriteAllText(path, """{ "version": 1, "settings": { "Theme": "dark", "size": 5, } }""");
            Assert.Equal(10, store.Load().Size);

            File.WriteAllText(path, "not json");
            Assert.Equal("light", store.Load().Theme);
            Assert.True(File.Exists(path + ".bad"));
            Assert.False(File.Exists(path));

            File.WriteAllText(path, """{ "version": 9, "settings": {} }""");
            Assert.Equal("light", store.Load().Theme);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public void TheDefaultSettingsPathIsAFolderForTheApp()
    {
        string path = KitSettingsStore<TestSettings>.DefaultPath("Kit.Tests");
        Assert.EndsWith(Path.Combine("Kit.Tests", "settings.json"), path);
        Assert.Throws<ArgumentException>(() => KitSettingsStore<TestSettings>.DefaultPath(".."));
        Assert.Throws<ArgumentException>(() => KitSettingsStore<TestSettings>.DefaultPath("a/b"));
    }

    public sealed class TestSettings
    {
        public string Theme { get; set; } = "light";

        public int Size { get; set; } = 1;
    }

    private sealed class FixedTextLayout : ITextEditorLayout
    {
        private const float CharacterWidth = 8;
        private const float RowHeight = 16;

        public TextSize Measure(string text, TextStyle style) => new(text.Length * CharacterWidth, RowHeight);

        public TextSize Measure(string text, TextStyle style, TextShape shape) =>
            new(text.Split('\n').Max(line => line.Length) * CharacterWidth, text.Split('\n').Length * RowHeight);

        public (int Index, bool Trailing) HitTest(string text, TextStyle style, TextShape shape, float x, float y) =>
            (text.Length, false);

        public int CharacterAt(string text, TextStyle style, TextShape shape, float x, float y) => text.Length;

        public CaretPosition CaretAt(string text, TextStyle style, TextShape shape, int index, bool trailing = false) =>
            new(index * CharacterWidth, 0, RowHeight);

        public (int Index, bool Trailing) VerticalCaretIndex(
            string text, TextStyle style, TextShape shape, int index, bool trailing, bool down, float preferredX) =>
            (index, false);

        public IReadOnlyList<TextRect> RangeRects(string text, TextStyle style, TextShape shape, int start, int length) =>
            [new(start * CharacterWidth, 0, length * CharacterWidth, RowHeight)];

        public float MaxLineHeight(string text, TextStyle style, TextShape shape) => RowHeight;
    }
}

[JsonSerializable(typeof(KitOverlayTests.TestSettings))]
internal sealed partial class TestSettingsContext : JsonSerializerContext;
