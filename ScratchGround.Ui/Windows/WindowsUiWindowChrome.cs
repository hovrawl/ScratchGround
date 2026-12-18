using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;

namespace ScratchGround;

/// <summary>Switchable host-rendered border style for borderless floating windows.</summary>
public enum WindowsUiBorderStyle
{
    None,
    Hairline,
    DualRing,
    AccentFocus
}

/// <summary>Soft multi-layer drop shadow rendered by <see cref="WindowsUiHost"/> outside logical window bounds.</summary>
public readonly record struct WindowsUiWindowShadow(
    float MarginDips,
    float MaxSpreadDips = 22f,
    float MaxOffsetYDips = 8f,
    float OpacityScale = 1f)
{
    public static WindowsUiWindowShadow None => default;
    public static WindowsUiWindowShadow SoftDark => new(30f, 22f, 8f, 1.0f);
    public static WindowsUiWindowShadow SoftLight => new(30f, 22f, 8f, 0.42f);

    public bool IsEnabled => MarginDips > 0f && OpacityScale > 0f;
}

/// <summary>Declarative host-owned chrome (drop shadow and window border) for a borderless floating window.</summary>
public readonly record struct WindowsUiWindowChrome(
    float CornerRadiusDips = 0f,
    WindowsUiWindowShadow Shadow = default,
    WindowsUiBorderStyle BorderStyle = WindowsUiBorderStyle.None,
    bool FocusAware = true,
    DrawColor? BorderColor = null,
    DrawColor? FocusedBorderColor = null,
    DrawColor? InnerBorderColor = null,
    DrawColor? FocusedInnerBorderColor = null)
{
    private static readonly DrawColor DarkDualOuterInactive = new(0f, 0f, 0f, 0.52f);
    private static readonly DrawColor DarkDualOuterFocused = new(0f, 0f, 0f, 0.68f);
    private static readonly DrawColor DarkDualInnerInactive = new(1f, 1f, 1f, 0.09f);
    private static readonly DrawColor DarkDualInnerFocused = new(1f, 1f, 1f, 0.17f);
    private static readonly DrawColor DarkHairlineInactive = new(1f, 1f, 1f, 0.11f);
    private static readonly DrawColor DarkHairlineFocused = new(1f, 1f, 1f, 0.22f);
    private static readonly DrawColor DarkAccentFocused = new(0.35f, 0.62f, 1f, 0.85f);

    private static readonly DrawColor LightDualOuterInactive = new(0f, 0f, 0f, 0.13f);
    private static readonly DrawColor LightDualOuterFocused = new(0f, 0f, 0f, 0.22f);
    private static readonly DrawColor LightDualInnerInactive = new(1f, 1f, 1f, 0.55f);
    private static readonly DrawColor LightDualInnerFocused = new(1f, 1f, 1f, 0.82f);
    private static readonly DrawColor LightHairlineInactive = new(0f, 0f, 0f, 0.14f);
    private static readonly DrawColor LightHairlineFocused = new(0f, 0f, 0f, 0.26f);
    private static readonly DrawColor LightAccentFocused = new(0.16f, 0.45f, 0.88f, 0.82f);

    public static WindowsUiWindowChrome None => default;

    public float ShadowMarginDips => Shadow.MarginDips;

    public bool HasFocusAwareBorder => FocusAware && BorderStyle != WindowsUiBorderStyle.None;

    public static WindowsUiWindowChrome FloatingCardDark(
        float cornerRadiusDips,
        WindowsUiBorderStyle borderStyle = WindowsUiBorderStyle.DualRing) => borderStyle switch
    {
        WindowsUiBorderStyle.None => new(
            CornerRadiusDips: cornerRadiusDips,
            Shadow: WindowsUiWindowShadow.SoftDark,
            BorderStyle: WindowsUiBorderStyle.None),
        WindowsUiBorderStyle.Hairline => new(
            CornerRadiusDips: cornerRadiusDips,
            Shadow: WindowsUiWindowShadow.SoftDark,
            BorderStyle: WindowsUiBorderStyle.Hairline,
            FocusAware: true,
            BorderColor: DarkHairlineInactive,
            FocusedBorderColor: DarkHairlineFocused),
        WindowsUiBorderStyle.AccentFocus => new(
            CornerRadiusDips: cornerRadiusDips,
            Shadow: WindowsUiWindowShadow.SoftDark,
            BorderStyle: WindowsUiBorderStyle.AccentFocus,
            FocusAware: true,
            BorderColor: DarkHairlineInactive,
            FocusedBorderColor: DarkAccentFocused),
        _ => new(
            CornerRadiusDips: cornerRadiusDips,
            Shadow: WindowsUiWindowShadow.SoftDark,
            BorderStyle: WindowsUiBorderStyle.DualRing,
            FocusAware: true,
            BorderColor: DarkDualOuterInactive,
            FocusedBorderColor: DarkDualOuterFocused,
            InnerBorderColor: DarkDualInnerInactive,
            FocusedInnerBorderColor: DarkDualInnerFocused)
    };

    public static WindowsUiWindowChrome FloatingCardLight(
        float cornerRadiusDips,
        WindowsUiBorderStyle borderStyle = WindowsUiBorderStyle.DualRing) => borderStyle switch
    {
        WindowsUiBorderStyle.None => new(
            CornerRadiusDips: cornerRadiusDips,
            Shadow: WindowsUiWindowShadow.SoftLight,
            BorderStyle: WindowsUiBorderStyle.None),
        WindowsUiBorderStyle.Hairline => new(
            CornerRadiusDips: cornerRadiusDips,
            Shadow: WindowsUiWindowShadow.SoftLight,
            BorderStyle: WindowsUiBorderStyle.Hairline,
            FocusAware: true,
            BorderColor: LightHairlineInactive,
            FocusedBorderColor: LightHairlineFocused),
        WindowsUiBorderStyle.AccentFocus => new(
            CornerRadiusDips: cornerRadiusDips,
            Shadow: WindowsUiWindowShadow.SoftLight,
            BorderStyle: WindowsUiBorderStyle.AccentFocus,
            FocusAware: true,
            BorderColor: LightHairlineInactive,
            FocusedBorderColor: LightAccentFocused),
        _ => new(
            CornerRadiusDips: cornerRadiusDips,
            Shadow: WindowsUiWindowShadow.SoftLight,
            BorderStyle: WindowsUiBorderStyle.DualRing,
            FocusAware: true,
            BorderColor: LightDualOuterInactive,
            FocusedBorderColor: LightDualOuterFocused,
            InnerBorderColor: LightDualInnerInactive,
            FocusedInnerBorderColor: LightDualInnerFocused)
    };

    internal void Validate(string paramName)
    {
        ValidateNonNegativeFinite(CornerRadiusDips, paramName, "Corner radius must be finite and non-negative.");
        ValidateNonNegativeFinite(Shadow.MarginDips, paramName, "Shadow margin must be finite and non-negative.");
        if (Shadow.MarginDips > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(paramName, "Shadow margin must fit in signed pixels.");
        }

        ValidateNonNegativeFinite(Shadow.MaxSpreadDips, paramName, "Shadow spread must be finite and non-negative.");
        ValidateNonNegativeFinite(Shadow.MaxOffsetYDips, paramName, "Shadow Y offset must be finite and non-negative.");
        ValidateNonNegativeFinite(Shadow.OpacityScale, paramName, "Shadow opacity scale must be finite and non-negative.");
    }

    private static void ValidateNonNegativeFinite(float value, string paramName, string message)
    {
        if (!float.IsFinite(value) || value < 0f)
        {
            throw new ArgumentOutOfRangeException(paramName, message);
        }
    }
}

