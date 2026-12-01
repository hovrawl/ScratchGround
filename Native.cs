using System.ComponentModel;
using System.Runtime.InteropServices;

namespace ScratchGround;

internal static class Native
{
    /// <summary>Wraps the last Win32 error. Requires the failing call to have set it (SetLastError).</summary>
    public static Win32Exception LastError(string message)
    {
        return new Win32Exception(
            Marshal.GetLastPInvokeError(),
            message);
    }
}
