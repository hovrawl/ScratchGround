using ScratchGround.Browser.Starling.Diagnostics;

namespace ScratchGround.Browser.Starling;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        WindowsUiConsole.TryAttachParentConsole();

        BrowserLaunchOptions options = BrowserLaunchOptions.Parse(args);
        BrowserDiagnostics.Configure(options.Verbose);
        BrowserDiagnostics.LogInfo(
            "Browser.App",
            $"Starting ScratchGround.Browser.Starling (mode={options.Mode}, url={options.ResolveStartUrl()}, verbose={options.Verbose})");

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
            {
                BrowserDiagnostics.LogError("Browser.App", $"Unhandled AppDomain exception (terminating={e.IsTerminating})", ex);
            }
            else
            {
                BrowserDiagnostics.LogError("Browser.App", $"Unhandled AppDomain error: {e.ExceptionObject}");
            }
        };

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            BrowserDiagnostics.LogError("Browser.App", "Unobserved task exception", e.Exception);
            e.SetObserved();
        };

        try
        {
            using var window = new BrowserWindow(options);
            return window.Run();
        }
        catch (Exception ex)
        {
            BrowserDiagnostics.LogError("Browser.App", "Fatal exception in BrowserWindow.Run()", ex);
            throw;
        }
    }
}
