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

    /// <summary>The name of <see cref="SoftTactile"/>.</summary>
    public const string SoftTactileName = "Soft Tactile";

    /// <summary>The default light theme: Crafted Utility paper canvas, pure white cards, quiet hairlines and indigo accent.</summary>
    public static KitTheme Light { get; } = new()
    {
        Name = LightName,
        IsDark = false,
        Type = KitTypeScale.Comfortable(),
        Radius = 14,
        ControlRadius = 9,
        Window = KitColors.FromRgb(0xf4f5f7),
        Chrome = KitColors.FromRgb(0xffffff),
        Panel = KitColors.FromRgb(0xeef0f4),
        Card = KitColors.FromRgb(0xffffff),
        CardSelected = KitColors.FromRgb(0xedf1fe),
        Input = KitColors.FromRgb(0xf8f9fb),
        Button = KitColors.FromRgb(0xffffff),
        PanelBorder = new(0.06f, 0.09f, 0.16f, 0.08f),
        SubtleBorder = new(0.06f, 0.09f, 0.16f, 0.09f),
        HighlightEdge = new(1f, 1f, 1f, 0.92f),
        ControlBorder = new(0.06f, 0.09f, 0.16f, 0.14f),
        Focus = KitColors.FromRgb(0x4f46e5),
        Foreground = KitColors.FromRgb(0x111827),
        Secondary = KitColors.FromRgb(0x4b5563),
        Muted = KitColors.FromRgb(0x5b6473),
        Accent = KitColors.FromRgb(0x4f46e5),
        AccentBorder = KitColors.FromRgb(0x4338ca),
        OnAccent = new(1f, 1f, 1f),
        Danger = KitColors.FromRgb(0xfee2e2),
        DangerBorder = KitColors.FromRgb(0xdc2626),
        OnDanger = KitColors.FromRgb(0x991b1b),
        Success = KitColors.FromRgb(0x15803d),
        Warning = KitColors.FromRgb(0xb45309),
        Progress = KitColors.FromRgb(0x4f46e5),
        Hover = new(0.06f, 0.09f, 0.16f, 0.05f),
        Press = new(0.06f, 0.09f, 0.16f, 0.10f),
        Scrim = new(0.06f, 0.09f, 0.16f, 0.36f),
        Selection = KitColors.FromRgb(0x4f46e5).WithAlpha(0.22f),
        ScrollThumb = new(0.06f, 0.09f, 0.16f, 0.28f),
        Shadow = new(0.06f, 0.09f, 0.16f, 0.16f),
    };

    /// <summary>The default dark theme: Crafted Utility obsidian canvas, elevated charcoal surfaces, quiet specular hairlines and violet-indigo accent.</summary>
    public static KitTheme Dark { get; } = new()
    {
        Name = DarkName,
        IsDark = true,
        Type = KitTypeScale.Comfortable(),
        Radius = 14,
        ControlRadius = 9,
        Window = KitColors.FromRgb(0x0b0c0f),
        Chrome = KitColors.FromRgb(0x14161b),
        Panel = KitColors.FromRgb(0x121419),
        Card = KitColors.FromRgb(0x1a1d24),
        CardSelected = KitColors.FromRgb(0x252a35),
        Input = KitColors.FromRgb(0x14171d),
        Button = KitColors.FromRgb(0x191c25),
        PanelBorder = new(1f, 1f, 1f, 0.07f),
        SubtleBorder = new(1f, 1f, 1f, 0.08f),
        HighlightEdge = new(1f, 1f, 1f, 0.14f),
        ControlBorder = new(1f, 1f, 1f, 0.13f),
        Focus = KitColors.FromRgb(0x8b7cf6),
        Foreground = KitColors.FromRgb(0xf5f7fa),
        Secondary = KitColors.FromRgb(0xb0b8c8),
        Muted = KitColors.FromRgb(0x949eb3),
        Accent = KitColors.FromRgb(0x5b4ad6),
        AccentBorder = KitColors.FromRgb(0x8b7cf6),
        OnAccent = new(1f, 1f, 1f),
        Danger = KitColors.FromRgb(0x4c1d24),
        DangerBorder = KitColors.FromRgb(0xf06478),
        OnDanger = KitColors.FromRgb(0xfde8eb),
        Success = KitColors.FromRgb(0x3dd68c),
        Warning = KitColors.FromRgb(0xf5b74a),
        Progress = KitColors.FromRgb(0x8b7cf6),
        Hover = new(1f, 1f, 1f, 0.06f),
        Press = new(1f, 1f, 1f, 0.12f),
        Scrim = new(0f, 0f, 0f, 0.56f),
        Selection = KitColors.FromRgb(0x8b7cf6).WithAlpha(0.32f),
        ScrollThumb = new(1f, 1f, 1f, 0.24f),
        Shadow = new(0f, 0f, 0f, 0.56f),
    };

    /// <summary>Warm stone micro-skeuomorphic light theme inspired by Things 3 and Craft.</summary>
    public static KitTheme SoftTactile { get; } = new()
    {
        Name = SoftTactileName,
        IsDark = false,
        Type = KitTypeScale.Comfortable(),
        Radius = 12,
        ControlRadius = 9,
        Window = KitColors.FromRgb(0xf2f0ec),
        Chrome = KitColors.FromRgb(0xfaf9f6),
        Panel = KitColors.FromRgb(0xebe8e2),
        Card = KitColors.FromRgb(0xfdfcfa),
        CardSelected = KitColors.FromRgb(0xe6effc),
        Input = KitColors.FromRgb(0xedeae4),
        Button = KitColors.FromRgb(0xfbfaf7),
        PanelBorder = new(0.11f, 0.10f, 0.09f, 0.09f),
        SubtleBorder = new(0.11f, 0.10f, 0.09f, 0.11f),
        HighlightEdge = new(1f, 1f, 1f, 0.95f),
        ControlBorder = new(0.11f, 0.10f, 0.09f, 0.16f),
        Focus = KitColors.FromRgb(0x2563eb),
        Foreground = KitColors.FromRgb(0x1c1917),
        Secondary = KitColors.FromRgb(0x57534e),
        Muted = KitColors.FromRgb(0x635d57),
        Accent = KitColors.FromRgb(0x2563eb),
        AccentBorder = KitColors.FromRgb(0x1d4ed8),
        OnAccent = new(1f, 1f, 1f),
        Danger = KitColors.FromRgb(0xfee2e2),
        DangerBorder = KitColors.FromRgb(0xdc2626),
        OnDanger = KitColors.FromRgb(0x991b1b),
        Success = KitColors.FromRgb(0x15803d),
        Warning = KitColors.FromRgb(0xb45309),
        Progress = KitColors.FromRgb(0x2563eb),
        Hover = new(0.11f, 0.10f, 0.09f, 0.05f),
        Press = new(0.11f, 0.10f, 0.09f, 0.10f),
        Scrim = new(0.11f, 0.10f, 0.09f, 0.36f),
        Selection = KitColors.FromRgb(0x2563eb).WithAlpha(0.22f),
        ScrollThumb = new(0.11f, 0.10f, 0.09f, 0.28f),
        Shadow = new(0.11f, 0.10f, 0.09f, 0.14f),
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

    /// <summary>Every built-in theme: Light, Dark, Soft Tactile, then Latte, Frappé, Macchiato and Mocha.</summary>
    public static IReadOnlyList<KitTheme> BuiltIn { get; } = [Light, Dark, SoftTactile, Latte, Frappe, Macchiato, Mocha];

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
            SubtleBorder = dark ? text.WithAlpha(0.08f) : text.WithAlpha(0.09f),
            HighlightEdge = dark ? text.WithAlpha(0.12f) : new DrawColor(1f, 1f, 1f, 0.85f),
            ControlBorder = dark ? text.WithAlpha(0.16f) : text.WithAlpha(0.18f),
            Focus = mauve,
            Foreground = text,
            Secondary = subtext1,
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
