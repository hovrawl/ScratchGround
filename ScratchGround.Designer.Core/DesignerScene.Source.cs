using ScratchGround;
using ScratchGround.Designer.Source;

namespace ScratchGround.Designer;

// Light code editing: the Source panel lists the project's C# files, one opens in a code editor in place of the
// preview, a syntax check runs a moment after typing stops, and Save writes the file and reloads the project so the
// preview shows the change. Nothing is compiled.
internal sealed partial class DesignerScene
{
    internal const string SourceEditorId = "source-editor";
    internal const string SourceFilterId = "source-filter";

    // Files listed in the panel at once; the filter narrows a longer list.
    private const int SourceListRows = 14;
    private const int SourceProblemRows = 8;
    private const double SourceCheckDelaySeconds = 0.5;

    private IReadOnlyList<string> sourceFiles = [];
    private string? sourceFilesDirectory;
    private string sourceFilter = string.Empty;
    private string? sourceRelativePath;
    private SourceFileText? sourceLoaded;
    private string sourceSavedText = string.Empty;
    private IReadOnlyList<SourceProblem> sourceProblems = [];
    private bool sourceEditorShown;
    private bool sourceCheckPending;
    private double? sourceCheckClock;

    /// <summary>Raised after a source file is written, with its full path, so a shell can send it on (the web
    /// client sends it to the agent's machine).</summary>
    internal event Action<string>? SourceFileSaved;

    internal string? OpenSourcePath => sourceRelativePath;

    internal string? OpenSourceFullPath => sourceRelativePath is { } relative && projectWorkspace is not null
        ? Path.GetFullPath(Path.Combine(projectWorkspace.ProjectDirectory, relative))
        : null;

    internal bool IsSourceDirty => sourceRelativePath is not null &&
        !string.Equals(editing.Text(SourceEditorId), sourceSavedText, StringComparison.Ordinal);

    internal bool ShowSourceEditor => sourceEditorShown && sourceRelativePath is not null && !showWelcomeScreen;

    internal bool ShowSourcePanel => IsDockPanelActive(DockPanelId.Source);

    internal IReadOnlyList<SourceProblem> SourceProblems => sourceProblems;

    internal IReadOnlyList<string> ListedSourceFiles => EnsureSourceFiles();

