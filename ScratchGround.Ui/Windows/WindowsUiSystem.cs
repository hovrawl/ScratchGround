using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Registry;

namespace ScratchGround;

/// <summary>
/// Reads system-wide settings that apps on Windows would otherwise each read from the registry themselves.
/// </summary>
/// <remarks>
/// A <see cref="WindowsUiHost"/> already reads these for its window and describes again when they change; call this
/// class directly only from code that has no host window, such as a tray icon's message window.
/// </remarks>
public static unsafe class WindowsUiSystem
{
    private const string PersonalizeSubKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string AppsUseLightThemeValue = "AppsUseLightTheme";

    /// <summary>
    /// The <c>WM_SETTINGCHANGE</c> setting name Windows broadcasts when the user switches between light and dark app
    /// colours. A message window that wants to follow the change compares the message's string against this.
    /// </summary>
    public const string ColorSchemeSettingName = "ImmersiveColorSet";

    /// <summary>
    /// Whether the user has chosen light or dark colours for apps (Settings, Personalization, Colors, "Choose your app
    /// mode"), read from the per-user <c>AppsUseLightTheme</c> value.
    /// </summary>
    /// <returns>Light or dark; <see cref="UiColorScheme.Unknown"/> when the value can't be read, as on Windows versions
    /// before it existed.</returns>
    public static UiAppearance ReadAppearance()
    {
        uint value = 0;
        uint size = sizeof(uint);
        fixed (char* subKey = PersonalizeSubKey)
        fixed (char* valueName = AppsUseLightThemeValue)
        {
            WIN32_ERROR result = PInvoke.RegGetValue(
                HKEY.HKEY_CURRENT_USER,
                subKey,
                valueName,
                REG_ROUTINE_FLAGS.RRF_RT_REG_DWORD,
                null,
                &value,
                &size);
            if (result != WIN32_ERROR.ERROR_SUCCESS)
            {
                return default;
            }
        }

        return value != 0 ? UiAppearance.Light : UiAppearance.Dark;
    }

    /// <summary>
    /// Whether a <c>WM_SETTINGCHANGE</c> message's <c>lParam</c> names the light or dark app colour setting.
    /// </summary>
    /// <param name="lParam">The message's <c>lParam</c>: a pointer to a null-terminated setting name, or zero.</param>
    /// <returns>True when the setting name is <see cref="ColorSchemeSettingName"/>.</returns>
    public static bool IsColorSchemeChange(nint lParam) =>
        lParam != 0 &&
        string.Equals(new string((char*)lParam), ColorSchemeSettingName, StringComparison.Ordinal);
}
