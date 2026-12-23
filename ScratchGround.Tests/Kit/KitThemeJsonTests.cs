using ScratchGround;
using ScratchGround.Kit;

namespace ScratchGround.Tests.Kit;

public class KitThemeJsonTests
{
    [Fact]
    public void APaletteStartsFromItsBaseAndSetsItsOwnColours()
    {
        KitTheme? theme = KitThemeJson.Parse("""
            {
              // A comment and a trailing comma are fine.
              "name": "My Mocha",
              "base": "Catppuccin Mocha",
              "colors": { "window": "#11111b", "Accent": "#89b4fa", "Unknown": "#ffffff", "Muted": "not a colour", },
            }
            """);

        Assert.NotNull(theme);
        Assert.Equal("My Mocha", theme.Name);
        Assert.True(theme.IsDark);
        Assert.Equal(KitColors.FromRgb(0x11111b), theme.Window);
        Assert.Equal(KitColors.FromRgb(0x89b4fa), theme.Accent);
        Assert.Equal(KitThemes.Mocha.Muted, theme.Muted);
        Assert.Equal(KitThemes.Mocha.Card, theme.Card);
    }

    [Fact]
    public void WithoutABaseAPaletteStartsFromLightAndReadsPassengersLightFlag()
    {
        KitTheme? theme = KitThemeJson.Parse("""{ "name": "Night", "light": false, "type": "compact", "family": "Inter" }""");

        Assert.NotNull(theme);
        Assert.True(theme.IsDark);
        Assert.Equal(KitThemes.Light.Window, theme.Window);
        Assert.Equal(KitTypeScale.Compact("Inter"), theme.Type);

        Assert.False(KitThemeJson.Parse("""{ "name": "Day", "base": "Dark", "dark": false }""")!.IsDark);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{ "colors": {} }""")]
    [InlineData("""{ "name": "" }""")]
    public void TextThatIsNotAPaletteReadsAsNull(string json) => Assert.Null(KitThemeJson.Parse(json));

    [Fact]
    public void EveryBuiltInThemeWritesAndReadsBackTheSame()
    {
        foreach (KitTheme theme in KitThemes.BuiltIn)
        {
            KitTheme? read = KitThemeJson.Parse(KitThemeJson.Write(theme), []);
            Assert.NotNull(read);
            Assert.Equal(theme.Name, read.Name);
            Assert.Equal(theme.IsDark, read.IsDark);
            Assert.Equal(theme.Type, read.Type);
            foreach (KitThemeSlot slot in KitTheme.Slots)
            {
                DrawColor expected = slot.Read(theme), actual = slot.Read(read);
                Assert.True(Close(expected, actual), $"{theme.Name} {slot.Name}: {expected} became {actual}");
            }
        }

        static bool Close(DrawColor a, DrawColor b) =>
            MathF.Abs(a.R - b.R) <= 0.51f / 255 && MathF.Abs(a.G - b.G) <= 0.51f / 255
            && MathF.Abs(a.B - b.B) <= 0.51f / 255 && MathF.Abs(a.A - b.A) <= 0.51f / 255;
    }

    [Fact]
    public void AFolderAddsPalettesAndAPaletteWithABuiltInsNameReplacesIt()
    {
        string folder = Path.Combine(Path.GetTempPath(), "kit-themes-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "a.json"), """{ "name": "Dark", "base": "Dark", "colors": { "Accent": "#ff0000" } }""");
            File.WriteAllText(Path.Combine(folder, "b.json"), """{ "name": "Forest", "base": "Dark", "colors": { "Accent": "#228b22" } }""");
            File.WriteAllText(Path.Combine(folder, "c.json"), "broken");

            IReadOnlyList<KitTheme> themes = KitThemeJson.LoadFolder(folder);

            Assert.Equal(KitThemes.BuiltIn.Count + 1, themes.Count);
            Assert.Equal(new DrawColor(1, 0, 0), KitThemes.Find("Dark", themes)!.Accent);
            Assert.Equal(KitColors.FromRgb(0x228b22), KitThemes.Find("Forest", themes)!.Accent);
            Assert.Equal(KitThemes.BuiltIn.Count, KitThemeJson.LoadFolder(Path.Combine(folder, "missing")).Count);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
