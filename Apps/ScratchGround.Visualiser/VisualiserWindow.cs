using ScratchGround;
using ScratchGround.Visualiser.Analysis;
using ScratchGround.Visualiser.Runtime;

namespace ScratchGround.Visualiser;

internal sealed class VisualiserWindow : WindowsUiWindow
{
    private const float InitialWindowWidthDips = 1120;
    private const float InitialWindowHeightDips = 720;

    private static readonly WindowsUiFileDialogFilter[] SourceFilters =
    [
        new("C# projects and solutions", "*.csproj;*.sln;*.slnx"),
        new("C# project files", "*.csproj"),
        new("Solution files", "*.sln;*.slnx")
    ];

    private static readonly WindowsUiFileDialogFilter[] AdapterFilters = [new("Debugger executable", "*.exe")];

    private static readonly WindowsUiFileDialogFilter[] TargetFilters =
    [
        new("Prebuilt .NET application", "*.dll;*.exe"),
        new("Managed assemblies", "*.dll"),
        new("Application executables", "*.exe")
    ];

    private readonly List<IDisposable> ownedResources = [];
    private readonly WindowState windowState;
    private readonly VisualiserScene scene;

    internal VisualiserWindow() : this(CreateInitialConfiguration())
    {
    }

    private VisualiserWindow(InitialConfiguration configuration) : base(configuration.Options)
    {
        windowState = new WindowState(configuration.Bounds, configuration.Dpi);

        try
        {
            AnalysisSession analysisSession = Own(new AnalysisSession(new RoslynAnalysisBackend()));
            RuntimeSession runtimeSession = Own(new RuntimeSession());
            scene = Own(new VisualiserScene(
                analysisSession, new WindowsTextClipboard(), MoveWindowByPixels, runtimeSession: runtimeSession));
        }
        catch (Exception initializationException)
        {
            try
            {
                Dispose();
            }
            catch (Exception cleanupException)
            {
                throw new AggregateException(
                    "Visualiser window initialization failed and one or more resources could not be disposed.",
                    initializationException, cleanupException);
            }

            throw;
        }
    }

    private T Own<T>(T resource) where T : IDisposable
    {
        ownedResources.Add(resource);
        return resource;
    }

    private void DisposeResources()
    {
        List<Exception> failures = [];
        for (int index = ownedResources.Count - 1; index >= 0; index--)
        {
            try
            {
                ownedResources[index].Dispose();
            }
            catch (Exception exception)
            {
                failures.Add(exception);
            }
        }

        ownedResources.Clear();
        if (failures.Count > 0)
        {
            throw new AggregateException("One or more Visualiser window resources could not be disposed.", failures);
        }
    }

    protected override IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout) =>
        scene.Describe(windowState.IsMaximized, (ITextEditorLayout)layout);

    protected override void OnActivate(ArrangedElement element)
    {
        string? action = element.Options.Interaction?.Action;
        switch (action)
        {
            case "close":
                Host.Close();
                break;

            case "minimize":
                Host.Minimize();
                break;

            case "maximize":
                ToggleMaximize();
                break;

            case "pick-source-file":
                PickSourceFile();
                break;

            case "pick-source-folder":
                PickSourceFolder();
                break;

            case "pick-debugger-adapter":
                PickDebuggerAdapter();
                break;

            case "pick-runtime-target":
                PickRuntimeTarget();
                break;

            default:
                scene.Activate(action);
                break;
        }
    }

    protected override bool IsTextEditorFocused() => scene.HasFocusedTextEditor;

    protected override bool HasActiveAnimations() => scene.HasActiveAnimations;

    protected override bool OnInput(WindowsUiInputEvent input) => scene.HandleInput(input);

    protected override void AdvanceAnimations(double elapsedSeconds, double _) =>
        scene.AdvanceAnimations(elapsedSeconds);

    protected override ElementFrame PresentFrame(ElementFrame arrangedFrame) => scene.PresentFrame(arrangedFrame);

    private bool MoveWindowByPixels(int deltaX, int deltaY)
    {
        if (windowState.IsMaximized)
        {
            return false;
        }

        return windowState.MoveByPixels(deltaX, deltaY, Host.SetBounds);
    }

    private void ToggleMaximize()
    {
        ScreenPixelRect bounds = windowState.CurrentBounds;
        WindowsMonitorInfo target = WindowsUiHost.MonitorAt(
            bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
        windowState.ToggleMaximize(target, Host.SetBounds);
    }

    private void PickSourceFile() => scene.AcceptPickerSelection(
        Host.ShowOpenFileDialog("Open C# project or solution", SourceFilters), isFolder: false);

    private void PickSourceFolder() => scene.AcceptPickerSelection(
        Host.ShowFolderDialog("Choose a source workspace folder"), isFolder: true);

    private void PickDebuggerAdapter() => scene.SetDebuggerAdapterPath(Host.ShowOpenFileDialog(
        "Select the external netcoredbg executable", AdapterFilters));

    private void PickRuntimeTarget() => scene.SetRuntimeTargetPath(Host.ShowOpenFileDialog(
        "Select an already-built .NET target", TargetFilters));

    protected override void DisposeApplicationResources() => DisposeResources();

    private static InitialConfiguration CreateInitialConfiguration()
    {
        WindowsMonitorInfo monitor = WindowsUiHost.CursorMonitor;
        PixelSize initialSize = WindowsUiGeometry.ToPixels(
            InitialWindowWidthDips, InitialWindowHeightDips, monitor.Dpi);
        ScreenPixelRect initialBounds = WindowsUiGeometry.CenteredWithin(monitor.WorkArea, initialSize);
        return new InitialConfiguration(
            new WindowsUiHostOptions("CodeVis", initialBounds, topmost: false, showInTaskbar: true),
            initialBounds,
            monitor.Dpi);
    }

    private readonly record struct InitialConfiguration(WindowsUiHostOptions Options, ScreenPixelRect Bounds, uint Dpi);
}