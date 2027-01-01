using System.Runtime.InteropServices.JavaScript;

namespace ScratchGround.Automation;

/// <summary>Puts a running app within reach of tests and tools. For debug and test builds only.</summary>
public static partial class UiAutomation
{
    /// <summary>The environment variable that tells an app outside a browser which tool to connect to.</summary>
    internal const string ConnectionVariable = "SCRATCHGROUND_AUTOMATION";

    private const string ModuleName = "ScratchGround.Automation";
    private const string ModuleUrl = "../_content/ScratchGround.Automation/automation.js";

    /// <summary>
    /// Lets tests and tools read and use an app. Call it once: for a canvas after <c>MountAsync</c>, for a window in
    /// <c>OnStarted</c>.
    /// </summary>
    /// <remarks>
    /// <para>In a browser, the page's own scripts can then read the canvas, which is how browser tests find elements in
    /// it.</para>
    /// <para>If a tool on this computer asked for it, the app also connects to that tool, which can then read it, take
    /// pictures of it and give it input. The tool says where in the <c>SCRATCHGROUND_AUTOMATION</c> environment variable, or
    /// in a page's address as <c>?scratchground=...</c>. With neither, nothing is opened. An app only ever connects to its
    /// own computer.</para>
    /// </remarks>
    /// <param name="app">The app's canvas or window.</param>
    /// <returns>A task that completes when the app can be read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="app"/> is null.</exception>
    public static async Task AttachAsync(IUiAutomationHost app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var session = new AutomationSession(app);
        string? connection;
        if (OperatingSystem.IsBrowser())
        {
            await JSHost.ImportAsync(ModuleName, ModuleUrl);
            Attach(app.AutomationName, session.Read);
            connection = Connection();
        }
        else
        {
            connection = Environment.GetEnvironmentVariable(ConnectionVariable);
        }

        if (AutomationLink.TryParse(connection, out AutomationLink? link))
        {
            // It runs for as long as the tool does. The app doesn't wait for it, and does without it if it fails.
            _ = link.RunAsync(session);
        }
    }

    internal static string? PagePicture(string canvasId) => Picture(canvasId);

    [JSImport("attach", ModuleName)]
    private static partial void Attach(string name,
        [JSMarshalAs<JSType.Function<JSType.String, JSType.String>>] Func<string, string> ask);

    [JSImport("connection", ModuleName)]
    private static partial string? Connection();

    [JSImport("picture", ModuleName)]
    private static partial string? Picture(string canvasId);
}
