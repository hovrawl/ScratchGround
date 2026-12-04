using ScratchGround;
using ScratchGround.Visualiser.Analysis;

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
        using var scene = new VisualiserScene(analysisSession, new WindowsTextClipboard(), (deltaX, deltaY) =>
        {
            if (windowState.IsMaximized)
            {
                return false;
            }

            return windowState.MoveByPixels(deltaX, deltaY, uiHost.SetBounds);
        });
        WindowsUiFileDialogFilter[] sourceFilters =
        [
            new("C# projects and solutions", "*.csproj;*.sln;*.slnx"),
            new("C# project files", "*.csproj"),
            new("Solution files", "*.sln;*.slnx")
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

                default:
                    scene.Activate(action);
                    break;
            }
        }, callbacks);
    }
}