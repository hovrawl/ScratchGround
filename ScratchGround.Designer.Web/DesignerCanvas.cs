using System.Text.Json;
using System.Text.Json.Serialization;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Persistence;

namespace ScratchGround.Designer.Web;

/// <summary>
/// The browser Designer: the shared <see cref="DesignerScene"/> drawn on the page's canvas. This class is the shell,
/// the browser's counterpart of the desktop's DesignerWindow: it handles the file actions with the browser's pickers,
/// downloads and storage, and passes everything else to the scene.
/// </summary>
/// <remarks>
/// Files the engine reads and writes live in .NET's in-memory file system under <see cref="WorkFolder"/> while the
/// page is open. A scene is opened by copying the picked file there, and saved by writing it there and then handing
/// the text to the page. Unsaved work is also kept in browser storage, so a reload brings it back.
/// </remarks>
internal sealed class DesignerCanvas : BrowserUiCanvas
{
    /// <summary>The in-memory folder the engine works in.</summary>
    internal const string WorkFolder = "/work";

    private const string WorkingCopyKey = "working-copy";
    private static readonly TimeSpan AutosaveDelay = TimeSpan.FromSeconds(1.5);

    private readonly DesignerScene scene;
    private readonly bool apple;
    private int autosaveRevision;
    private bool busy;

    internal DesignerCanvas(string canvasId)
        : base(new BrowserUiHostOptions(canvasId) { ClearColor = new DrawColor(0.055f, 0.070f, 0.105f) })
    {
        Directory.CreateDirectory(WorkFolder);
        apple = WebFiles.IsApple();
        scene = new DesignerScene(
            moveWindowByDips: null,
            clipboard: Host.Clipboard,
            startOnWelcomeScreen: true,
            recentProjectsFilePath: Path.Combine(WorkFolder, ".designer", "recent-projects.json"),
            windowControls: false);
    }

    /// <summary>Reopens unsaved work kept in browser storage from an earlier visit, if there is any.</summary>
    internal async Task RestoreWorkingCopyAsync()
    {
        try
        {
            string stored = await WebFiles.StoreGetAsync(WorkingCopyKey);
            if (stored.Length == 0 || JsonSerializer.Deserialize(stored, WebJson.Default.WorkingCopy) is not { } copy)
            {
                return;
            }

            string path = WorkPath(copy.Name);
            await File.WriteAllTextAsync(path, copy.Json);
            scene.LoadFromFile(path);
            scene.MarkUnsaved();
            scene.ShowStatus($"Restored unsaved changes to '{copy.Name}' from this browser. Save to keep them in a file.");
        }
        catch (Exception ex)
        {
            scene.ShowStatus($"Couldn't restore earlier work: {ex.Message}");
        }

        Host.Invalidate();
    }

    protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout) =>
        scene.Describe(ui, isMaximized: true, layout);

    protected override void OnActivate(ArrangedElement element)
    {
        string? action = element.Options.Interaction?.Action;
        switch (action)
        {
            case "file-open":
                Run(OpenSceneAsync);
                break;

            case "file-save":
                Run(() => SaveSceneAsync(pickNewFile: false));
                break;

            case "file-save-as":
                Run(() => SaveSceneAsync(pickNewFile: true));
                break;

            case "export-cs":
                ExportCSharp();
                break;

            case "project-open":
            case "widgets-scan-project":
                scene.ShowStatus("Projects open from a GitHub repository or the Designer agent, which come next. " +
                                 "For now, open and save scenes (.sgscene.json).");
                break;

            default:
                scene.Activate(action);
                break;
        }

        AfterChange();
    }

    protected override bool IsTextEditorFocused() => scene.HasFocusedTextEditor;

    protected override bool OnInput(UiInputEvent input)
    {
        // On a Mac or iPad, Command is the shortcut key the engine reads as Control (undo, redo, copy and paste).
        if (apple && input.Meta && !input.Control)
        {
            input = input with { Control = true };
        }

        bool changed = scene.HandleInput(input);
        if (changed)
        {
            AfterChange();
        }

        return changed;
    }

    protected override bool HasActiveAnimations() => scene.HasActiveAnimations;

    protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds) =>
        scene.AdvanceAnimations(elapsedSeconds, deltaSeconds);

    protected override ElementFrame PresentFrame(ElementFrame arrangedFrame) => scene.PresentFrame(arrangedFrame);

    protected override void DisposeApplicationResources() => scene.Dispose();

    private async Task OpenSceneAsync()
    {
        string picked = await WebFiles.OpenFileAsync(".json,.sgscene.json,application/json");
        if (picked.Length == 0 || JsonSerializer.Deserialize(picked, WebJson.Default.PickedFile) is not { } file)
        {
            return;
        }

        string path = WorkPath(file.Name);
        await File.WriteAllTextAsync(path, file.Text);
        scene.LoadFromFile(path);
        if (string.Equals(scene.CurrentFilePath, path, StringComparison.Ordinal))
        {
            await WebFiles.StoreDeleteAsync(WorkingCopyKey);
        }
    }

    private async Task SaveSceneAsync(bool pickNewFile)
    {
        string name = scene.CurrentFilePath is { } current && !pickNewFile
            ? Path.GetFileName(current)
            : $"{scene.Document.Name}.sgscene.json";
        string text = SceneJsonSerializer.Serialize(scene.Document);
        string savedAs = await WebFiles.SaveAsync(name, text, pickNewFile || scene.CurrentFilePath is null);
        if (savedAs.Length == 0)
        {
            return;
        }

        // Keep the engine's own view of the file in step: the in-memory copy, the current path and the saved state.
        scene.SaveToFile(WorkPath(savedAs));
        await WebFiles.StoreDeleteAsync(WorkingCopyKey);
    }

    private void ExportCSharp()
    {
        GeneratedCodeBundle bundle = scene.GenerateCSharpBundle();
        WebFiles.Download(bundle.PrimaryFileName, bundle.PrimaryCode);
        if (bundle.CompanionCode is not null && bundle.CompanionFileName is not null)
        {
            WebFiles.Download(bundle.CompanionFileName, bundle.CompanionCode);
        }

        scene.ShowStatus(bundle.CompanionFileName is null
            ? $"Downloaded '{bundle.PrimaryFileName}'."
            : $"Downloaded '{bundle.PrimaryFileName}' and '{bundle.CompanionFileName}'.");
    }

    // Unsaved work goes to browser storage a moment after the last change, so a reload or a closed tab loses nothing.
    private void AfterChange()
    {
        if (!scene.IsDirty || !scene.HasOpenScene)
        {
            return;
        }

        int revision = ++autosaveRevision;
        _ = AutosaveAsync(revision);
    }

    private async Task AutosaveAsync(int revision)
    {
        await Task.Delay(AutosaveDelay);
        if (revision != autosaveRevision || !scene.IsDirty)
        {
            return;
        }

        string name = scene.CurrentFilePath is { } current ? Path.GetFileName(current) : $"{scene.Document.Name}.sgscene.json";
        var copy = new WorkingCopy(name, SceneJsonSerializer.Serialize(scene.Document));
        await WebFiles.StorePutAsync(WorkingCopyKey, JsonSerializer.Serialize(copy, WebJson.Default.WorkingCopy));
    }

    // The pickers and storage are asynchronous; the action that started one returns at once, and the frame is drawn
    // again when it finishes. One at a time, so a double click doesn't open two pickers.
    private async void Run(Func<Task> work)
    {
        if (busy)
        {
            return;
        }

        busy = true;
        try
        {
            await work();
        }
        catch (Exception ex)
        {
            scene.ShowStatus($"That didn't work: {ex.Message}");
        }
        finally
        {
            busy = false;
            Host.Invalidate();
        }
    }

    private static string WorkPath(string fileName) =>
        Path.Combine(WorkFolder, Path.GetFileName(fileName) is { Length: > 0 } safe ? safe : "scene.sgscene.json");

}

internal sealed record PickedFile(string Name, string Text);

internal sealed record WorkingCopy(string Name, string Json);

[JsonSerializable(typeof(PickedFile))]
[JsonSerializable(typeof(WorkingCopy))]
internal sealed partial class WebJson : JsonSerializerContext;
