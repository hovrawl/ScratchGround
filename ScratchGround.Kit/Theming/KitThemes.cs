namespace ScratchGround.Kit;

/// <summary>How a person wants the app to look: follow the system, or always light or dark.</summary>
public enum KitThemePreference
{
    /// <summary>Follow the system's light or dark setting (<see cref="UiBuilder.Appearance"/>).</summary>
    System,

    /// <summary>Always the light theme.</summary>
    Light,

    /// <summary>Always the dark theme.</summary>
    Dark,
}

/// <summary>
/// The built-in themes: the Kit's own <see cref="Light"/> (the default) and <see cref="Dark"/>, and the four
/// Catppuccin flavours.
/// </summary>
public static class KitThemes
{
    /// <summary>The name of <see cref="Light"/>.</summary>
    public const string LightName = "Light";

    /// <summary>The name of <see cref="Dark"/>.</summary>
    public const string DarkName = "Dark";

    /// <summary>The name of <see cref="Latte"/>.</summary>
    public const string LatteName = "Catppuccin Latte";

    /// <summary>The name of <see cref="Frappe"/>.</summary>
    public const string FrappeName = "Catppuccin Frappé";

    /// <summary>The name of <see cref="Macchiato"/>.</summary>
    public const string MacchiatoName = "Catppuccin Macchiato";

    /// <summary>The name of <see cref="Mocha"/>.</summary>
    public const string MochaName = "Catppuccin Mocha";

    /// <summary>The default theme: cool grey surfaces, white cards and a blue accent.</summary>
    public static KitTheme Light { get; } = new()
    {
        Name = LightName,
        IsDark = false,
        Type = KitTypeScale.Comfortable(),
        Window = new(0.957f, 0.965f, 0.980f),
        Chrome = new(0.918f, 0.933f, 0.957f),
        Panel = new(0.941f, 0.953f, 0.973f),
        Card = new(1f, 1f, 1f),
        CardSelected = new(0.875f, 0.910f, 0.965f),
        Input = new(1f, 1f, 1f),
        Button = new(0.898f, 0.918f, 0.949f),
        PanelBorder = new(0.80f, 0.83f, 0.88f),
        ControlBorder = new(0.45f, 0.50f, 0.59f),
        Focus = new(0.13f, 0.38f, 0.76f),
        Foreground = new(0.09f, 0.12f, 0.19f),
        Muted = new(0.33f, 0.39f, 0.49f),
        Accent = new(0.13f, 0.38f, 0.76f),
        AccentBorder = new(0.09f, 0.29f, 0.62f),
        OnAccent = new(1f, 1f, 1f),
        Danger = new(0.99f, 0.89f, 0.90f),
        DangerBorder = new(0.76f, 0.22f, 0.27f),
        OnDanger = new(0.55f, 0.09f, 0.13f),
        Success = new(0.11f, 0.50f, 0.31f),
        Warning = new(0.64f, 0.40f, 0.02f),
        Progress = new(0.16f, 0.46f, 0.86f),
        Hover = new(0.10f, 0.16f, 0.28f, 0.06f),
        Press = new(0.10f, 0.16f, 0.28f, 0.12f),
        Scrim = new(0.08f, 0.12f, 0.20f, 0.42f),
        Selection = new(0.16f, 0.46f, 0.86f, 0.26f),
        ScrollThumb = new(0.20f, 0.30f, 0.48f, 0.40f),
        Shadow = new(0.08f, 0.12f, 0.20f, 0.18f),
    };

