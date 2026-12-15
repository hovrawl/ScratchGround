using ScratchGround;
using ScratchGround.Browser.Ladybird.Native;

namespace ScratchGround.Browser.Ladybird;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        WindowsUiConsole.TryAttachParentConsole();

        LaunchOptions options = LaunchOptions.Parse(args);
        LadybirdRuntimeConfig runtimeConfig = LadybirdRuntimePaths.Resolve(
            explicitBridgeDllPath: options.BridgeDllPath,
            explicitLadybirdBinDir: options.LadybirdBinDir);

        using var window = new LadybirdBrowserWindow(options, runtimeConfig);
        return window.Run();
    }
}
