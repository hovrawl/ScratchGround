using ScratchGround;
using ScratchGround.Visualiser.Analysis;
using ScratchGround.Visualiser.Runtime;

namespace ScratchGround.Visualiser;

internal static class Program
{
    private const float InitialWindowWidthDips = 1120;
    private const float InitialWindowHeightDips = 720;

    [STAThread]
    private static int Main()
    {
        WindowsMonitorInfo monitor = WindowsUiHost.CursorMonitor;
        PixelSize initialSize = WindowsUiGeometry.ToPixels(
            InitialWindowWidthDips, InitialWindowHeightDips, monitor.Dpi);
        ScreenPixelRect initialBounds = WindowsUiGeometry.CenteredWithin(monitor.WorkArea, initialSize);
        var windowState = new WindowState(initialBounds, monitor.Dpi);
        using var uiHost = new WindowsUiHost(new WindowsUiHostOptions(
            "CodeVis", initialBounds, topmost: false, showInTaskbar: true));
        using var analysisSession = new AnalysisSession(new RoslynAnalysisBackend());
        using var runtimeSession = new RuntimeSession();
        using var scene = new VisualiserScene(analysisSession, new WindowsTextClipboard(), (deltaX, deltaY) =>
        {
            if (windowState.IsMaximized)
            {
                return false;
            }

            return windowState.MoveByPixels(deltaX, deltaY, uiHost.SetBounds);
        }, runtimeSession: runtimeSession);
        WindowsUiFileDialogFilter[] sourceFilters =
        [
            new("C# projects and solutions", "*.csproj;*.sln;*.slnx"),
            new("C# project files", "*.csproj"),
            new("Solution files", "*.sln;*.slnx")
        ];
        WindowsUiFileDialogFilter[] adapterFilters = [new("Debugger executable", "*.exe")];
        WindowsUiFileDialogFilter[] targetFilters =
        [
            new("Prebuilt .NET application", "*.dll;*.exe"),
            new("Managed assemblies", "*.dll"),
            new("Application executables", "*.exe")
        ];
        var callbacks = new WindowsUiHostCallbacks
        {
            HasFocusedTextEditor = () => scene.HasFocusedTextEditor,
            Input = scene.HandleInput,
            HasActiveAnimations = () => scene.HasActiveAnimations,
            AdvanceAnimations = scene.AdvanceAnimations,
            PresentFrame = scene.PresentFrame
        };

        return uiHost.Run(layout => scene.Describe(windowState.IsMaximized, (ITextEditorLayout)layout), element =>
        {
            string? action = element.Options.Interaction?.Action;
            switch (action)
            {
                case "close":
                    uiHost.Close();
                    break;

                case "minimize":
                    uiHost.Minimize();
                    break;

                case "maximize":
                    ScreenPixelRect bounds = windowState.CurrentBounds;
                    WindowsMonitorInfo target = WindowsUiHost.MonitorAt(
                        bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
                    windowState.ToggleMaximize(target, uiHost.SetBounds);
                    break;

                case "pick-source-file":
                    scene.AcceptPickerSelection(
                        uiHost.ShowOpenFileDialog("Open C# project or solution", sourceFilters), isFolder: false);
                    break;

                case "pick-source-folder":
                    scene.AcceptPickerSelection(uiHost.ShowFolderDialog("Choose a source workspace folder"),
                        isFolder: true);
                    break;

                case "pick-debugger-adapter":
                    scene.SetDebuggerAdapterPath(uiHost.ShowOpenFileDialog(
                        "Select the external netcoredbg executable", adapterFilters));
                    break;

                case "pick-runtime-target":
                    scene.SetRuntimeTargetPath(uiHost.ShowOpenFileDialog(
                        "Select an already-built .NET target", targetFilters));
                    break;

                default:
                    scene.Activate(action);
                    break;
            }
        }, callbacks);
    }
}