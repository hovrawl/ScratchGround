using Windows.Win32;

namespace ScratchGround;

/// <summary>
/// Optional console attachment helper for WinExe applications launched from a terminal.
/// </summary>
public static class WindowsUiConsole
{
    /// <summary>
    /// Attaches to the parent process console when stdout/stderr are not already redirected
    /// (for example, when a WinExe is launched via <c>dotnet run</c> in PowerShell or cmd).
    /// </summary>
    /// <returns><see langword="true"/> when a console is available for output (already redirected, or attached to the
    /// parent's); <see langword="false"/> when there is no parent console, for example when started from
    /// Explorer.</returns>
    public static bool TryAttachParentConsole()
    {
        if (Console.IsOutputRedirected || Console.IsErrorRedirected)
        {
            return true;
        }

        return PInvoke.AttachConsole(PInvoke.ATTACH_PARENT_PROCESS);
    }
}
