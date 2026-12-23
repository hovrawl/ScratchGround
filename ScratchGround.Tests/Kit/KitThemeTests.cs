using ScratchGround;
using ScratchGround.Kit;

namespace ScratchGround.Tests.Kit;

public class KitThemeTests
{
    public static TheoryData<string> ThemeNames()
    {
        var names = new TheoryData<string>();
        foreach (KitTheme theme in KitThemes.BuiltIn)
        {
            names.Add(theme.Name);
        }

        return names;
    }

    private static KitTheme Named(string name) => KitThemes.Find(name) ?? throw new InvalidOperationException(name);

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void TextMeetsItsContrastTargetOnEverySurface(string name)
    {
        KitTheme theme = Named(name);
        foreach ((string surface, DrawColor color) in Surfaces(theme))
        {
            AssertContrast(theme.Foreground, color, 4.5f, $"{name}: Foreground on {surface}");
        }

        foreach ((string surface, DrawColor color) in Surfaces(theme).Where(s => s.Name is not ("CardSelected" or "Button")))
        {
            AssertContrast(theme.Muted, color, 4.5f, $"{name}: Muted on {surface}");
        }

        AssertContrast(theme.OnAccent, theme.Accent, 4.5f, $"{name}: OnAccent on Accent");
        AssertContrast(theme.OnDanger, theme.Danger, 4.5f, $"{name}: OnDanger on Danger");
    }

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void ControlEdgesAndFocusMeetThreeToOne(string name)
    {
        KitTheme theme = Named(name);
        foreach ((string surface, DrawColor color) in Surfaces(theme).Where(s => s.Name is "Window" or "Panel" or "Card" or "Input"))
        {
            AssertContrast(theme.ControlBorder, color, 3f, $"{name}: ControlBorder on {surface}");
            AssertContrast(theme.Focus, color, 3f, $"{name}: Focus on {surface}");
            AssertContrast(theme.Progress, color, 3f, $"{name}: Progress on {surface}");
        }
    }

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void StatusColoursMeetThreeToOneOnCards(string name)
    {
        // Catppuccin Latte's green and yellow are below 3:1 on its own surfaces; the Kit keeps Catppuccin's palette.
        if (name == KitThemes.LatteName)
        {
            return;
        }

        KitTheme theme = Named(name);
        AssertContrast(theme.Success, theme.Card, 3f, $"{name}: Success on Card");
        AssertContrast(theme.Warning, theme.Card, 3f, $"{name}: Warning on Card");
    }

    [Fact]
    public void LightIsTheDefaultAndOnlyDarkThemesAreMarkedDark()
    {
        Assert.Equal(KitThemes.LightName, KitThemes.BuiltIn[0].Name);
        Assert.False(KitThemes.Light.IsDark);
        Assert.False(KitThemes.Latte.IsDark);
        Assert.All([KitThemes.Dark, KitThemes.Frappe, KitThemes.Macchiato, KitThemes.Mocha], theme => Assert.True(theme.IsDark));
        foreach (KitTheme theme in KitThemes.BuiltIn)
        {
            Assert.Equal(theme.IsDark, KitColors.Luminance(theme.Window) < KitColors.Luminance(theme.Foreground));
        }
    }

    [Fact]
    public void ResolveFollowsThePreferenceAndTheSystem()
    {
        Assert.Same(KitThemes.Light, KitThemes.Resolve(KitThemePreference.System, default));
        Assert.Same(KitThemes.Light, KitThemes.Resolve(KitThemePreference.System, UiAppearance.Light));
        Assert.Same(KitThemes.Dark, KitThemes.Resolve(KitThemePreference.System, UiAppearance.Dark));
        Assert.Same(KitThemes.Light, KitThemes.Resolve(KitThemePreference.Light, UiAppearance.Dark));
        Assert.Same(KitThemes.Dark, KitThemes.Resolve(KitThemePreference.Dark, UiAppearance.Light));
        Assert.Same(KitThemes.Mocha, KitThemes.Resolve(KitThemePreference.System, UiAppearance.Dark, KitThemes.Latte, KitThemes.Mocha));
        Assert.Same(KitThemes.Latte, KitThemes.Resolve(KitThemePreference.System, default, KitThemes.Latte, KitThemes.Mocha));
    }

    [Fact]
    public void FindIgnoresCaseAndReturnsNullForUnknownNames()
    {
        Assert.Same(KitThemes.Frappe, KitThemes.Find("catppuccin frappé"));
        Assert.Null(KitThemes.Find("Solarized"));
        Assert.Null(KitThemes.Find(" "));
    }

