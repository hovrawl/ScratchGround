using System.Runtime.InteropServices.JavaScript;

namespace ScratchGround.Automation;

/// <summary>Puts a running app within reach of tests and tools. For debug and test builds only.</summary>
public static partial class UiAutomation
{
    private const string ModuleName = "ScratchGround.Automation";
    private const string ModuleUrl = "../_content/ScratchGround.Automation/automation.js";

    /// <summary>
    /// Lets the page's own scripts read a mounted canvas, which is how browser tests find elements in it. Call it once,
    /// after <c>MountAsync</c>.
    /// </summary>
    /// <param name="app">The app's canvas.</param>
    /// <returns>A task that completes when the app can be read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="app"/> is null.</exception>
    /// <exception cref="PlatformNotSupportedException">The app isn't running in a browser.</exception>
    public static async Task AttachAsync(IUiAutomationHost app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (!OperatingSystem.IsBrowser())
        {
            throw new PlatformNotSupportedException("UiAutomation.AttachAsync is for apps in a browser.");
        }

        await JSHost.ImportAsync(ModuleName, ModuleUrl);
        Attach(app.AutomationName, new AutomationSession(app).Answer);
    }

    [JSImport("attach", ModuleName)]
    private static partial void Attach(string name,
        [JSMarshalAs<JSType.Function<JSType.String, JSType.String>>] Func<string, string> ask);
}
