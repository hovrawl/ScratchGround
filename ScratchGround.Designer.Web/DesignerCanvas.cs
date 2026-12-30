using System.Text.Json;
using System.Text.Json.Serialization;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Persistence;
using ScratchGround.Designer.Shell;
using ScratchGround.Designer.Web.Agent;
using ScratchGround.Designer.Web.GitHub;
using ScratchGround.Kit;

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

    private const string CommitAction = "web-commit";
    private const string OpenGitHubAction = "web-open-github";
    private const string OpenAgentAction = "web-open-agent";

    private readonly DesignerScene scene;
    private const string LastSourceKey = "last-project-source";

    private readonly GitHubSource gitHub = new();
    private readonly AgentSource agent = new();
    private readonly bool apple;
    private int autosaveRevision;
    private bool busy;
    private bool sendingToAgent;
    private bool sendToAgentAgain;

    internal DesignerCanvas(string canvasId)
        : base(new BrowserUiHostOptions(canvasId)
        {
            AspectRenderer = DesignerScene.AspectRenderer,
        })
    {
        Directory.CreateDirectory(WorkFolder);
        apple = WebFiles.IsApple();
        scene = new DesignerScene(
            moveWindowByDips: null,
            clipboard: Host.Clipboard,
            startOnWelcomeScreen: true,
            recentProjectsFilePath: Path.Combine(WorkFolder, ".designer", "recent-projects.json"),
            windowControls: false,
            shellActions: [new DesignerShellAction("Commit…", CommitAction, DesignerIcon.Commit)],
            openProjectActions:
            [
                new DesignerShellAction("Open from GitHub", OpenGitHubAction, DesignerIcon.Commit),
                new DesignerShellAction("Open from the Designer agent", OpenAgentAction, DesignerIcon.Devices)
            ]);
        scene.TouchSizes = WebFiles.IsTouchFirst();
        scene.ThemePreference = Enum.TryParse(WebFiles.ThemeGet(), out KitThemePreference chosen) ? chosen : KitThemePreference.System;
        scene.ThemePreferenceChanged += choice => WebFiles.ThemeSet(choice.ToString());
        // The browser's copy sends back only text files, so an atlas baked here would never reach the project. The
        // app bakes its atlas from the saved style file instead (the bake command in its build).
        scene.StyleStudio.BakeOnSave = false;
        WebDialogs.Opening = () =>
        {
            scene.EndBusy();
            Host.Invalidate();
        };
        scene.SourceFileSaved += savedPath =>
        {
            // A code file saved in an agent project goes straight on to the agent's machine, like a saved scene.
            if (agent.IsOpen)
            {
                _ = SendSourceToAgentAsync();
            }
        };
        agent.Changed += (message, reload) =>
        {
            if (reload && scene.ProjectWorkspace is not null)
            {
                scene.Activate("project-refresh");
            }

            scene.ShowStatus(message);
            Host.Invalidate();
        };
    }

    /// <summary>Reopens work kept in browser storage from an earlier visit: a GitHub project with its uncommitted
    /// changes, or else an unsaved scene.</summary>
    internal async Task RestoreWorkingCopyAsync()
    {
        try
        {
            await RestoreAsync();
        }
        finally
        {
            scene.EndBusy();
            Host.Invalidate();
        }
    }

    private async Task RestoreAsync()
    {
        string lastSource = await WebFiles.StoreGetAsync(LastSourceKey);
        if (lastSource == "agent")
        {
            if (await agent.RestoreAsync(Progress) is { } agentProject && OpenFromAgent(agentProject))
            {
                scene.ShowStatus($"Reconnected to the agent: {agent.Describe()}.");
            }
            else
            {
                scene.Notify("The Designer agent from last time isn't answering. Open Project to connect again.", isError: true);
            }

            Host.Invalidate();
            return;
        }

        try
        {
            if (await gitHub.RestoreAsync(Progress) is { } project)
            {
                OpenFromGitHub(project);
                scene.ShowStatus(gitHub.PendingChanges == 0
                    ? $"Reopened {gitHub.Describe()}."
                    : $"Reopened {gitHub.Describe()} with {gitHub.PendingChanges} uncommitted file(s).");
                Host.Invalidate();
                return;
            }
        }
        catch (Exception ex)
        {
            scene.Notify($"Couldn't reopen the GitHub project: {ex.Message}", isError: true);
        }

        try
        {
            string stored = await WebFiles.StoreGetAsync(WorkingCopyKey);
            if (stored.Length == 0 || JsonSerializer.Deserialize(stored, WebJson.Default.StoredScene) is not { } copy)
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
            scene.Notify($"Couldn't restore earlier work: {ex.Message}", isError: true);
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

            case "file-save" when agent.IsOpen && scene.ProjectWorkspace is not null:
                // Through the agent, Save writes the scene into the project and straight on to its machine.
                scene.Activate("project-save");
                Run(async () => scene.ShowStatus(await agent.SendChangesAsync()));
                break;

            case "project-save" when agent.IsOpen:
                scene.Activate("project-save");
                Run(async () => scene.ShowStatus(await agent.SendChangesAsync()));
                break;

            case "file-save" when gitHub.IsOpen && scene.ProjectWorkspace is not null:
                // In a GitHub project, Save writes the scene back into the project's files here; nothing is
                // committed until Commit.
                scene.Activate("project-save");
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

            case OpenGitHubAction:
                Run(() => OpenProjectAsync("github"));
                break;

            case OpenAgentAction:
                Run(() => OpenProjectAsync("agent"));
                break;

            case "project-open":
                Run(() => OpenProjectAsync());
                break;

            case "widgets-scan-project":
                scene.ShowStatus("Open a project from GitHub to scan its widgets.");
                break;

            case CommitAction when agent.IsOpen:
                scene.ShowStatus("Through the agent, Save writes to its machine; commit there with git.");
                break;

            case CommitAction:
                Run(async () => scene.ShowStatus(await gitHub.CommitAsync(Progress)));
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

    protected override void DisposeApplicationResources()
    {
        agent.Dispose();
        scene.Dispose();
    }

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

    // A repository copied from GitHub has no .git folder, so the Style Studio is told where its root is to find style
    // files kept outside the project's folder.
    private bool OpenFromGitHub(string project)
    {
        scene.RepositoryRoot = gitHub.RepositoryRoot;
        return scene.OpenProject(project);
    }

    private bool OpenFromAgent(string project)
    {
        scene.RepositoryRoot = null;
        return scene.OpenProject(project);
    }

    // From the project panel this asks where the project is; the welcome screen's buttons say already.
    private async Task OpenProjectAsync(string? knownSource = null)
    {
        string source = knownSource ?? await WebDialogs.ChooseAsync("Open a project", "Where is the project?",
            JsonSerializer.Serialize(new[]
            {
                new PickItem("github", "From GitHub", "Pick a repository, branch and project. Save keeps changes here; Commit sends them."),
                new PickItem("agent", "From the Designer agent", "A project on your computer or another machine running the agent. Save writes straight to it.")
            }, GitHubSessionJson.Default.PickItemArray),
            await WebFiles.StoreGetAsync(LastSourceKey) is { Length: > 0 } last ? last : "github");
        if (source == "github" && await gitHub.PickAndOpenAsync(Progress) is { } repositoryProject &&
            OpenFromGitHub(repositoryProject))
        {
            await WebFiles.StorePutAsync(LastSourceKey, "github");
            scene.ShowStatus($"Opened {gitHub.Describe()}. Save writes into the project here; Commit sends it to GitHub.");
        }
        else if (source == "agent" && await agent.PickAndOpenAsync(Progress) is { } agentProject &&
                 OpenFromAgent(agentProject))
        {
            await WebFiles.StorePutAsync(LastSourceKey, "agent");
            scene.ShowStatus($"Opened {agent.Describe()}. Save writes straight to the agent's machine.");
        }
    }

    // Progress comes from blocking work (reading a repository, reopening a project), so it shows as the loader; the
    // work's end takes it down (Run, or the restore at start).
    private void Progress(string message)
    {
        scene.ShowBusy(message);
        Host.Invalidate();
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
        if (agent.IsOpen)
        {
            return;
        }

        if (gitHub.IsOpen)
        {
            int projectRevision = ++autosaveRevision;
            _ = RememberProjectChangesAsync(projectRevision);
            return;
        }

        if (!scene.IsDirty || !scene.HasOpenScene)
        {
            return;
        }

        int revision = ++autosaveRevision;
        _ = AutosaveAsync(revision);
    }

    private async Task RememberProjectChangesAsync(int revision)
    {
        await Task.Delay(AutosaveDelay);
        if (revision == autosaveRevision)
        {
            await gitHub.RememberChangesAsync();
        }
    }

    private async Task AutosaveAsync(int revision)
    {
        await Task.Delay(AutosaveDelay);
        if (revision != autosaveRevision || !scene.IsDirty)
        {
            return;
        }

        string name = scene.CurrentFilePath is { } current ? Path.GetFileName(current) : $"{scene.Document.Name}.sgscene.json";
        var copy = new StoredScene(name, SceneJsonSerializer.Serialize(scene.Document));
        await WebFiles.StorePutAsync(WorkingCopyKey, JsonSerializer.Serialize(copy, WebJson.Default.StoredScene));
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
            scene.Notify($"That didn't work: {ex.Message}", isError: true);
        }
        finally
        {
            busy = false;
            scene.EndBusy();
            Host.Invalidate();
        }
    }

    // Saves can come faster than the agent answers; one send runs at a time, and a save during it sends again after.
    private async Task SendSourceToAgentAsync()
    {
        if (sendingToAgent)
        {
            sendToAgentAgain = true;
            return;
        }

        sendingToAgent = true;
        try
        {
            do
            {
                sendToAgentAgain = false;
                string sent = await agent.SendChangesAsync();
                scene.ShowStatus(sent);
                Host.Invalidate();
            }
            while (sendToAgentAgain);
        }
        catch (Exception ex)
        {
            scene.Notify($"Saved here, but sending it to the agent didn't work: {ex.Message}", isError: true);
            Host.Invalidate();
        }
        finally
        {
            sendingToAgent = false;
        }
    }

    private static string WorkPath(string fileName) =>
        Path.Combine(WorkFolder, Path.GetFileName(fileName) is { Length: > 0 } safe ? safe : "scene.sgscene.json");

}

internal sealed record PickedFile(string Name, string Text);

internal sealed record StoredScene(string Name, string Json);

[JsonSerializable(typeof(PickedFile))]
[JsonSerializable(typeof(StoredScene))]
internal sealed partial class WebJson : JsonSerializerContext;
