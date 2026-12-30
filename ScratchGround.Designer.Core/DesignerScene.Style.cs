using ScratchGround;
using ScratchGround.Designer.Preview;
using ScratchGround.Designer.Shell;
using ScratchGround.Designer.Style;
using ScratchGround.Style;

namespace ScratchGround.Designer;

// The Style Studio: a dock panel that edits a painted style's theme (ScratchGround.Style, docs/style.md), with the
// viewport showing every kind of frame the style makes, repainted as the theme changes. The panel opens and saves
// .sgstyle.json files; the bake command (ScratchGround.Style.Bake) turns a saved file into the atlas an app draws.
internal sealed partial class DesignerScene
{
    private const string StyleFieldPrefix = "style:";

    private readonly StyleStudio styleStudio = new();
    private readonly StyleStudioGallery styleGallery = new();
    private IReadOnlyList<string> styleFiles = [];
    private string? styleFilesFolder;
    private float shellPixelScale = 1;

    /// <summary>The style being edited in the Style Studio.</summary>
    internal StyleStudio StyleStudio => styleStudio;

    /// <summary>The Style Studio's canvas.</summary>
    internal StyleStudioGallery StyleGallery => styleGallery;

    /// <summary>Whether the Style Studio's panel is showing, so the viewport shows its gallery.</summary>
    internal bool ShowStyleStudio => IsDockPanelActive(DockPanelId.Style);

    /// <summary>The style files the panel lists: the open project's folder and, above it, its repository.</summary>
    internal IReadOnlyList<string> StyleFiles
    {
        get
        {
            string? folder = StyleSearchRoot();
            if (!string.Equals(folder, styleFilesFolder, StringComparison.Ordinal))
            {
                styleFilesFolder = folder;
                styleFiles = StyleStudio.FindStyleFiles(folder);
            }

            return styleFiles;
        }
    }

    /// <summary>Where a new style is saved: beside the open project, named after it.</summary>
    internal string? NewStylePath => projectWorkspace is null
        ? null
        : Path.Combine(projectWorkspace.ProjectDirectory, projectWorkspace.ProjectName + ".sgstyle.json");

    // A project usually sits in a repository whose content folder holds the style (the Adventurers Guild keeps it in
    // content/ui), so the search starts at the repository's root when there is one above the project.
    private string? StyleSearchRoot()
    {
        string? folder = projectWorkspace?.ProjectDirectory;
        for (string? up = folder; up is not null; up = Path.GetDirectoryName(up))
        {
            if (Directory.Exists(Path.Combine(up, ".git")) || File.Exists(Path.Combine(up, ".git")))
            {
                return up;
            }
        }

        return folder;
    }

    private void RememberPixelScale(UiViewport viewport) =>
        shellPixelScale = viewport.IsKnown && viewport.Scale > 0 && float.IsFinite(viewport.Scale) ? viewport.Scale : 1;

    private ElementFrame ComposeStyleStudio(ElementFrame withEditors) =>
        styleGallery.ComposeIntoViewport(withEditors, Preview.PreviewComposer.ViewportElementId, styleStudio, shellPixelScale);

    private void SyncStyleFields()
    {
        foreach (string id in StyleStudio.FieldIds())
        {
            editing.SyncValue(StyleFieldPrefix + id, styleStudio.FieldText(id));
        }
    }

    /// <summary>Applies a typed Style Studio field. Returns false when the field isn't one of the studio's.</summary>
    private bool ApplyStyleField(string fieldId, string rawValue)
    {
        if (!fieldId.StartsWith(StyleFieldPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        string id = fieldId[StyleFieldPrefix.Length..];
        if (!styleStudio.TrySetField(id, rawValue))
        {
            statusMessage = id.StartsWith("color:", StringComparison.Ordinal) || id == "outline"
                ? $"'{rawValue}' isn't a colour; type it as #RRGGBB."
                : $"'{rawValue}' isn't a number.";
        }

        return true;
    }

    /// <summary>Handles a Style Studio action. Returns false when the action isn't one of the studio's.</summary>
    private bool HandleStyleAction(string action)
    {
        if (action == "style-toggle")
        {
            ToggleDockPanel(DockPanelId.Style);
            return true;
        }

        if (action == "style-new")
        {
            styleStudio.New();
            statusMessage = "New style from the storybook starter.";
            return true;
        }

        if (action == "style-save")
        {
            SaveStyle();
            return true;
        }

        if (action == "style-rescan")
        {
            styleFilesFolder = null;
            Notify($"Found {StyleFiles.Count} style file(s).");
            return true;
        }

        if (action.StartsWith("style-open:", StringComparison.Ordinal))
        {
            if (int.TryParse(action["style-open:".Length..], out int index) && index >= 0 && index < StyleFiles.Count)
            {
                string path = StyleFiles[index];
                if (styleStudio.TryOpen(path, out string? error))
                {
                    Notify($"Opened {Path.GetFileName(path)}.");
                }
                else
                {
                    Notify($"Couldn't open {Path.GetFileName(path)}: {error}", isError: true);
                }
            }

            return true;
        }

        if (action.StartsWith("style-role:", StringComparison.Ordinal))
        {
            if (Enum.TryParse(action["style-role:".Length..], out StyleRole role))
            {
                styleStudio.SelectedRole = role;
            }

            return true;
        }

        if (action.StartsWith("style-nudge:", StringComparison.Ordinal))
        {
            string[] parts = action["style-nudge:".Length..].Split(':');
            if (parts.Length == 2 && int.TryParse(parts[1], out int steps))
            {
                styleStudio.Nudge(parts[0], steps);
            }

            return true;
        }

        return false;
    }

    private void SaveStyle()
    {
        string? target = styleStudio.FilePath ?? NewStylePath;
        if (target is null)
        {
            Notify("Open a project first, so a new style has a folder to go in.", isError: true);
            return;
        }

        try
        {
            string written = styleStudio.Save(target);
            styleFilesFolder = null;
            Notify($"Saved {Path.GetFileName(written)}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notify($"Couldn't save the style: {ex.Message}", isError: true);
        }
    }

    private static string ShortRoleName(StyleRole role) => role switch
    {
        StyleRole.NeutralDark => "Dark",
        StyleRole.AccentGreen => "Green",
        _ => role.ToString(),
    };

    private void DescribeStyleStudioPanel(UiBuilder ui)
    {
        using (ui.OpenElement("style-file", new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fixed(18) },
            Text = new ElementText(styleStudio.DisplayName + (styleStudio.IsDirty ? " (changed)" : string.Empty), BodyStyle, Foreground)
        })) { }

        using (ui.OpenElement("style-file-row", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4) { Width = ElementSize.Grow, Height = ElementSize.Fixed(ControlHeight) }
        }))
        {
            DescribeIconButton(ui, "style-new", DesignerIcon.Plus, "New style from the starter", "style-new", "New", grow: true);
            DescribeIconButton(ui, "style-save", DesignerIcon.Save, "Save the style file", "style-save", "Save",
                fill: styleStudio.IsDirty ? AccentFill : null, grow: true);
            DescribeIconButton(ui, "style-rescan", DesignerIcon.Folder, "Look for style files again", "style-rescan", "Find", grow: true);
        }

