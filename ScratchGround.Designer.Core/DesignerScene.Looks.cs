using ScratchGround;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Project;
using ScratchGround.Designer.Shell;
using ScratchGround.Designer.Widgets;

namespace ScratchGround.Designer;

// The looks an element has while it is hovered or pressed: another piece when it is painted, otherwise another fill.
internal sealed partial class DesignerScene
{
    private static readonly (string State, string Picture, string Choice)[] PickerButtons =
    [
        (string.Empty, "painted-piece", PaintedButtonId),
        (PointerLooks.Hover, "hover-piece", "btn-hov"),
        (PointerLooks.Pressed, "pressed-piece", "btn-prs"),
    ];

    private static readonly (string State, string Editor)[] LookFills = [(PointerLooks.Hover, "hover-color"), (PointerLooks.Pressed, "pressed-color")];

    // Said once for each scene.
    private readonly HashSet<string> warnedOfPointer = new(StringComparer.Ordinal);

    private static string LookName(string state) => state == PointerLooks.Hover ? "Hover" : "Pressed";

    private void ToggleLook(string state, string action)
    {
        if (SceneDocumentMutations.FindNodeByPath(document, selectedNodePath) is not { } selected)
        {
            return;
        }

        if (PointerLooks.Of(selected, state) is not null)
        {
            popups.Close();
            MutateSelected(node => PointerLooks.With(node, state, null));
        }
        else if (selected.Painted is not null)
        {
            // Nothing changes until a piece is picked.
            OpenPiecePicker(state, action);
        }
        else
        {
            DrawColorSpec color = state == PointerLooks.Hover ? new(0.24f, 0.44f, 0.78f) : new(0.12f, 0.24f, 0.48f);
            MutateSelected(node => PointerLooks.With(node, state,
                new NodeStateOverride(PointerLooks.When(state), Background: new BackgroundSpec(color, node.Background?.Radius ?? 6f))));
        }
    }

    private void DescribeInspectorLooks(UiBuilder ui, SceneNode selected)
    {
        NodeStateOverride? hover = PointerLooks.Of(selected, PointerLooks.Hover), pressed = PointerLooks.Of(selected, PointerLooks.Pressed);
        using (OpenButtonRow(ui, "row-state-styles"))
        {
            DescribeToggleButton(ui, "btn-hov", "Hover", "prop-add-hover", hover is not null, 90, name: "Another look while a mouse is over it");
            DescribeToggleButton(ui, "btn-prs", "Pressed", "prop-add-press", pressed is not null, 90, name: "Another look while it is held down");
        }

        foreach ((NodeStateOverride? look, string id, string editor) in new[] { (hover, "hover", "hover-color"), (pressed, "pressed", "pressed-color") })
        {
            string state = id == "hover" ? PointerLooks.Hover : PointerLooks.Pressed;
            if (look?.Painted is { } painted && selected.Painted is not null)
            {
                using (OpenFieldRow(ui, $"row-{id}-piece", LookName(state), PieceTileHeight))
                {
                    if (projectPieces.Find(painted) is { } found)
                    {
                        DescribePieceTile(ui, $"{id}-piece", found.Source.Painted, found.Piece, $"painted-pick:{state}", "Pick another piece");
                    }
                    else
                    {
                        DescribeIconButton(ui, $"{id}-piece", DesignerIcon.Droplet, $"{painted.Piece} isn't in this project's styles", $"painted-pick:{state}", "Pick a piece", grow: true);
                    }
                }
            }
            else if (look?.Background is { } fill)
            {
                DescribeColorRow(ui, $"row-{id}-fill", $"{LookName(state)} fill", editor, fill.Color.ToDrawColor());
            }
        }

        if ((hover ?? pressed) is not null && selected.Interaction is null)
        {
            DescribeNote(ui, "look-needs-click", "It follows the pointer in the app once Click is on.");
        }
    }

    // What a hover or press in the preview is on: the element that changes with it, when the pointer is on something inside.
    private string? PointerTarget(string? path)
    {
        for (string? at = path; !string.IsNullOrEmpty(at); at = at.LastIndexOf('/') is >= 0 and var cut ? at[..cut] : null)
        {
            if (SceneDocumentMutations.FindNodeByPath(document, at) is not { } node)
            {
                break;
            }

            if (PointerLooks.Uses(node))
            {
                return at;
            }

            if (node.Interaction is not null)
            {
                break;
            }
        }

        return path;
    }

    // A widget that got a hover or pressed look needs to be told of the pointer where it is used.
    private void PassPointerTo(WidgetDescriptor widget, SceneDocument saved)
    {
        string[] missing = [.. PointerLooks.All.Where(look => PointerLooks.UsedIn(saved, look.State)).Select(look => look.Parameter)];
        bool Missing(SceneNode node) => node.Widget is { AcceptsId: true } use && use.MethodName == widget.MethodName &&
            use.DeclaringType.Split('.')[^1] == widget.DeclaringTypeName.Split('.')[^1] && missing.Any(name => use.Arguments?.ContainsKey(name) != true);
        bool Any(SceneNode node) => Missing(node) || node.Children.Any(Any);
        SceneNode Pass(SceneNode node)
        {
            node = node.Children.Count == 0 ? node : node with { Children = [.. node.Children.Select(Pass)] };
            if (!Missing(node))
            {
                return node;
            }

            var arguments = new Dictionary<string, string>(node.Widget!.Arguments ?? new Dictionary<string, string>(), StringComparer.Ordinal);
            foreach ((string state, string parameter) in PointerLooks.All)
            {
                if (missing.Contains(parameter))
                {
                    arguments.TryAdd(parameter, state);
                }
            }

            return node with { Widget = node.Widget with { Arguments = arguments } };
        }

        if (document.RootNodes.Any(Any) || document.Overlays.Any(overlay => Any(overlay.Root)))
        {
            CommitDocument(document with
            {
                RootNodes = [.. document.RootNodes.Select(Pass)],
                Overlays = [.. document.Overlays.Select(overlay => overlay with { Root = Pass(overlay.Root) })]
            });
        }
    }

    // A window the Designer writes hears the pointer itself; one written by hand has to pass it on.
    private void WarnOfUnheardPointer(SceneDocument saved)
    {
        if (projectWorkspace is null || saved.TargetKind == ViewTargetKind.Window || !PointerLooks.UsedIn(saved) || !warnedOfPointer.Add(saved.Name))
        {
            return;
        }

        try
        {
            if (PaintingSetup.SourceFiles(projectWorkspace.ProjectDirectory).Any(file => !file.EndsWith(".Designer.cs", StringComparison.OrdinalIgnoreCase) &&
                File.ReadAllText(file).Contains("TrackPointer(", StringComparison.Ordinal)))
            {
                return;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }

        Notify("Hover and pressed looks need the pointer: return the scene's TrackPointer(input) from OnInput where the app shows it.");
    }
}