    /// <summary>Opens a project file, given relative to the project folder, in the code editor.</summary>
    internal bool OpenSourceFile(string relativePath)
    {
        if (projectWorkspace is null)
        {
            statusMessage = "Open a project to edit its code.";
            return false;
        }

        if (string.Equals(relativePath, sourceRelativePath, StringComparison.Ordinal))
        {
            sourceEditorShown = true;
            return true;
        }

        if (IsSourceDirty)
        {
            statusMessage = $"Save or revert '{Path.GetFileName(sourceRelativePath)}' before opening another file.";
            sourceEditorShown = true;
            return false;
        }

        string fullPath = Path.GetFullPath(Path.Combine(projectWorkspace.ProjectDirectory, relativePath));
        string root = Path.GetFullPath(projectWorkspace.ProjectDirectory);
        if (!fullPath.StartsWith(root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar,
                StringComparison.Ordinal) || !File.Exists(fullPath))
        {
            statusMessage = $"'{relativePath}' isn't a file in this project.";
            return false;
        }

        if (new FileInfo(fullPath).Length > Source.SourceFiles.MaxFileBytes)
        {
            statusMessage = $"'{Path.GetFileName(relativePath)}' is over {Source.SourceFiles.MaxFileBytes / 1024} KB, too big to edit here.";
            return false;
        }

        try
        {
            sourceLoaded = SourceFileText.Read(fullPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            statusMessage = $"Couldn't read '{relativePath}': {ex.Message}";
            return false;
        }

        sourceRelativePath = relativePath;
        sourceSavedText = sourceLoaded.Text;
        editing.OpenDocument(SourceEditorId, sourceLoaded.Text);
        sourceProblems = Source.SourceFiles.Check(sourceLoaded.Text, relativePath);
        sourceCheckPending = false;
        sourceEditorShown = true;
        statusMessage = $"Editing '{relativePath}'.";
        return true;
    }

    /// <summary>Writes the open file, then reloads the project so the preview reads the change.</summary>
    internal bool SaveSourceFile()
    {
        if (OpenSourceFullPath is not { } fullPath || sourceLoaded is null)
        {
            return false;
        }

        string text = editing.Text(SourceEditorId);
        try
        {
            File.WriteAllBytes(fullPath, sourceLoaded.Encode(text));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            statusMessage = $"Couldn't save '{sourceRelativePath}': {ex.Message}";
            return false;
        }

        string saved = sourceRelativePath!;
        sourceSavedText = text;
        CheckSourceNow();
        RefreshProject();
        statusMessage = sourceProblems.Count == 0
            ? $"Saved '{saved}'."
            : $"Saved '{saved}' with {sourceProblems.Count} syntax error(s).";
        SourceFileSaved?.Invoke(fullPath);
        return true;
    }

    /// <summary>Throws away unsaved edits and shows the file as it is on disk.</summary>
    internal void RevertSourceFile()
    {
        if (OpenSourceFullPath is not { } fullPath || !File.Exists(fullPath))
        {
            return;
        }

        sourceLoaded = SourceFileText.Read(fullPath);
        sourceSavedText = sourceLoaded.Text;
        editing.OpenDocument(SourceEditorId, sourceLoaded.Text);
        CheckSourceNow();
        statusMessage = $"Reverted '{sourceRelativePath}'.";
    }

    internal void CloseSourceFile(bool discardChanges = false)
    {
        if (IsSourceDirty && !discardChanges)
        {
            statusMessage = $"'{Path.GetFileName(sourceRelativePath)}' has unsaved changes. Save or revert it first.";
            return;
        }

        editing.Close(SourceEditorId);
        sourceRelativePath = null;
        sourceLoaded = null;
        sourceSavedText = string.Empty;
        sourceProblems = [];
        sourceCheckPending = false;
        sourceEditorShown = false;
    }

    // After the project reloads (a refresh, or the agent saying a file changed), show the new text when the open
    // file has no unsaved edits, and say so when it has.
    private void SyncSourceWithDisk()
    {
        if (sourceRelativePath is null || OpenSourceFullPath is not { } fullPath)
        {
            return;
        }

        if (!File.Exists(fullPath))
        {
            statusMessage = $"'{sourceRelativePath}' was deleted on disk; Save writes it back.";
            return;
        }

        SourceFileText onDisk = SourceFileText.Read(fullPath);
        if (string.Equals(onDisk.Text, sourceSavedText, StringComparison.Ordinal))
        {
            return;
        }

        if (IsSourceDirty)
        {
            statusMessage = $"'{sourceRelativePath}' changed on disk. Save keeps your version, Revert takes the new one.";
            return;
        }

        int caret = editing.CaretIndex(SourceEditorId);
        sourceLoaded = onDisk;
        sourceSavedText = onDisk.Text;
        bool focused = editing.FocusedEditorId == SourceEditorId;
        editing.OpenDocument(SourceEditorId, onDisk.Text);
        if (focused)
        {
            editing.Reveal(SourceEditorId, caret);
        }

        CheckSourceNow();
    }

    private void SourceEdited()
    {
        sourceCheckPending = true;
        sourceCheckClock = null;
    }

    private void CheckSourceNow()
    {
        sourceProblems = sourceRelativePath is null
            ? []
            : Source.SourceFiles.Check(editing.Text(SourceEditorId), sourceRelativePath);
        sourceCheckPending = false;
    }

    // Runs the syntax check once typing has paused for a moment. Driven from AdvanceAnimations, which the host calls
    // every frame while HasActiveAnimations is true.
    private void AdvanceSourceCheck(double elapsedSeconds)
    {
        if (!sourceCheckPending)
        {
            return;
        }

        if (sourceCheckClock is not { } started || !double.IsFinite(elapsedSeconds) || elapsedSeconds < started)
        {
            sourceCheckClock = elapsedSeconds;
            return;
        }

        if (elapsedSeconds - started >= SourceCheckDelaySeconds)
        {
            CheckSourceNow();
        }
    }

    private IReadOnlyList<string> EnsureSourceFiles()
    {
        string? directory = projectWorkspace?.ProjectDirectory;
        if (directory is null)
        {
            sourceFiles = [];
            sourceFilesDirectory = null;
        }
        else if (!string.Equals(directory, sourceFilesDirectory, StringComparison.Ordinal))
        {
            sourceFiles = Source.SourceFiles.List(directory);
            sourceFilesDirectory = directory;
        }

        return sourceFiles;
    }

    private bool TryActivateSource(string action)
    {
        if (action.StartsWith("source-open:", StringComparison.Ordinal))
        {
            OpenSourceFile(action["source-open:".Length..]);
            return true;
        }

        if (action.StartsWith("source-goto:", StringComparison.Ordinal))
        {
            if (int.TryParse(action["source-goto:".Length..], out int index) && index >= 0 && index < sourceProblems.Count)
            {
                sourceEditorShown = true;
                editing.Reveal(SourceEditorId, sourceProblems[index].Position);
            }

            return true;
        }

        switch (action)
        {
            case "source-save":
                SaveSourceFile();
                return true;
            case "source-revert":
                RevertSourceFile();
                return true;
            case "source-close":
                CloseSourceFile();
                return true;
            case "source-show":
                sourceEditorShown = sourceRelativePath is not null;
                return true;
            case "source-hide":
                sourceEditorShown = false;
                editing.Blur();
                return true;
            case "source-rescan":
                sourceFilesDirectory = null;
                int count = EnsureSourceFiles().Count;
                statusMessage = $"Found {count} C# file(s).";
                return true;
            default:
                return false;
        }
    }

    private void DescribeSourcePanel(UiBuilder ui)
    {
        if (projectWorkspace is null)
        {
            using (ui.OpenElement("source-none", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fit },
                Text = new ElementText("Open a project to edit its C# files.", SmallStyle, Muted)
            })) { }
            return;
        }