        IReadOnlyList<string> files = StyleFiles;
        if (files.Count > 0)
        {
            DescribeStyleHeading(ui, "style-files-hdr", $"STYLE FILES ({files.Count})");
            string root = styleFilesFolder ?? string.Empty;
            for (int i = 0; i < files.Count && i < 8; i++)
            {
                bool open = string.Equals(files[i], styleStudio.FilePath, StringComparison.Ordinal);
                string shown = root.Length > 0 ? Path.GetRelativePath(root, files[i]).Replace('\\', '/') : Path.GetFileName(files[i]);
                DescribeToggleButton(ui, $"style-file-{i}", shown, $"style-open:{i}", open, 280, name: "Open this style");
            }
        }

        DescribeStyleHeading(ui, "style-roles-hdr", "COLOURS");
        for (int row = 0; row < 2; row++)
        {
            using (ui.OpenElement($"style-roles-{row}", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Gap: 4) { Width = ElementSize.Grow, Height = ElementSize.Fixed(ControlHeight) }
            }))
            {
                foreach (StyleRole role in StyleStudio.Roles.Skip(row * 4).Take(4))
                {
                    DescribeToggleButton(ui, $"style-role-{role}", ShortRoleName(role), $"style-role:{role}",
                        styleStudio.SelectedRole == role, 62, name: $"Edit the {role} colours");
                }
            }
        }

        StyleRoleColors colors = styleStudio.Document.Theme.Palette[styleStudio.SelectedRole];
        using (ui.OpenElement("style-swatches", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4) { Width = ElementSize.Grow, Height = ElementSize.Fixed(14) }
        }))
        {
            foreach ((string tone, DrawColor color) in new[] { ("light", colors.Light), ("base", colors.Base), ("dark", colors.Dark) })
            {
                using (ui.OpenElement($"style-swatch-{tone}", new ElementOptions
                {
                    Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Grow },
                    Background = new ElementBackground(color, 3)
                })) { }
            }
        }

        DescribeEditorRow(ui, "style-row-light", "Light", StyleFieldPrefix + StyleStudio.ColorField(styleStudio.SelectedRole, "light"));
        DescribeEditorRow(ui, "style-row-base", "Base", StyleFieldPrefix + StyleStudio.ColorField(styleStudio.SelectedRole, "base"));
        DescribeEditorRow(ui, "style-row-dark", "Dark", StyleFieldPrefix + StyleStudio.ColorField(styleStudio.SelectedRole, "dark"));
        DescribeEditorRow(ui, "style-row-outline", "Outline", StyleFieldPrefix + "outline");

        DescribeStyleHeading(ui, "style-shape-hdr", "SHAPE, LIGHT AND SIZES");
        foreach ((string id, string label, _, _) in StyleStudio.NumberFields)
        {
            DescribeStyleNumberRow(ui, id, label);
        }
    }

    private void DescribeStyleHeading(UiBuilder ui, string id, string text)
    {
        using (ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fixed(18) },
            Text = new ElementText(text, HeadingStyle, Muted)
        })) { }
    }

    private void DescribeStyleNumberRow(UiBuilder ui, string id, string label)
    {
        using (ui.OpenElement($"style-num-{id}", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight),
                AlignY = ElementAlign.Center
            }
        }))
        {
            using (ui.OpenElement("lbl", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Fixed(82), Height = ElementSize.Fit },
                Text = new ElementText(label, BodyStyle, Muted)
            })) { }

            string editorId = StyleFieldPrefix + id;
            using (ui.OpenElement("inp", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Padding: 4) { Width = ElementSize.Grow, Height = ElementSize.Grow },
                Background = new ElementBackground(InputSurface, 4),
                Border = new ElementBorder(editing.FocusedEditorId == editorId ? AccentBorder : ControlBorder, 1, 4),
                EditableText = editing.Snapshot(editorId),
                Interaction = new ElementInteraction($"{DesignerEditing.ActionPrefix}{editorId}", 4)
            })) { }

            DescribeIconButton(ui, "down", DesignerIcon.Minus, $"Less {label.ToLowerInvariant()}", $"style-nudge:{id}:-1");
            DescribeIconButton(ui, "up", DesignerIcon.Plus, $"More {label.ToLowerInvariant()}", $"style-nudge:{id}:1");
        }
    }
}