    /// <summary>The dark theme: the Designer's and the Library's navy surfaces and blue accent.</summary>
    public static KitTheme Dark { get; } = new()
    {
        Name = DarkName,
        IsDark = true,
        Type = KitTypeScale.Comfortable(),
        Window = new(0.055f, 0.070f, 0.105f),
        Chrome = new(0.080f, 0.100f, 0.150f),
        Panel = new(0.072f, 0.090f, 0.135f),
        Card = new(0.085f, 0.105f, 0.155f),
        CardSelected = new(0.105f, 0.145f, 0.225f),
        Input = new(0.05f, 0.065f, 0.10f),
        Button = new(0.12f, 0.15f, 0.22f),
        PanelBorder = new(0.19f, 0.24f, 0.35f),
        ControlBorder = new(0.37f, 0.43f, 0.56f),
        Focus = new(0.36f, 0.56f, 0.90f),
        Foreground = new(0.93f, 0.95f, 0.99f),
        Muted = new(0.64f, 0.71f, 0.82f),
        Accent = new(0.18f, 0.34f, 0.62f),
        AccentBorder = new(0.36f, 0.56f, 0.90f),
        OnAccent = new(0.93f, 0.95f, 0.99f),
        Danger = new(0.34f, 0.13f, 0.16f),
        DangerBorder = new(0.70f, 0.32f, 0.36f),
        OnDanger = new(0.93f, 0.95f, 0.99f),
        Success = new(0.36f, 0.78f, 0.55f),
        Warning = new(0.95f, 0.75f, 0.35f),
        Progress = new(0.36f, 0.66f, 0.92f),
        Hover = new(1f, 1f, 1f, 0.07f),
        Press = new(1f, 1f, 1f, 0.14f),
        Scrim = new(0.02f, 0.03f, 0.05f, 0.62f),
        Selection = new(0.24f, 0.56f, 0.92f, 0.45f),
        ScrollThumb = new(0.70f, 0.80f, 0.96f, 0.35f),
        Shadow = new(0f, 0f, 0f, 0.45f),
    };

    /// <summary>Catppuccin Latte, the light flavour.</summary>
    public static KitTheme Latte { get; } = Catppuccin(LatteName, dark: false,
    [
        0xdc8a78, 0xdd7878, 0xea76cb, 0x8839ef, 0xd20f39, 0xe64553, 0xfe640b, 0xdf8e1d, 0x40a02b, 0x179299, 0x04a5e5,
        0x209fb5, 0x1e66f5, 0x7287fd, 0x4c4f69, 0x5c5f77, 0x6c6f85, 0x7c7f93, 0x8c8fa1, 0x9ca0b0, 0xacb0be, 0xbcc0cc,
        0xccd0da, 0xeff1f5, 0xe6e9ef, 0xdce0e8,
    ]);

    /// <summary>Catppuccin Frappé, the lightest dark flavour.</summary>
    public static KitTheme Frappe { get; } = Catppuccin(FrappeName, dark: true,
    [
        0xf2d5cf, 0xeebebe, 0xf4b8e4, 0xca9ee6, 0xe78284, 0xea999c, 0xef9f76, 0xe5c890, 0xa6d189, 0x81c8be, 0x99d1db,
        0x85c1dc, 0x8caaee, 0xbabbf1, 0xc6d0f5, 0xb5bfe2, 0xa5adce, 0x949cbb, 0x838ba7, 0x737994, 0x626880, 0x51576d,
        0x414559, 0x303446, 0x292c3c, 0x232634,
    ]);

    /// <summary>Catppuccin Macchiato, a dark flavour between Frappé and Mocha.</summary>
    public static KitTheme Macchiato { get; } = Catppuccin(MacchiatoName, dark: true,
    [
        0xf4dbd6, 0xf0c6c6, 0xf5bde6, 0xc6a0f6, 0xed8796, 0xee99a0, 0xf5a97f, 0xeed49f, 0xa6da95, 0x8bd5ca, 0x91d7e3,
        0x7dc4e4, 0x8aadf4, 0xb7bdf8, 0xcad3f5, 0xb8c0e0, 0xa5adcb, 0x939ab7, 0x8087a2, 0x6e738d, 0x5b6078, 0x494d64,
        0x363a4f, 0x24273a, 0x1e2030, 0x181926,
    ]);

    /// <summary>Catppuccin Mocha, the darkest flavour.</summary>
    public static KitTheme Mocha { get; } = Catppuccin(MochaName, dark: true,
    [
        0xf5e0dc, 0xf2cdcd, 0xf5c2e7, 0xcba6f7, 0xf38ba8, 0xeba0ac, 0xfab387, 0xf9e2af, 0xa6e3a1, 0x94e2d5, 0x89dceb,
        0x74c7ec, 0x89b4fa, 0xb4befe, 0xcdd6f4, 0xbac2de, 0xa6adc8, 0x9399b2, 0x7f849c, 0x6c7086, 0x585b70, 0x45475a,
        0x313244, 0x1e1e2e, 0x181825, 0x11111b,
    ]);