internal static unsafe class WindowChromeCommands
{
    public const int ShadowLayerCount = 20;
    private const float MinSpreadDips = 1f;
    private const float MinOffsetYDips = 1f;
    private const float BaseShadowAlpha = 0.0025f;
    private const float PeakShadowAlpha = 0.048f;
    private const float BorderThicknessDips = 1f;

    private static readonly DrawColor DefaultOuterInactive = new(0f, 0f, 0f, 0.52f);
    private static readonly DrawColor DefaultOuterFocused = new(0f, 0f, 0f, 0.68f);
    private static readonly DrawColor DefaultInnerInactive = new(1f, 1f, 1f, 0.09f);
    private static readonly DrawColor DefaultInnerFocused = new(1f, 1f, 1f, 0.17f);
    private static readonly DrawColor DefaultHairlineInactive = new(1f, 1f, 1f, 0.12f);
    private static readonly DrawColor DefaultHairlineFocused = new(1f, 1f, 1f, 0.24f);
    private static readonly DrawColor DefaultAccentFocused = new(0.35f, 0.62f, 1f, 0.85f);

    public static void AppendShadowCommands(
        WindowsUiWindowChrome chrome,
        DrawRect contentBounds,
        List<RoundedRectangleCommand> destination)
    {
        if (!TryGetShadowRange(chrome.Shadow, out float maxSpread, out float minSpread, out float maxOffsetY,
                out float minOffsetY, out float opacityScale) ||
            contentBounds.Width <= 0f || contentBounds.Height <= 0f)
        {
            return;
        }

        float baseRadius = Math.Max(0f, chrome.CornerRadiusDips);
        for (int i = 0; i < ShadowLayerCount; i++)
        {
            ComputeShadowLayer(i, contentBounds, baseRadius, maxSpread, minSpread, maxOffsetY, minOffsetY, opacityScale,
                out DrawRect rect, out float radius, out DrawColor color);
            destination.Add(new RoundedRectangleCommand(rect, radius, color));
        }
    }

