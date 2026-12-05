namespace ScratchGround.Browser;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        BrowserLaunchOptions options = BrowserLaunchOptions.Parse(args);
        using var window = new BrowserWindow(options);
        return window.Run();
    }
}
