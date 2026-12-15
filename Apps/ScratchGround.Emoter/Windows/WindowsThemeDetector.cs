using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Registry;

namespace ScratchGround.Emoter.Windows;

/// <summary>
/// Queries the Windows per-user Personalize registry key to determine whether apps should use
/// the system light or dark theme.
/// </summary>
internal static unsafe class WindowsThemeDetector
{
    private const string PersonalizeSubKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string AppsUseLightThemeValue = "AppsUseLightTheme";

    public static bool IsSystemLightTheme()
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

            return result == WIN32_ERROR.ERROR_SUCCESS && value != 0;
        }
    }
}
