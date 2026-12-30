using ScratchGround;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Project;
using ScratchGround.Designer.Shell;
using ScratchGround.Kit;

namespace ScratchGround.Designer;

// A painted scene needs its project to reference ScratchGround.Style and its host to draw what that paints. The
// Inspector says so while either is missing, saving the scene asks once, and the dialog lists the files it would change
// before it changes any.
internal sealed partial class DesignerScene
{
    private const string SetupDialogId = "painting-setup";
    private PaintingSetup? setupOffer;
    private (ProjectWorkspace Project, PaintingSetup Setup)? knownSetup;
    // The project asked about on a save, so the next save doesn't ask again.
    private string? askedToSetUp;

    /// <summary>What the dialog is offering to change, or null while it is closed.</summary>
    internal PaintingSetup? SetupOffer => setupOffer;

    // Worked out once for each time the project is read.
    private PaintingSetup? CurrentSetup()
    {
        if (projectWorkspace is not { } project)
        {
            return null;
        }

        if (knownSetup is not { } known || !ReferenceEquals(known.Project, project))
        {
            try
            {
                known = (project, PaintingSetup.For(project));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                known = (project, new PaintingSetup([], []));
            }

            knownSetup = known;
        }

        return known.Setup;
    }

    // After a painted scene or widget is written into its project.
    private void AskToSetUpPainting()
    {
        if (projectWorkspace is { } project && askedToSetUp != project.ProjectDirectory && CurrentSetup() is { Ready: false } setup)
        {
            askedToSetUp = project.ProjectDirectory;
            OpenSetup(setup);
        }
    }

    private void OpenSetup(PaintingSetup setup)
    {
        editing.Blur();
        popups.Close();
        setupOffer = setup;
    }

    private bool HandleSetupAction(string action)
    {
        switch (action)
        {
            case "painting-setup":
                // Read again, since the files may have changed since the project was.
                knownSetup = null;
                if (CurrentSetup() is { Ready: false } setup)
                {
                    OpenSetup(setup);
                }

                return true;
            case "painting-setup-later":
                setupOffer = null;
                return true;
            case "painting-setup-add" when setupOffer is { } offer:
                setupOffer = null;
                try
                {
                    offer.Apply();
                    RefreshProject();
                    Notify(offer.ByHand.Count == 0
                        ? $"{projectWorkspace?.ProjectName} draws painted pieces now."
                        : "Changed what the Designer can. The rest is listed under Painted in the Inspector.");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    knownSetup = null;
                    Notify($"Couldn't change the project: {ex.Message}", isError: true);
                }

                return true;
            default:
                return false;
        }
    }

    // While the dialog is up only its buttons work, and Escape closes it.
    private bool HandleSetupInput(UiInputEvent input)
    {
        if (setupOffer is null)
        {
            return false;
        }

        if (input is { Kind: UiInputKind.KeyDown, Key: UiKey.Escape })
        {
            setupOffer = null;
        }

        return true;
    }

    // Under a painted element, while the project can't draw it.
    private void DescribeSetupWarning(UiBuilder ui)
    {
        if (CurrentSetup() is not { Ready: false } setup)
        {
            return;
        }

        DescribeNote(ui, "painted-setup-note", $"{projectWorkspace!.ProjectName} isn't set up to draw painted pieces yet, so this won't show in the app.");
        DescribeIconButton(ui, "painted-setup", DesignerIcon.Plus, "See what's missing and add it to the project", "painting-setup",
            setup.Edits.Count > 0 ? "Set it up" : "What's missing", grow: true);
    }

    private void DescribeSetupDialog(UiBuilder ui)
    {
        if (setupOffer is not { } setup || projectWorkspace is not { } project)
        {
            return;
        }

        KitTheme kit = theme.Kit;
        bool offer = setup.Edits.Count > 0;
        using (KitDialog.Open(ui, kit, 440, shellViewportWidth > 0 ? shellViewportWidth : shellFrameBounds.Width, ui.Viewport.BottomInset, SetupDialogId))
        {
            KitText.Paragraph(ui, "heading", offer ? $"Set up {project.ProjectName} for painted pieces?" : $"{project.ProjectName} can't draw painted pieces yet",
                kit.Type.Heading, kit.Foreground);
            if (offer)
            {
                KitText.Paragraph(ui, "why", "It can't draw them yet. The Designer can change these files for you:", kit.Type.Body, kit.Foreground);
                for (int i = 0; i < setup.Edits.Count; i++)
                {
                    SetupEdit edit = setup.Edits[i];
                    KitText.Paragraph(ui, $"edit-{i}", $"•  {Path.GetRelativePath(project.ProjectDirectory, edit.Path).Replace('\\', '/')}: {edit.What}",
                        kit.Type.Body, kit.Foreground);
                }
            }

            if (setup.ByHand.Count > 0)
            {
                KitText.Paragraph(ui, "by-hand", offer ? "And this is left for you:" : "This is left for you, outside what the Designer can change:",
                    kit.Type.Body, kit.Foreground);
                for (int i = 0; i < setup.ByHand.Count; i++)
                {
                    KitText.Paragraph(ui, $"hand-{i}", $"•  {setup.ByHand[i]}", kit.Type.Body, kit.Muted);
                }
            }

            using (KitDialog.OpenButtons(ui))
            {
                KitText.Spacer(ui);
                DescribeSmallButton(ui, "later", offer ? "Not now" : "OK", "painting-setup-later", 96, beside: true);
                if (offer)
                {
                    DescribeSmallButton(ui, "add", "Add it", "painting-setup-add", 96, AccentFill, beside: true);
                }
            }
        }
    }
}
