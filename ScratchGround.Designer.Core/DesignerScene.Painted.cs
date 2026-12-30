using ScratchGround;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Project;
using ScratchGround.Designer.Shell;
using ScratchGround.Designer.Style;
using ScratchGround.Style;

namespace ScratchGround.Designer;

// The Inspector's Painted choice: a piece from one of the project's styles, picked from a popup of what they look like.
// The scene keeps the style's and the piece's names; saving it writes the C# class that has them (PaintedPiecesCode).
internal sealed partial class DesignerScene
{
    private const string PaintedButtonId = "tog-paint";
    private const string PickerId = "pieces";
    private const string PickerBodyId = "piece-picker-body";
    private const float PickerWidth = 348, PickerTallest = 430, PickerRowGap = 4;

    private readonly ProjectPieces projectPieces = new();
    private readonly ScrollArea pickerScroll = new(ElementAddress.Root("designer-shell").Child(ScratchGround.Kit.KitPopups.CardId).Child(PickerBodyId));
    // Each button that opens the popup, by the state it is for ("" for the element's own look).
    private readonly Dictionary<string, DrawRect> pickerButtons = new(StringComparer.Ordinal);
    private string pickerState = string.Empty;
    // The press that closed the popup was on this button, so its lift doesn't open it again.
    private string? pickerPressClosed;

    /// <summary>The pieces of the project's styles.</summary>
    internal ProjectPieces ProjectPieces => projectPieces;

    internal bool IsPiecePickerOpen => popups.IsOpen(PickerId);

    private void RefreshProjectPieces() =>
        projectPieces.Refresh(StyleFiles, styleStudio, pieceCanvas.PaintedFor(styleStudio), NewStylePath);

    private void NotePickerPress(UiInputEvent input)
    {
        if (input.Kind == UiInputKind.PointerDown)
        {
            pickerPressClosed = IsPiecePickerOpen ? ActionAt(input) : null;
        }
    }

    private void RememberPaintedButton(ElementFrame frame)
    {
        foreach ((string state, string picture, string choice) in PickerButtons)
        {
            // Beside the picture when there is one, otherwise the choice itself.
            if ((frame.Elements.FirstOrDefault(e => e.Id == picture) ?? frame.Elements.FirstOrDefault(e => e.Id == choice)) is { } button)
            {
                // Scrolled out of sight, the popup still opens on the screen.
                pickerButtons[state] = button.Bounds with { Y = Math.Clamp(button.Bounds.Y, 0, MathF.Max(0, shellFrameBounds.Bottom - button.Bounds.Height)) };
            }
        }
    }

    private void OpenPiecePicker(string state, string action)
    {
        if (pickerPressClosed != action && SceneDocumentMutations.FindNodeByPath(document, selectedNodePath) is not null)
        {
            editing.Blur();
            RefreshProjectPieces();
            pickerScroll.Model.ScrollTo(0);
            pickerState = state;
            popups.Open(PickerId, pickerButtons.GetValueOrDefault(state));
        }

        pickerPressClosed = null;
    }

    private bool HandlePaintedAction(string action)
    {
        if (!action.StartsWith("painted-", StringComparison.Ordinal))
        {
            return false;
        }

        SceneNode? selected = SceneDocumentMutations.FindNodeByPath(document, selectedNodePath);
        string[] parts = action.Split(':');
        switch (parts[0])
        {
            case "painted-toggle" when selected?.Painted is not null:
                popups.Close();
                // Its hover and pressed pieces only take the place of this one.
                MutateSelected(node => PointerLooks.All.Aggregate(node with { Painted = null }, (plain, look) =>
                    PointerLooks.Of(plain, look.State)?.Painted is null ? plain : PointerLooks.With(plain, look.State, null)));
                break;
            case "painted-toggle":
            case "painted-pick":
                OpenPiecePicker(parts.Length > 1 ? parts[1] : string.Empty, action);
                break;
            case "painted-use" when parts.Length == 3 && int.TryParse(parts[1], out int source) && int.TryParse(parts[2], out int piece) &&
                source >= 0 && source < projectPieces.Sources.Count && piece >= 0 && piece < projectPieces.Sources[source].Pieces.Count:
                popups.Close();
                PaintSelected(projectPieces.Sources[source], piece);
                break;
            case "painted-new":
                popups.Close();
                ActivateDockPanel(DockPanelId.Style);
                showSharedStyle = false;
                HandlePieceAction("piece-close");
                break;
            case "painted-edit" when selected?.Painted is { } painted && projectPieces.Find(painted) is { } found:
                EditPiece(found.Source, found.Piece);
                break;
        }

        pickerPressClosed = null;
        return true;
    }