    /// <summary>Every built-in theme: Light, Dark, then Latte, Frappé, Macchiato and Mocha.</summary>
    public static IReadOnlyList<KitTheme> BuiltIn { get; } = [Light, Dark, Latte, Frappe, Macchiato, Mocha];

    /// <summary>The theme named <paramref name="name"/> in <paramref name="themes"/> (by default
    /// <see cref="BuiltIn"/>), ignoring case; null when none has that name.</summary>
    public static KitTheme? Find(string? name, IReadOnlyList<KitTheme>? themes = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        foreach (KitTheme theme in themes ?? BuiltIn)
        {
            if (string.Equals(theme.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return theme;
            }
        }

        return null;
    }

    /// <summary>
    /// The theme to draw with: <paramref name="light"/> or <paramref name="dark"/> as the person chose, or, for
    /// <see cref="KitThemePreference.System"/>, as the host reports the system. Light when the host doesn't know.
    /// </summary>
    /// <param name="preference">What the person chose.</param>
    /// <param name="appearance">What the host reports, from <see cref="UiBuilder.Appearance"/>.</param>
    /// <param name="light">The light theme; <see cref="Light"/> when not given.</param>
    /// <param name="dark">The dark theme; <see cref="Dark"/> when not given.</param>
    public static KitTheme Resolve(KitThemePreference preference, UiAppearance appearance, KitTheme? light = null, KitTheme? dark = null)
    {
        bool useDark = preference switch
        {
            KitThemePreference.Dark => true,
            KitThemePreference.Light => false,
            _ => appearance.IsDark,
        };

        return useDark ? dark ?? Dark : light ?? Light;
    }

    // A Catppuccin flavour from its 26 colours in the style guide's order (rosewater ... lavender, text ... crust).
    // Muted text is subtext1 and control edges overlay2, so both meet their contrast targets on every surface.
    private static KitTheme Catppuccin(string name, bool dark, ReadOnlySpan<uint> hex)
    {
        var c = new DrawColor[hex.Length];
        for (int index = 0; index < hex.Length; index++)
        {
            c[index] = KitColors.FromRgb(hex[index]);
        }

        DrawColor red = c[4], yellow = c[7], green = c[8], blue = c[12], mauve = c[3];
        DrawColor text = c[14], subtext1 = c[15], overlay2 = c[17], overlay1 = c[18];
        DrawColor surface1 = c[21], surface0 = c[22], @base = c[23], mantle = c[24], crust = c[25];
        return new KitTheme
        {
            Name = name,
            IsDark = dark,
            Type = KitTypeScale.Comfortable(),
            // Latte's lightest colour is base, so its cards are base on a mantle window; the dark flavours lift
            // cards to surface0 over a base window.
            Window = dark ? @base : mantle,
            Chrome = dark ? mantle : crust,
            Panel = mantle,
            Card = dark ? surface0 : @base,
            CardSelected = dark ? surface1 : surface0,
            Input = dark ? crust : @base,
            Button = surface0,
            PanelBorder = surface1,
            ControlBorder = overlay2,
            Focus = mauve,
            Foreground = text,
            Muted = subtext1,
            Accent = mauve,
            AccentBorder = mauve,
            OnAccent = dark ? crust : @base,
            Danger = red,
            DangerBorder = red,
            OnDanger = dark ? crust : @base,
            Success = green,
            Warning = yellow,
            Progress = blue,
            Hover = text.WithAlpha(0.08f),
            Press = text.WithAlpha(0.14f),
            Scrim = dark ? crust.WithAlpha(0.62f) : text.WithAlpha(0.42f),
            Selection = overlay2.WithAlpha(0.30f),
            ScrollThumb = overlay1.WithAlpha(0.60f),
            Shadow = dark ? crust.WithAlpha(0.50f) : text.WithAlpha(0.18f),
        };
    }
}
