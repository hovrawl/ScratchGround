using System.Runtime.CompilerServices;

namespace ScratchGround.Testing.Browser.Tests;

/// <summary>The published apps these tests open.</summary>
internal static class Apps
{
    internal static BrowserOptions Demo => new(Published("testing-app"), "app");

    internal static BrowserOptions Designer => new(Published("testing-designer"), "designer");

    private static string Published(string name, [CallerFilePath] string file = "") =>
        Path.Combine(Path.GetDirectoryName(file)!, "..", "artifacts", name, "wwwroot");
}