    private void PaintSelected(PieceSource source, int index)
    {
        (StylePiece piece, string member) = PaintedPiecesCode.Members(source.Pieces).ElementAt(index);
        // Two names that come to the same in C# are told apart by their C# names.
        var painted = new PaintedSpec(source.Name, piece.Name);
        if (!PaintedPiecesCode.Expression(painted).EndsWith($".{member}(ui)", StringComparison.Ordinal))
        {
            painted = painted with { Piece = member };
        }

        if (pickerState.Length > 0)
        {
            string state = pickerState;
            MutateSelected(node => PointerLooks.With(node, state, new NodeStateOverride(PointerLooks.When(state), Painted: painted)));
            statusMessage = $"{LookName(state)} with {piece.Name}. Try it in Preview.";
            return;
        }

        bool cleared = false;
        MutateSelected(node =>
        {
            // A square fill would show round the outside of any other shape.
            cleared = node.Painted is null && (node.Background is not null || node.Border is not null);
            SceneNode plain = !cleared ? node : PointerLooks.All.Aggregate(node with { Background = null, Border = null }, (at, look) =>
                PointerLooks.Of(at, look.State)?.Painted is null ? PointerLooks.With(at, look.State, null) : at);
            return plain with { Painted = painted };
        });
        statusMessage = cleared ? $"Painted with {piece.Name}, in place of its fill and border." : $"Painted with {piece.Name}.";
    }

    private void EditPiece(PieceSource source, StylePiece piece)
    {
        if (source.Path is { } path && path != styleStudio.FilePath)
        {
            if (styleStudio.IsDirty)
            {
                Notify($"Save {styleStudio.DisplayName} first, or its changes are lost.", isError: true);
                return;
            }

            if (!styleStudio.TryOpen(path, out string? error))
            {
                Notify($"Couldn't open {Path.GetFileName(path)}: {error}", isError: true);
                return;
            }
        }

        ActivateDockPanel(DockPanelId.Style);
        showSharedStyle = false;
        HandlePieceAction($"piece-open:{styleStudio.Pieces.ToList().FindIndex(p => p.Name == piece.Name)}");
    }

    // A renamed piece keeps its elements in the open scene.
    private void FollowRenamedPiece(string from, string to)
    {
        if (from == to || projectPieces.Sources.FirstOrDefault(s => s.Path == styleStudio.FilePath) is not { } source)
        {
            return;
        }

        PaintedSpec? Renamed(PaintedSpec? now) => now is { Code: null } painted && painted.Style == source.Name && painted.Piece == from ? painted with { Piece = to } : now;
        SceneNode Follow(SceneNode node) => node with
        {
            Painted = Renamed(node.Painted),
            Overrides = [.. node.Overrides.Select(look => look with { Painted = Renamed(look.Painted) })],
            Children = [.. node.Children.Select(Follow)]
        };
        if (PaintedPiecesCode.In(document).Any(p => p.Code is null && p.Style == source.Name && p.Piece == from))
        {
            CommitDocument(document with
            {
                RootNodes = [.. document.RootNodes.Select(Follow)],
                Overlays = [.. document.Overlays.Select(overlay => overlay with { Root = Follow(overlay.Root) })]
            });
        }
    }

