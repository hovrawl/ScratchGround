using ScratchGround.Emoter.Storage;

namespace ScratchGround.Emoter.Ui;

internal sealed record EmoterTheme(
    bool IsLight,
    DrawColor SurfaceColor,
    DrawColor SurfaceBorderColor,
    DrawColor TextPrimary,
    DrawColor TextMuted,
    DrawColor AccentText,
    DrawColor CellSelectedBg,
    DrawColor CellSelectedBorder,
    DrawColor CellHoverBg,
    DrawColor ScrollbarTrackColor,
    DrawColor ScrollbarThumbColor,
    DrawColor ScrollbarThumbHoverColor,
    DrawColor ScrollbarThumbActiveColor,
    DrawColor TooltipBgColor,
    DrawColor TooltipBorderColor,
    DrawColor TooltipShadowColor,
    DrawColor SettingRowBg,
    DrawColor SettingRowBorder,
    DrawColor ControlBg,
    DrawColor ControlHoverBg,
    DrawColor ControlActiveBg,
    DrawColor ControlActiveText,
    DrawColor DisabledBadgeBg,
    DrawColor DisabledBadgeText,
    float ShadowAlphaScale,
    TextEditorAppearance SearchAppearance)
{
    public static EmoterTheme Dark { get; } = CreateDark();

    public static EmoterTheme Light { get; } = CreateLight();

    public static EmoterTheme Resolve(EmoterThemePreference preference, bool systemIsLight) =>
        preference switch
        {
            EmoterThemePreference.Light => Light,
            EmoterThemePreference.Dark => Dark,
            _ => systemIsLight ? Light : Dark
        };

    private static EmoterTheme CreateDark()
    {
        DrawColor textPrimary = new(0.94f, 0.95f, 0.98f);
        return new EmoterTheme(
            IsLight: false,
            SurfaceColor: new(0.09f, 0.10f, 0.13f),
            SurfaceBorderColor: new(0.24f, 0.27f, 0.34f),
            TextPrimary: textPrimary,
            TextMuted: new(0.60f, 0.65f, 0.74f),
            AccentText: new(0.55f, 0.82f, 1.00f),
            CellSelectedBg: new(0.22f, 0.36f, 0.56f, 0.90f),
            CellSelectedBorder: new(0.48f, 0.74f, 1.00f),
            CellHoverBg: new(0.18f, 0.21f, 0.28f, 0.85f),
            ScrollbarTrackColor: new(0.14f, 0.16f, 0.20f),
            ScrollbarThumbColor: new(0.42f, 0.48f, 0.58f),
            ScrollbarThumbHoverColor: new(0.55f, 0.63f, 0.76f),
            ScrollbarThumbActiveColor: new(0.64f, 0.78f, 0.96f),
            TooltipBgColor: new(0.14f, 0.16f, 0.21f, 0.97f),
            TooltipBorderColor: new(0.36f, 0.42f, 0.54f, 0.95f),
            TooltipShadowColor: new(0f, 0f, 0f, 0.35f),
            SettingRowBg: new(0.13f, 0.15f, 0.19f),
            SettingRowBorder: new(0.21f, 0.24f, 0.31f),
            ControlBg: new(0.19f, 0.22f, 0.28f),
            ControlHoverBg: new(0.24f, 0.28f, 0.36f),
            ControlActiveBg: new(0.22f, 0.42f, 0.68f),
            ControlActiveText: new(0.98f, 0.99f, 1.00f),
            DisabledBadgeBg: new(0.16f, 0.18f, 0.23f),
            DisabledBadgeText: new(0.52f, 0.57f, 0.66f),
            ShadowAlphaScale: 1.0f,
            SearchAppearance: new TextEditorAppearance(
                TextColor: textPrimary,
                BackgroundColor: new(0.06f, 0.07f, 0.09f),
                BorderColor: new(0.24f, 0.27f, 0.34f),
                FocusBorderColor: new(0.45f, 0.72f, 1.00f),
                SelectionColor: new(0.25f, 0.50f, 0.90f, 0.65f),
                CaretColor: textPrimary,
                CornerRadius: 7,
                BorderWidth: 1,
                HorizontalInset: 10,
                VerticalInset: 7));
    }

    private static EmoterTheme CreateLight()
    {
        DrawColor textPrimary = new(0.11f, 0.13f, 0.17f);
        return new EmoterTheme(
            IsLight: true,
            SurfaceColor: new(0.97f, 0.98f, 0.99f),
            SurfaceBorderColor: new(0.80f, 0.83f, 0.88f),
            TextPrimary: textPrimary,
            TextMuted: new(0.42f, 0.46f, 0.54f),
            AccentText: new(0.08f, 0.42f, 0.78f),
            CellSelectedBg: new(0.83f, 0.91f, 0.99f, 0.96f),
            CellSelectedBorder: new(0.20f, 0.52f, 0.88f),
            CellHoverBg: new(0.90f, 0.92f, 0.96f, 0.92f),
            ScrollbarTrackColor: new(0.91f, 0.93f, 0.96f),
            ScrollbarThumbColor: new(0.68f, 0.72f, 0.79f),
            ScrollbarThumbHoverColor: new(0.52f, 0.57f, 0.66f),
            ScrollbarThumbActiveColor: new(0.20f, 0.52f, 0.88f),
            TooltipBgColor: new(0.99f, 0.99f, 1.00f, 0.98f),
            TooltipBorderColor: new(0.75f, 0.79f, 0.86f, 0.95f),
            TooltipShadowColor: new(0f, 0f, 0f, 0.14f),
            SettingRowBg: new(0.93f, 0.95f, 0.97f),
            SettingRowBorder: new(0.84f, 0.87f, 0.91f),
            ControlBg: new(0.87f, 0.90f, 0.94f),
            ControlHoverBg: new(0.81f, 0.85f, 0.91f),
            ControlActiveBg: new(0.16f, 0.48f, 0.86f),
            ControlActiveText: new(0.99f, 0.99f, 1.00f),
            DisabledBadgeBg: new(0.89f, 0.91f, 0.95f),
            DisabledBadgeText: new(0.48f, 0.52f, 0.60f),
            ShadowAlphaScale: 0.60f,
            SearchAppearance: new TextEditorAppearance(
                TextColor: textPrimary,
                BackgroundColor: new(1.00f, 1.00f, 1.00f),
                BorderColor: new(0.78f, 0.82f, 0.87f),
                FocusBorderColor: new(0.18f, 0.50f, 0.88f),
                SelectionColor: new(0.20f, 0.52f, 0.90f, 0.30f),
                CaretColor: textPrimary,
                CornerRadius: 7,
                BorderWidth: 1,
                HorizontalInset: 10,
                VerticalInset: 7));
    }
}