    public static void AppendBorderCommands(
        WindowsUiWindowChrome chrome,
        DrawRect contentBounds,
        bool isActive,
        List<RoundedBorderCommand> destination)
    {
        if (chrome.BorderStyle == WindowsUiBorderStyle.None ||
            contentBounds.Width <= 0f || contentBounds.Height <= 0f)
        {
            return;
        }

        bool focused = !chrome.FocusAware || isActive;
        float radius = Math.Max(0f, chrome.CornerRadiusDips);

        switch (chrome.BorderStyle)
        {
            case WindowsUiBorderStyle.Hairline:
                destination.Add(new RoundedBorderCommand(
                    contentBounds,
                    radius,
                    BorderThicknessDips,
                    ResolveHairlineColor(chrome, focused)));
                break;

            case WindowsUiBorderStyle.AccentFocus:
                destination.Add(new RoundedBorderCommand(
                    contentBounds,
                    radius,
                    BorderThicknessDips,
                    ResolveAccentColor(chrome, focused)));
                break;

            case WindowsUiBorderStyle.DualRing:
                destination.Add(new RoundedBorderCommand(
                    contentBounds,
                    radius,
                    BorderThicknessDips,
                    ResolveDualOuterColor(chrome, focused)));

                if (contentBounds.Width > BorderThicknessDips * 2f &&
                    contentBounds.Height > BorderThicknessDips * 2f)
                {
                    var innerBounds = new DrawRect(
                        contentBounds.X + BorderThicknessDips,
                        contentBounds.Y + BorderThicknessDips,
                        contentBounds.Width - BorderThicknessDips * 2f,
                        contentBounds.Height - BorderThicknessDips * 2f);
                    float innerRadius = Math.Max(0f, radius - BorderThicknessDips);
                    destination.Add(new RoundedBorderCommand(
                        innerBounds,
                        innerRadius,
                        BorderThicknessDips,
                        ResolveDualInnerColor(chrome, focused)));
                }
                break;
        }
    }

    public static void DrawShadow(
        WindowsGraphicsDevice devices,
        ID2D1DeviceContext* context,
        WindowsUiWindowChrome chrome,
        DrawRect contentBounds)
    {
        if (!TryGetShadowRange(chrome.Shadow, out float maxSpread, out float minSpread, out float maxOffsetY,
                out float minOffsetY, out float opacityScale) ||
            contentBounds.Width <= 0f || contentBounds.Height <= 0f)
        {
            return;
        }

        float baseRadius = Math.Max(0f, chrome.CornerRadiusDips);
        for (int i = 0; i < ShadowLayerCount; i++)
        {
            ComputeShadowLayer(i, contentBounds, baseRadius, maxSpread, minSpread, maxOffsetY, minOffsetY, opacityScale,
                out DrawRect rect, out float radius, out DrawColor color);
            devices.FillRoundedRectangle(context, rect, radius, NativeColor(color));
        }
    }

    public static void DrawBorder(
        WindowsGraphicsDevice devices,
        ID2D1DeviceContext* context,
        WindowsUiWindowChrome chrome,
        DrawRect contentBounds,
        bool isActive)
    {
        if (chrome.BorderStyle == WindowsUiBorderStyle.None ||
            contentBounds.Width <= 0f || contentBounds.Height <= 0f)
        {
            return;
        }

        bool focused = !chrome.FocusAware || isActive;
        float radius = Math.Max(0f, chrome.CornerRadiusDips);

        switch (chrome.BorderStyle)
        {
            case WindowsUiBorderStyle.Hairline:
                DrawInsideBorder(devices, context, contentBounds, BorderThicknessDips, radius,
                    ResolveHairlineColor(chrome, focused));
                break;

            case WindowsUiBorderStyle.AccentFocus:
                DrawInsideBorder(devices, context, contentBounds, BorderThicknessDips, radius,
                    ResolveAccentColor(chrome, focused));
                break;

            case WindowsUiBorderStyle.DualRing:
                DrawInsideBorder(devices, context, contentBounds, BorderThicknessDips, radius,
                    ResolveDualOuterColor(chrome, focused));

                if (contentBounds.Width > BorderThicknessDips * 2f &&
                    contentBounds.Height > BorderThicknessDips * 2f)
                {
                    var innerBounds = new DrawRect(
                        contentBounds.X + BorderThicknessDips,
                        contentBounds.Y + BorderThicknessDips,
                        contentBounds.Width - BorderThicknessDips * 2f,
                        contentBounds.Height - BorderThicknessDips * 2f);
                    float innerRadius = Math.Max(0f, radius - BorderThicknessDips);
                    DrawInsideBorder(devices, context, innerBounds, BorderThicknessDips, innerRadius,
                        ResolveDualInnerColor(chrome, focused));
                }
                break;
        }
    }