    // A saved scene names its pieces in C#, so the project gets the class that has them, and the style it comes from.
    private void SaveUsedPieces(SceneDocument saved)
    {
        if (projectWorkspace is null)
        {
            return;
        }

        PaintedSpec[] used = [.. PaintedPiecesCode.In(saved).Where(painted => painted.Code is null)];
        if (used.Length == 0)
        {
            return;
        }

        RefreshProjectPieces();
        try
        {
            foreach (PieceSource source in used.Select(painted => projectPieces.Find(painted)?.Source).OfType<PieceSource>().Distinct().ToArray())
            {
                ProjectWriter.SavePieces(projectWorkspace, source.Name, source.Pieces, source.Painted.Theme);
                if (source.Path == styleStudio.FilePath && styleStudio.IsDirty)
                {
                    SaveStyle();
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notify($"Couldn't write the painted pieces: {ex.Message}", isError: true);
            return;
        }

        AskToSetUpPainting();
    }

    // What an element is painted with: its picture, which opens the popup, and the way to edit it.
    private void DescribeInspectorPainted(UiBuilder ui, PaintedSpec painted)
    {
        if (projectPieces.Find(painted) is not { } found)
        {
            DescribeNote(ui, "painted-missing", $"{painted.Piece} isn't in this project's styles. Pick another, or turn Painted off.");
            DescribeIconButton(ui, "painted-piece", DesignerIcon.Droplet, "Pick a piece", "painted-pick", "Pick a piece", grow: true);
            return;
        }

        using (ui.OpenElement("row-painted", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
            {
                Width = ElementSize.Grow with { Shrink = true },
                Height = ElementSize.Fixed(PieceTileHeight)
            }
        }))
        {
            DescribePieceTile(ui, "painted-piece", found.Source.Painted, found.Piece, "painted-pick", "Pick another piece");
            DescribeIconButton(ui, "painted-edit", DesignerIcon.Pencil, "Edit this piece in the Style panel", "painted-edit");
        }

        DescribeSetupWarning(ui);
    }

    private void DescribePiecePicker(UiBuilder ui)
    {
        if (!IsPiecePickerOpen)
        {
            return;
        }

        IReadOnlyList<PieceSource> sources = projectPieces.Sources;
        SceneNode? selected = SceneDocumentMutations.FindNodeByPath(document, selectedNodePath);
        PaintedSpec? now = selected is null ? null : pickerState.Length == 0 ? selected.Painted : PointerLooks.Of(selected, pickerState)?.Painted;
        DrawRect button = pickerButtons.GetValueOrDefault(pickerState);
        StylePiece? picked = now is null ? null : projectPieces.Find(now)?.Piece;
        // As tall as its rows, up to the room above or below the button.
        float rows = sources.Sum(source => 26 + (source.Pieces.Count + 2) / 3 * (PieceTileHeight + PickerRowGap));
        UiViewport view = ui.Viewport;
        float room = view.IsKnown ? MathF.Max(button.Y, view.Height - button.Bottom) - ControlHeight - 40 : PickerTallest;
        using (popups.OpenCard(ui, theme.Kit, PickerWidth))
        {
            if (sources.Count == 0)
            {
                DescribeNote(ui, "piece-picker-none", "This project has no pieces yet. Draw one in the Style panel and it shows up here.");
            }
            else
            {
                using (ui.OpenElement(PickerBodyId, new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Column, Gap: PickerRowGap)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Fixed(Math.Clamp(rows, 60, MathF.Max(120, MathF.Min(room, PickerTallest))))
                    },
                    Clip = pickerScroll.Clip(horizontal: false)
                }))
                {
                    for (int s = 0; s < sources.Count; s++)
                    {
                        PieceSource source = sources[s];
                        int at = s;
                        DescribeSection(ui, $"piece-picker-{s}", source.Name.ToUpperInvariant());
                        DescribeGrid(ui, $"piece-picker-{s}", source.Pieces.Count, 3, i =>
                            DescribePieceTile(ui, $"pick-{at}-{i}", source.Painted, source.Pieces[i], $"painted-use:{at}:{i}",
                                $"Paint it with {source.Pieces[i].Name}", active: ReferenceEquals(source.Pieces[i], picked)), PieceTileHeight);
                    }
                }
            }

            DescribeIconButton(ui, "piece-picker-new", DesignerIcon.Plus, "Draw a piece in the Style panel", "painted-new", "New piece", grow: true);
        }
    }
}