        if (sourceRelativePath is { } open)
        {
            using (ui.OpenElement("source-open-name", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fixed(18) },
                Clip = new ElementClip(Horizontal: true, Vertical: false),
                Text = new ElementText(IsSourceDirty ? $"{open} (unsaved)" : open, MonoStyle, Foreground)
            })) { }

            using (ui.OpenElement("source-open-actions", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Gap: 6) { Width = ElementSize.Grow, Height = ElementSize.Fixed(ControlHeight) }
            }))
            {
                DescribeSmallButton(ui, "btn-source-save", "Save", "source-save", 52, IsSourceDirty ? AccentFill : null);
                DescribeSmallButton(ui, "btn-source-revert", "Revert", "source-revert", 58);
                DescribeSmallButton(ui, "btn-source-view", ShowSourceEditor ? "Preview" : "Code",
                    ShowSourceEditor ? "source-hide" : "source-show", 64);
                DescribeSmallButton(ui, "btn-source-close", "Close", "source-close", 52);
            }

            DescribeSourceProblems(ui);
        }

        using (ui.OpenElement("source-files-hdr", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 6)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight),
                AlignY = ElementAlign.Center
            }
        }))
        {
            DescribeHeading(ui, "lbl", "FILES");

            DescribeSmallButton(ui, "btn-source-rescan", "Rescan", "source-rescan", 60, beside: true);
        }

        DescribeEditorRow(ui, "row-source-filter", "Find", SourceFilterId);

        IReadOnlyList<string> files = EnsureSourceFiles();
        List<string> shown = Source.SourceFiles.Filter(files, sourceFilter).Take(SourceListRows + 1).ToList();
        if (shown.Count == 0)
        {
            using (ui.OpenElement("source-empty", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(18) },
                Text = new ElementText(files.Count == 0 ? "No C# files in this project." : "No file matches.", SmallStyle, Muted)
            })) { }
            return;
        }

        for (int i = 0; i < shown.Count && i < SourceListRows; i++)
        {
            string file = shown[i];
            bool current = string.Equals(file, sourceRelativePath, StringComparison.Ordinal);
            DescribeSourceRow(ui, $"source-file-{i}", file, $"source-open:{file}", current ? AccentFill : null);
        }

        if (shown.Count > SourceListRows)
        {
            using (ui.OpenElement("source-more", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(18) },
                Text = new ElementText("More files. Type in Find to narrow the list.", SmallStyle, Muted)
            })) { }
        }
    }

    private void DescribeSourceProblems(UiBuilder ui)
    {
        string summary = sourceCheckPending
            ? "Checking…"
            : sourceProblems.Count == 0
                ? "No syntax errors."
                : $"{sourceProblems.Count} syntax error(s)";
        using (ui.OpenElement("source-problems-hdr", new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(18) },
            Text = new ElementText(summary, SmallStyle, sourceProblems.Count == 0 ? Muted : Foreground)
        })) { }

        for (int i = 0; i < sourceProblems.Count && i < SourceProblemRows; i++)
        {
            SourceProblem problem = sourceProblems[i];
            DescribeSourceRow(ui, $"source-problem-{i}", $"{problem.Line}:{problem.Column}  {problem.Message}",
                $"source-goto:{i}", OverflowFill);
        }
    }

    private void DescribeSourceRow(UiBuilder ui, string id, string label, string action, DrawColor? fill)
    {
        using (ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Padding: RowTextInset) { Width = ElementSize.Grow, Height = ElementSize.Fixed(ControlHeight) },
            Background = new ElementBackground(fill ?? ButtonSurface, 5),
            Border = new ElementBorder(ControlBorder, 1, 5),
            Clip = new ElementClip(Horizontal: true, Vertical: false),
            Text = new ElementText(label, MonoStyle, theme.On(fill ?? ButtonSurface)),
            Interaction = new ElementInteraction(action, 5)
        })) { }
    }

    // The code editor, in the centre in place of the preview: a bar with the file, the caret's place and the
    // actions, then the editor itself.
    private void DescribeSourceEditor(UiBuilder ui)
    {
        string text = editing.Text(SourceEditorId);
        (int line, int column) = Source.SourceFiles.LineColumn(text, editing.CaretIndex(SourceEditorId));
        string problems = sourceProblems.Count == 0 ? "no errors" : $"{sourceProblems.Count} error(s)";
        using (ui.OpenElement("source-bar", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Padding: 4, Gap: 6)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight + 8),
                AlignY = ElementAlign.Center
            },
            Background = new ElementBackground(ChromeSurface, 8),
            Border = new ElementBorder(PanelBorder, 1, 8),
            Clip = new ElementClip(Horizontal: true, Vertical: false)
        }))
        {
            using (ui.OpenElement("source-bar-name", new ElementOptions
            {
                Layout = new ElementLayout(Padding: 4) { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fit },
                Clip = new ElementClip(Horizontal: true, Vertical: false),
                Text = new ElementText(
                    $"{sourceRelativePath}{(IsSourceDirty ? " •" : "")}   Ln {line}, Col {column}   {problems}",
                    MonoStyle, Foreground)
            })) { }

            DescribeSmallButton(ui, "source-bar-save", "Save", "source-save", 52, IsSourceDirty ? AccentFill : null);
            DescribeSmallButton(ui, "source-bar-preview", "Preview", "source-hide", 64);
        }

        using (ui.OpenElement("source-editor-box", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column, Padding: 2) { Width = ElementSize.Grow, Height = ElementSize.Grow },
            Background = new ElementBackground(InputSurface, 8),
            Border = new ElementBorder(editing.FocusedEditorId == SourceEditorId ? AccentBorder : ControlBorder, 1, 8)
        }))
        {
            using (ui.OpenElement(SourceEditorId, new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Grow },
                EditableText = editing.Snapshot(SourceEditorId),
                Interaction = new ElementInteraction($"{DesignerEditing.ActionPrefix}{SourceEditorId}", 6)
            })) { }
        }
    }
}
