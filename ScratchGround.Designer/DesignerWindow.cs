using ScratchGround;
using ScratchGround.Designer.Persistence;
using ScratchGround.Kit;

namespace ScratchGround.Designer;

internal sealed class DesignerWindow : WindowsUiWindow
{
    private const float InitialWindowWidthDips = 1280;
    private const float InitialWindowHeightDips = 780;

    private static readonly WindowsUiFileDialogFilter[] SceneFilters =
    [
        new("ScratchGround Scene (*.sgscene.json)", "*.sgscene.json"),
        new("JSON files (*.json)", "*.json")
    ];

    private static readonly WindowsUiFileDialogFilter[] CSharpFilters =
    [
        new("C# source files (*.cs)", "*.cs")
    ];

    private static readonly WindowsUiFileDialogFilter[] ProjectFilters =
    [
        new("C# project or source (*.csproj;*.cs)", "*.csproj;*.cs"),
        new("All files (*.*)", "*.*")
    ];

    private readonly KitWindowState windowState;
    private readonly DesignerScene scene;
    private uint inputDpi = 96;

    internal DesignerWindow() : this(CreateInitialConfiguration())
    {
    }

    private DesignerWindow(InitialConfiguration configuration) : base(configuration.Options)
    {
        windowState = new KitWindowState(configuration.Bounds, configuration.Dpi);
        scene = new DesignerScene(MoveWindowByDips, clipboard: new WindowsTextClipboard(), startOnWelcomeScreen: true);
        KitSettingsStore<DesignerSettings> settings = DesignerSettings.OpenStore();
        scene.ThemePreference = settings.Load().Theme;
        scene.ThemePreferenceChanged += choice => SaveTheme(settings, choice);
    }

    private void SaveTheme(KitSettingsStore<DesignerSettings> settings, KitThemePreference choice)
    {
        try
        {
            settings.Save(settings.Load() with { Theme = choice });
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            scene.Notify($"The theme is changed, but it couldn't be saved for next time: {problem.Message}", isError: true);
        }
    }

#if UI_AUTOMATION
    protected override void OnStarted() => _ = ScratchGround.Automation.UiAutomation.AttachAsync(this);

#endif
    protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout) =>
        scene.Describe(ui, windowState.IsMaximized, layout);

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

            case "file-open":
                scene.LoadFromFile(Host.ShowOpenFileDialog("Open ScratchGround Scene", SceneFilters));
                break;

            case "file-save":
                if (!string.IsNullOrWhiteSpace(scene.CurrentFilePath))
                {
                    scene.SaveToFile(scene.CurrentFilePath);
                }
                else
                {
                    scene.SaveToFile(Host.ShowSaveFileDialog(
                        "Save ScratchGround Scene",
                        SceneFilters,
                        $"{scene.Document.Name}.sgscene.json",
                        "json"));
                }
                break;

            case "file-save-as":
                scene.SaveToFile(Host.ShowSaveFileDialog(
                    "Save ScratchGround Scene As",
                    SceneFilters,
                    $"{scene.Document.Name}.sgscene.json",
                    "json"));
                break;

            case "export-cs":
                scene.ExportCSharpToFile(Host.ShowSaveFileDialog(
                    "Export C# Scene",
                    CSharpFilters,
                    $"{scene.Document.Name}Scene.cs",
                    "cs"));
                break;

            case "widgets-scan-project":
                scene.ScanWidgetsFromPath(Host.ShowOpenFileDialog(
                    "Select Project (.csproj) or Source File to Scan [UiWidget] Methods",
                    ProjectFilters));
                break;

            case "project-open":
                scene.OpenProject(Host.ShowOpenFileDialog(
                    "Open ScratchGround Project (.csproj)",
                    ProjectFilters));
                break;

            default:
                scene.Activate(action);
                break;
        }
    }

    protected override bool IsTextEditorFocused() => scene.HasFocusedTextEditor;

    protected override bool HasActiveAnimations() => scene.HasActiveAnimations;

    protected override bool OnInput(WindowsUiInputEvent input)
    {
        if (input.Dpi != 0)
        {
            inputDpi = input.Dpi;
        }

        return DesignerInput.FromWindows(input) is { } coreInput && scene.HandleInput(coreInput);
    }

    protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds) =>
        scene.AdvanceAnimations(elapsedSeconds, deltaSeconds);

    protected override ElementFrame PresentFrame(ElementFrame arrangedFrame) =>
        scene.PresentFrame(arrangedFrame);

    protected override void DisposeApplicationResources() => scene.Dispose();

    // The engine drags the window in DIPs; the window moves in pixels at the DPI the drag's input was read with.
    private bool MoveWindowByDips(float deltaX, float deltaY)
    {
        if (windowState.IsMaximized)
        {
            return false;
        }

        return windowState.MoveByPixels(
            DesignerInput.ToPixels(deltaX, inputDpi), DesignerInput.ToPixels(deltaY, inputDpi), Host.SetBounds);
    }

    private void ToggleMaximize()
    {
        ScreenPixelRect bounds = windowState.CurrentBounds;
        WindowsMonitorInfo target = WindowsUiHost.MonitorAt(
            bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
        windowState.ToggleMaximize(target, Host.SetBounds);
    }

    private static InitialConfiguration CreateInitialConfiguration()
    {
        WindowsMonitorInfo monitor = WindowsUiHost.CursorMonitor;
        PixelSize initialSize = WindowsUiGeometry.ToPixels(
            InitialWindowWidthDips, InitialWindowHeightDips, monitor.Dpi);
        ScreenPixelRect initialBounds = WindowsUiGeometry.CenteredWithin(monitor.WorkArea, initialSize);
        return new InitialConfiguration(
            new WindowsUiHostOptions("ScratchGround Designer", initialBounds, topmost: false, showInTaskbar: true)
            {
                AspectRenderer = DesignerScene.AspectRenderer,
            },
            initialBounds,
            monitor.Dpi);
    }

    private readonly record struct InitialConfiguration(WindowsUiHostOptions Options, ScreenPixelRect Bounds, uint Dpi);
}