    private static void DrawInsideBorder(
        WindowsGraphicsDevice devices,
        ID2D1DeviceContext* context,
        DrawRect bounds,
        float thickness,
        float radius,
        DrawColor color)
    {
        if (color.A <= 0f)
        {
            return;
        }

        if (InsideBorderGeometry.Create(bounds, radius, thickness) is { } geometry)
        {
            devices.FillRoundedBorder(context, geometry, NativeColor(color));
        }
    }

    private static bool TryGetShadowRange(
        WindowsUiWindowShadow shadow,
        out float maxSpread,
        out float minSpread,
        out float maxOffsetY,
        out float minOffsetY,
        out float opacityScale)
    {
        if (!shadow.IsEnabled)
        {
            maxSpread = minSpread = maxOffsetY = minOffsetY = opacityScale = 0f;
            return false;
        }

        maxSpread = Math.Clamp(shadow.MaxSpreadDips, 0f, shadow.MarginDips);
        minSpread = Math.Min(MinSpreadDips, maxSpread);
        maxOffsetY = Math.Clamp(shadow.MaxOffsetYDips, 0f, Math.Max(0f, shadow.MarginDips - maxSpread));
        minOffsetY = Math.Min(MinOffsetYDips, maxOffsetY);
        opacityScale = shadow.OpacityScale;
        return maxSpread > 0f || maxOffsetY > 0f;
    }

    private static void ComputeShadowLayer(
        int index,
        DrawRect contentBounds,
        float baseRadius,
        float maxSpread,
        float minSpread,
        float maxOffsetY,
        float minOffsetY,
        float opacityScale,
        out DrawRect rect,
        out float radius,
        out DrawColor color)
    {
        float t = index / (float)(ShadowLayerCount - 1);
        float spread = maxSpread + (minSpread - maxSpread) * t;
        float offsetY = maxOffsetY + (minOffsetY - maxOffsetY) * t;
        float alpha = (BaseShadowAlpha + PeakShadowAlpha * t * t) * opacityScale;

        rect = new DrawRect(
            contentBounds.X - spread,
            contentBounds.Y - spread + offsetY,
            contentBounds.Width + spread * 2f,
            contentBounds.Height + spread * 2f);
        radius = baseRadius + spread * 0.75f;
        color = new DrawColor(0f, 0f, 0f, Math.Clamp(alpha, 0f, 1f));
    }

    private static DrawColor ResolveHairlineColor(WindowsUiWindowChrome chrome, bool focused) =>
        focused
            ? chrome.FocusedBorderColor ?? chrome.BorderColor ?? DefaultHairlineFocused
            : chrome.BorderColor ?? DefaultHairlineInactive;

    private static DrawColor ResolveAccentColor(WindowsUiWindowChrome chrome, bool focused) =>
        focused
            ? chrome.FocusedBorderColor ?? DefaultAccentFocused
            : chrome.BorderColor ?? DefaultHairlineInactive;

    private static DrawColor ResolveDualOuterColor(WindowsUiWindowChrome chrome, bool focused) =>
        focused
            ? chrome.FocusedBorderColor ?? chrome.BorderColor ?? DefaultOuterFocused
            : chrome.BorderColor ?? DefaultOuterInactive;

    private static DrawColor ResolveDualInnerColor(WindowsUiWindowChrome chrome, bool focused) =>
        focused
            ? chrome.FocusedInnerBorderColor ?? chrome.InnerBorderColor ?? DefaultInnerFocused
            : chrome.InnerBorderColor ?? DefaultInnerInactive;

    private static D2D1_COLOR_F NativeColor(DrawColor color) => new()
    {
        r = color.R,
        g = color.G,
        b = color.B,
        a = color.A
    };
}
