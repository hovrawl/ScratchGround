using ScratchGround.Designer;
using ScratchGround.Designer.Persistence;
using ScratchGround.Designer.Shell;
using ScratchGround.Kit;

namespace ScratchGround.Tests;

// The Designer in light and dark: following the system until the person picks one, from the button in the top bar.
public sealed class DesignerThemeTests
{
    private sealed class Measurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape) => Measure(text, style);
    }

    [Fact]
    public void ItFollowsTheSystemUntilAThemeIsPicked()
    {
        using var scene = new DesignerScene();
        Present(scene, UiAppearance.Dark);
        Assert.Same(DesignerTheme.Dark, scene.Theme);
        ElementFrame light = Present(scene, UiAppearance.Light);
        Assert.Same(DesignerTheme.Light, scene.Theme);
        Assert.Equal(KitThemes.Light.Window, light.Elements[0].Options.Background?.Color);

        scene.Activate("theme-pick:Dark");
        Present(scene, UiAppearance.Light);
        Assert.Same(DesignerTheme.Dark, scene.Theme);

        scene.Activate("theme-pick:System");
        Present(scene, UiAppearance.Light);
        Assert.Same(DesignerTheme.Light, scene.Theme);
    }

    [Theory]
    [InlineData(1366f, 768f)]
    [InlineData(820f, 1180f)]
    [InlineData(390f, 844f)]
    public void TheButtonOpensAMenuInsideTheWindowAndAPickIsAnnouncedOnce(float width, float height)
    {
        using var scene = new DesignerScene();
        List<KitThemePreference> saved = [];
        scene.ThemePreferenceChanged += saved.Add;

        Click(scene, "btn-theme", width, height);
        Assert.True(scene.IsThemeMenuOpen);
        ElementFrame frame = Present(scene, UiAppearance.Light, width, height);
        DrawRect card = Element(frame, KitPopups.CardId).Bounds;
        Assert.True(card.X >= 0 && card.Right <= width && card.Bottom <= height);

        Click(scene, "theme-Dark", width, height);
        Assert.False(scene.IsThemeMenuOpen);
        Assert.Equal(KitThemePreference.Dark, scene.ThemePreference);

        Click(scene, "btn-theme", width, height);
        Click(scene, "theme-Dark", width, height);
        Assert.Equal([KitThemePreference.Dark], saved);
    }

    [Fact]
    public void ASecondPressOrAPressElsewhereClosesTheMenuAndDoesNothingElse()
    {
        using var scene = new DesignerScene();
        Click(scene, "btn-theme");
        Click(scene, "btn-theme");
        Assert.False(scene.IsThemeMenuOpen);

        Click(scene, "btn-theme");
        ElementFrame frame = Present(scene, UiAppearance.Light);
        ArrangedElement tab = frame.Elements.First(e => e.Id == "preview-viewport");
        string? selected = scene.SelectedNodePath;
        Assert.True(scene.HandleInput(Pointer(UiInputKind.PointerDown, frame, tab)));
        Assert.False(scene.IsThemeMenuOpen);
        Assert.Equal(selected, scene.SelectedNodePath);
    }

    [Fact]
    public void FieldsChangeWithTheThemeAndTheScenesOwnColoursDoNot()
    {
        using var scene = new DesignerScene();
        DrawColor artboard = scene.Document.Artboard.BackgroundColor.ToDrawColor();
        foreach (UiAppearance look in new[] { UiAppearance.Light, UiAppearance.Dark, UiAppearance.Light })
        {
            ElementFrame frame = Present(scene, look);
            ArrangedElement[] fields = frame.Elements.Where(e => e.Options.EditableText is not null).ToArray();
            Assert.NotEmpty(fields);
            Assert.All(fields, field =>
            {
                Assert.Equal(scene.Theme.Kit.Foreground, field.Options.EditableText!.Appearance.TextColor);
                Assert.Equal(scene.Theme.Kit.Input, field.Options.EditableText!.Appearance.BackgroundColor);
            });
            Assert.Contains(frame.Commands, c => c is RoundedRectangleCommand r && r.Color == artboard);
        }
    }

    [Fact]
    public void TheDesktopKeepsTheChoiceInASettingsFile()
    {
        string folder = Path.Combine(Path.GetTempPath(), "sg-designer-settings-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(folder, "settings.json");
            Assert.Equal(KitThemePreference.System, DesignerSettings.OpenStore(path).Load().Theme);
            DesignerSettings.OpenStore(path).Save(new DesignerSettings { Theme = KitThemePreference.Dark });
            Assert.Equal(KitThemePreference.Dark, DesignerSettings.OpenStore(path).Load().Theme);
            Assert.Contains("\"Dark\"", File.ReadAllText(path), StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    // A press, its release and the activation the host sends for them.
    private static void Click(DesignerScene scene, string id, float width = 1366, float height = 768)
    {
        ElementFrame frame = Present(scene, UiAppearance.Light, width, height);
        ArrangedElement element = Element(frame, id);
        scene.HandleInput(Pointer(UiInputKind.PointerDown, frame, element));
        scene.HandleInput(Pointer(UiInputKind.PointerUp, frame, element));
        scene.Activate(element.Options.Interaction!.Value.Action);
    }

    private static UiInputEvent Pointer(UiInputKind kind, ElementFrame frame, ArrangedElement element) =>
        new(kind, frame, element.Path, null, element.Bounds.X + element.Bounds.Width / 2,
            element.Bounds.Y + element.Bounds.Height / 2, 1, Button: UiPointerButton.Primary, PointerKind: UiPointerKind.Mouse);

    private static ArrangedElement Element(ElementFrame frame, string id) => Assert.Single(frame.Elements, e => e.Id == id);

    private static ElementFrame Present(DesignerScene scene, UiAppearance look, float width = 1366, float height = 768)
    {
        var measurer = new Measurer();
        using var layout = new UiLayout(measurer, DesignerScene.AspectRenderer);
        var ui = new UiBuilder { Viewport = new UiViewport(width, height), Appearance = look };
        scene.Describe(ui, true, measurer);
        return scene.PresentFrame(layout.Arrange(ui.Complete(), width, height));
    }
}