    [Fact]
    public void SlotsReadAndWriteEveryColourByAUniqueName()
    {
        Assert.Equal(27, KitTheme.Slots.Count);
        Assert.Equal(KitTheme.Slots.Count, KitTheme.Slots.Select(slot => slot.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        var marker = new DrawColor(0.1f, 0.2f, 0.3f, 0.4f);
        foreach (KitThemeSlot slot in KitTheme.Slots)
        {
            KitTheme changed = slot.Write(KitThemes.Light, marker);
            Assert.Equal(marker, slot.Read(changed));
            Assert.NotEqual(marker, slot.Read(KitThemes.Light));
            Assert.All(KitTheme.Slots.Where(other => other.Name != slot.Name),
                other => Assert.Equal(other.Read(KitThemes.Light), other.Read(changed)));
        }
    }

    [Fact]
    public void EditorAppearanceTakesItsColoursFromTheTheme()
    {
        KitTheme theme = KitThemes.Dark;
        TextEditorAppearance look = theme.EditorAppearance();
        Assert.Equal(theme.Foreground, look.TextColor);
        Assert.Equal(theme.Input, look.BackgroundColor);
        Assert.Equal(theme.ControlBorder, look.BorderColor);
        Assert.Equal(theme.Focus, look.FocusBorderColor);
        Assert.Equal(theme.Selection, look.SelectionColor);
        Assert.Equal(theme.ScrollThumb, look.ScrollbarColor);
        Assert.Equal(theme.ControlRadius, look.CornerRadius);
        Assert.Equal(3, theme.EditorAppearance(3).CornerRadius);
    }

    [Fact]
    public void TypeScalesKeepTouchFieldsAt16AndChangeFamilyEverywhere()
    {
        KitTypeScale compact = KitTypeScale.Compact();
        Assert.True(compact.Body.Size < KitTypeScale.Comfortable().Body.Size);
        Assert.Equal(KitTypeScale.TouchFieldSize, compact.ForTouch().Field.Size);
        KitTypeScale comfortable = KitTypeScale.Comfortable();
        Assert.Same(comfortable, comfortable.ForTouch());

        KitTypeScale mono = comfortable.WithFamily("Cascadia Code");
        Assert.All([mono.Title, mono.Heading, mono.Section, mono.Body, mono.BodyStrong, mono.Caption, mono.Button, mono.Field],
            style => Assert.Equal("Cascadia Code", style.Family));
        Assert.Equal(comfortable.Title.Size, mono.Title.Size);
        Assert.Equal(comfortable.Title.Weight, mono.Title.Weight);
    }

    [Fact]
    public void ColoursReadAndWriteAsHexAndContrastRunsFromOneToTwentyOne()
    {
        Assert.Equal(new DrawColor(1, 0, 0), KitColors.Parse("#ff0000"));
        Assert.Equal(new DrawColor(0, 0, 1, 128 / 255f), KitColors.Parse("#0000ff80"));
        Assert.Null(KitColors.Parse("ff0000"));
        Assert.Null(KitColors.Parse("#ggg000"));
        Assert.Equal("#1e66f5", KitColors.ToHex(KitColors.FromRgb(0x1e66f5)));
        Assert.Equal("#1e66f580", KitColors.ToHex(KitColors.FromRgb(0x1e66f5).WithAlpha(128 / 255f)));
        Assert.Equal(21f, KitColors.Contrast(new DrawColor(0, 0, 0), new DrawColor(1, 1, 1)), 2);
        Assert.Equal(1f, KitColors.Contrast(new DrawColor(0.4f, 0.4f, 0.4f), new DrawColor(0.4f, 0.4f, 0.4f)), 3);
        Assert.Equal(1f, KitColors.Contrast(new DrawColor(0, 0, 0, 0), new DrawColor(1, 1, 1)), 3);
        Assert.Equal(new DrawColor(0.5f, 0.5f, 0.5f, 1), KitColors.Mix(new DrawColor(0, 0, 0), new DrawColor(1, 1, 1), 0.5f));
    }

    private static IEnumerable<(string Name, DrawColor Color)> Surfaces(KitTheme theme) =>
    [
        ("Window", theme.Window), ("Chrome", theme.Chrome), ("Panel", theme.Panel), ("Card", theme.Card),
        ("CardSelected", theme.CardSelected), ("Input", theme.Input), ("Button", theme.Button),
    ];

    private static void AssertContrast(DrawColor foreground, DrawColor background, float target, string what)
    {
        float ratio = KitColors.Contrast(foreground, background);
        Assert.True(ratio >= target, $"{what} is {ratio:0.00}:1; it needs {target}:1.");
    }
}
