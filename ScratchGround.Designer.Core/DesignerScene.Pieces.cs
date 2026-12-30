using ScratchGround;
using ScratchGround.Designer.Shell;
using ScratchGround.Designer.Style;
using ScratchGround.Style;

namespace ScratchGround.Designer;

// The Style panel's pieces: painted UI of your own, drawn from points and layers (docs/style.md, "Pieces of your own").
// The panel lists them and starts new ones from templates; picking one shows its points on the canvas and its layers in
// the panel. The shared style, which pieces can follow, is the panel's other view.
internal sealed partial class DesignerScene
{
    // How close a press has to be to a handle, for a finger and for a mouse.
    private const float FingerReach = 26, MouseReach = 12;

    private const float PieceTileHeight = 84;

    private StylePieces? templates;
    private StyleTheme? templatesTheme;
    private readonly PieceCanvas pieceCanvas = new();
    private bool showSharedStyle;
    private string? openPalette;
    private PieceGrip shaping;
    private DrawPoint shapeStart;

    /// <summary>The pieces' canvas.</summary>
    internal PieceCanvas PieceCanvas => pieceCanvas;

    /// <summary>Whether the canvas shows pieces rather than the shared style's gallery.</summary>
    internal bool ShowPieces => ShowStyleStudio && !showSharedStyle;

    /// <summary>Handles an action of the pieces' panel. Returns false when it isn't one.</summary>
    private bool HandlePieceAction(string action)
    {
        if (!action.StartsWith("piece-", StringComparison.Ordinal))
        {
            return false;
        }

        string[] parts = action.Split(':', 3);
        string what = parts[0], arg = parts.ElementAtOrDefault(1) ?? string.Empty;
        _ = int.TryParse(arg, out int index);
        switch (what)
        {
            case "piece-view":
                showSharedStyle = arg == "shared";
                break;
            case "piece-start" when index >= 0 && index < PieceTemplates.All.Count:
                styleStudio.AddPiece(PieceTemplates.All[index]);
                pieceCanvas.ResetView();
                break;
            case "piece-open":
                styleStudio.SelectPiece(index);
                pieceCanvas.ResetView();
                break;
            case "piece-close":
                styleStudio.SelectPiece(-1);
                pieceCanvas.ResetView();
                break;
            case "piece-copy" when styleStudio.Piece is { } piece:
                styleStudio.AddPiece(piece);
                statusMessage = $"Copied as {styleStudio.Piece!.Name}.";
                break;
            case "piece-remove" when styleStudio.Piece is { } gone:
                styleStudio.RemovePiece();
                pieceCanvas.ResetView();
                Notify($"Removed {gone.Name}. Undo brings it back.");
                break;
            case "piece-tie-x":
                styleStudio.TiePoint(index / 2f, null);
                break;
            case "piece-tie-y":
                styleStudio.TiePoint(null, index / 2f);
                break;
            case "piece-point-add":
                styleStudio.AddPointAfter(styleStudio.PointIndex);
                break;
            case "piece-point-remove":
                if (!styleStudio.RemovePoint())
                {
                    statusMessage = "An outline needs three points.";
                }

                break;
            case "piece-layer":
                styleStudio.LayerIndex = styleStudio.LayerIndex == index ? -1 : index;
                openPalette = null;
                break;
            case "piece-layer-add" when Enum.TryParse(arg, out PieceLayerKind kind):
                styleStudio.AddLayer(kind);
                openPalette = null;
                break;
            case "piece-layer-do":
                styleStudio.ChangeLayer(arg);
                break;
            case "piece-link":
                styleStudio.ToggleLink(action["piece-link:".Length..]);
                break;
            case "piece-palette":
                openPalette = openPalette == arg ? null : arg;
                break;
            case "piece-color" when parts.Length == 3:
                styleStudio.SetColor(arg, PieceColor.To(parts[2]));
                break;
        }

        return true;
    }

    // A press on the pieces' canvas. False when there is nothing there, so it pans.
    private bool TryPressPiece(UiInputEvent input)
    {
        (PieceGrip grip, int index) = pieceCanvas.At(styleStudio, input.X, input.Y,
            input.PointerKind == UiPointerKind.Touch ? FingerReach : MouseReach);
        switch (grip)
        {
            case PieceGrip.Piece:
                // Opened when it lifts without panning.
                shaping = PieceGrip.Piece;
                pressedPiece = index;
                return false;
            case PieceGrip.None:
                shaping = PieceGrip.None;
                return false;
            case PieceGrip.Side:
                styleStudio.BeginChange();
                styleStudio.AddPointAfter(index);
                grip = PieceGrip.Point;
                break;
            case PieceGrip.Point:
                styleStudio.BeginChange();
                styleStudio.PointIndex = index;
                break;
            default:
                styleStudio.BeginChange();
                break;
        }

        StylePiece piece = styleStudio.Piece!;
        shaping = grip;
        shapeStart = grip == PieceGrip.Size ? new DrawPoint(piece.Width, piece.Height) : styleStudio.Point!.At(piece.Width, piece.Height);
        shapeScale = pieceCanvas.Scale;
        BeginGesture(PointerGesture.ShapeCandidate, input);
        return true;
    }

    private int pressedPiece = -1;
    private float shapeScale = 1;

    private bool MoveShaping(UiInputEvent input)
    {
        float dx = input.X - gestureStartX, dy = input.Y - gestureStartY;
        if (gesture == PointerGesture.ShapeCandidate)
        {
            // A tap picks a point without nudging it.
            if (MathF.Abs(dx) < PanThreshold && MathF.Abs(dy) < PanThreshold)
            {
                return false;
            }

            gesture = PointerGesture.Shaping;
        }

        int before = styleStudio.Revision;
        float x = MathF.Round(shapeStart.X + dx / shapeScale), y = MathF.Round(shapeStart.Y + dy / shapeScale);
        if (shaping == PieceGrip.Size)
        {
            styleStudio.TrySetField("piece:width", MathF.Max(8, x).ToString(System.Globalization.CultureInfo.InvariantCulture));
            styleStudio.TrySetField("piece:height", MathF.Max(8, y).ToString(System.Globalization.CultureInfo.InvariantCulture));
            statusMessage = $"{styleStudio.Piece!.Width:0} by {styleStudio.Piece.Height:0}";
        }
        else
        {
            styleStudio.MovePoint(x, y);
            statusMessage = $"{x:0} across, {y:0} down";
        }

        return styleStudio.Revision != before;
    }

    // A tap that didn't pan opens the piece it was on.
    private bool TryOpenPressedPiece()
    {
        if (!ShowPieces || shaping != PieceGrip.Piece || gesture != PointerGesture.PanCandidate)
        {
            return false;
        }

        shaping = PieceGrip.None;
        return HandlePieceAction($"piece-open:{pressedPiece}");
    }

    private void DescribePiecesView(UiBuilder ui)
    {
        if (styleStudio.Piece is not null)
        {
            DescribePieceEditor(ui);
            return;
        }

        IReadOnlyList<StylePiece> pieces = styleStudio.Pieces;
        if (pieces.Count > 0)
        {
            DescribeSection(ui, "pieces-hdr", $"PIECES ({pieces.Count})");
            StylePieces painted = pieceCanvas.PaintedFor(styleStudio);
            DescribeGrid(ui, "pieces", pieces.Count, 3, i =>
                DescribePieceTile(ui, $"piece-{i}", painted, pieces[i], $"piece-open:{i}", $"Edit {pieces[i].Name}"), PieceTileHeight);
        }

        DescribeSection(ui, "pieces-start-hdr", pieces.Count > 0 ? "ADD ANOTHER" : "START FROM");
        // Shown in this style's colours, as they will be once added.
        if (templates is null || templatesTheme != styleStudio.Document.Theme)
        {
            (templates, templatesTheme) = (new StylePieces(PieceTemplates.All, styleStudio.Document.Theme), styleStudio.Document.Theme);
        }

        DescribeGrid(ui, "pieces-start", PieceTemplates.All.Count, 3, i =>
            DescribePieceTile(ui, $"start-{i}", templates, PieceTemplates.All[i], $"piece-start:{i}",
                $"Start a piece from the {PieceTemplates.All[i].Name.ToLowerInvariant()} template"), PieceTileHeight);
        if (pieces.Count == 0)
        {
            DescribeNote(ui, "pieces-note", "A piece is a shape with paint in layers. Your app puts one behind any element, at any size.");
        }
    }

    /// <summary>A button that shows a piece as it looks, over its name.</summary>
    private void DescribePieceTile(UiBuilder ui, string id, StylePieces pieces, StylePiece piece, string action, string name, bool active = false)
    {
        using (ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column, 2, 4)
            {
                Width = ElementSize.Grow with { Min = 24, Shrink = true },
                Height = ElementSize.Grow,
                AlignX = ElementAlign.Center,
            },
            Background = new ElementBackground(theme.GalleryBackdrop, ButtonRadius),
            Border = new ElementBorder(active ? AccentBorder : ControlBorder, active ? 2 : 1, ButtonRadius),
            Interaction = new ElementInteraction(action, ButtonRadius),
            PaintAspects = [new DesignerButtonName(name)]
        }))
        {
            using (ui.OpenElement("picture", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Grow },
                PaintAspects = [new DesignerPieceAspect(pieces, piece, shellPixelScale)]
            })) { }

            DescribeButtonLabel(ui, piece.Name, Foreground);
        }
    }

    // Rows of equal cells; the last row is filled out so its cells are as wide as the others.
    private void DescribeGrid(UiBuilder ui, string id, int count, int columns, Action<int> cell, float height = 0)
    {
        for (int row = 0; row * columns < count; row++)
        {
            using (ui.OpenElement($"{id}-{row}", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
                {
                    Width = ElementSize.Grow with { Shrink = true },
                    Height = ElementSize.Fixed(height > 0 ? height : ControlHeight),
                }
            }))
            {
                for (int i = row * columns; i < (row + 1) * columns; i++)
                {
                    if (i < count)
                    {
                        cell(i);
                        continue;
                    }

                    using (ui.OpenElement($"gap-{i}", new ElementOptions
                    {
                        Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fixed(1) }
                    })) { }
                }
            }
        }
    }

    private void DescribePieceEditor(UiBuilder ui)
    {
        StylePiece piece = styleStudio.Piece!;
        using (OpenButtonRow(ui, "piece-top"))
        {
            DescribeIconButton(ui, "back", DesignerIcon.StepBack, "Back to every piece", "piece-close");
            DescribeField(ui, "name", StyleFieldPrefix + "piece:name");
            DescribeIconButton(ui, "copy", DesignerIcon.Copy, "Copy this piece", "piece-copy");
            DescribeIconButton(ui, "remove", DesignerIcon.Trash, "Remove this piece", "piece-remove", fill: DangerSurface);
        }

        DescribePieceNumbers(ui, "size", "piece:");
        if (styleStudio.Point is { } point)
        {
            DescribeSection(ui, "piece-point-hdr", $"POINT {styleStudio.PointIndex + 1} OF {piece.Points.Count}");
            DescribeTie(ui, "tie-x", "Tied to", ["Left", "Middle", "Right"], "piece-tie-x", point.AnchorX);
            DescribeTie(ui, "tie-y", "and", ["Top", "Middle", "Bottom"], "piece-tie-y", point.AnchorY);
            DescribePieceNumbers(ui, "point", "point:");
            using (OpenButtonRow(ui, "piece-point-do"))
            {
                DescribeIconButton(ui, "add", DesignerIcon.Plus, "Add a point after this one", "piece-point-add", "Point", grow: true);
                DescribeIconButton(ui, "remove", DesignerIcon.Trash, "Remove this point", "piece-point-remove", "Remove", grow: true);
            }
        }
        else
        {
            DescribeNote(ui, "piece-point-note", "Drag a point to shape it. Tap one to round it or choose what it's tied to.");
        }

        DescribeSection(ui, "piece-layers-hdr", $"LAYERS ({piece.Layers.Count}), TOP FIRST");
        for (int i = piece.Layers.Count - 1; i >= 0; i--)
        {
            PieceLayer layer = piece.Layers[i];
            string colors = StyleStudio.ColorText(layer.Color) +
                (layer.Kind == PieceLayerKind.Gradient && layer.Color2 is { } second ? $" to {StyleStudio.ColorText(second)}" : string.Empty);
            DescribeListRow(ui, $"piece-layer-{i}", StyleStudio.LayerName(layer.Kind), $"piece-layer:{i}", styleStudio.LayerIndex == i,
                layer.Hidden == true ? "hidden" : colors, name: "Change this layer");
            if (styleStudio.LayerIndex == i)
            {
                DescribeLayerEditor(ui, layer);
            }
        }

        DescribeSection(ui, "piece-add-hdr", "ADD A LAYER");
        PieceLayerKind[] kinds = Enum.GetValues<PieceLayerKind>();
        DescribeGrid(ui, "piece-add", kinds.Length, 3, i =>
            DescribeSmallButton(ui, $"add-{kinds[i]}", StyleStudio.LayerName(kinds[i]), $"piece-layer-add:{kinds[i]}", 0,
                name: $"Add {(kinds[i] is PieceLayerKind.EdgeLight or PieceLayerKind.Outline ? "an" : "a")} {StyleStudio.LayerName(kinds[i]).ToLowerInvariant()} layer"));
    }

    private void DescribeTie(UiBuilder ui, string id, string label, string[] places, string action, float anchor)
    {
        using (OpenFieldRow(ui, id, label))
        {
            for (int i = 0; i < places.Length; i++)
            {
                DescribeToggleButton(ui, $"at-{i}", places[i], $"{action}:{i}", MathF.Abs(anchor - i / 2f) < 0.01f, 0,
                    name: $"Keep its distance from the {places[i].ToLowerInvariant()}");
            }
        }
    }

    private void DescribeLayerEditor(UiBuilder ui, PieceLayer layer)
    {
        using (OpenButtonRow(ui, "piece-layer-do"))
        {
            DescribeIconButton(ui, "up", DesignerIcon.ArrowUp, "Move it up", "piece-layer-do:up", grow: true);
            DescribeIconButton(ui, "down", DesignerIcon.ArrowDown, "Move it down", "piece-layer-do:down", grow: true);
            DescribeIconButton(ui, "hide", DesignerIcon.Eye, layer.Hidden == true ? "Show it" : "Hide it", "piece-layer-do:hide",
                active: layer.Hidden == true, grow: true);
            DescribeIconButton(ui, "copy", DesignerIcon.Copy, "Copy it", "piece-layer-do:copy", grow: true);
            DescribeIconButton(ui, "remove", DesignerIcon.Trash, "Remove it", "piece-layer-do:remove", grow: true);
        }

        DescribePieceColor(ui, "color", layer.Kind == PieceLayerKind.Gradient ? "Top" : "Colour");
        if (layer.Kind == PieceLayerKind.Gradient)
        {
            DescribePieceColor(ui, "color2", "Bottom");
        }

        DescribePieceNumbers(ui, "layer", "layer:");
    }

    // A colour's field, with its swatch opening the shared style's colours to follow one of them.
    private void DescribePieceColor(UiBuilder ui, string which, string label)
    {
        if (styleStudio.ColorOf(which) is not { } color)
        {
            return;
        }

        StyleTheme shared = styleStudio.Document.Theme;
        using (OpenFieldRow(ui, $"piece-{which}", label))
        {
            DescribeField(ui, "inp", $"{StyleFieldPrefix}layer:{which}");
            DescribeSwatch(ui, "swatch", color.Resolve(shared), $"piece-palette:{which}", "Follow a shared colour", openPalette == which);
        }

        if (openPalette != which)
        {
            return;
        }

        // Each role's light, base and dark in a column of its own, the outline last.
        string[] links = [.. new[] { "light", "base", "dark" }.SelectMany(tone => PieceColor.Links.Where(l => l.EndsWith("." + tone, StringComparison.Ordinal))), "outline"];
        DescribeGrid(ui, $"piece-{which}-shared", links.Length, StyleStudio.Roles.Length, i =>
            DescribeSwatch(ui, $"to-{i}", PieceColor.To(links[i]).Resolve(shared), $"piece-color:{which}:{links[i]}",
                StyleStudio.ColorName(links[i]), color.Link == links[i], grow: true));
    }

    private void DescribeSwatch(UiBuilder ui, string id, DrawColor color, string action, string name, bool picked, bool grow = false)
    {
        using (ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout { Width = grow ? ElementSize.Grow : ElementSize.Fixed(ControlHeight), Height = ElementSize.Grow },
            Background = new ElementBackground(color, ButtonRadius),
            Border = new ElementBorder(picked ? AccentBorder : ControlBorder, picked ? 3 : 1, ButtonRadius),
            Interaction = new ElementInteraction(action, ButtonRadius),
            PaintAspects = [new DesignerButtonName(name)]
        })) { }
    }

    private void DescribePieceNumbers(UiBuilder ui, string id, string prefix)
    {
        foreach (StyleStudio.PieceField field in styleStudio.PieceFields().Where(f => f.Id.StartsWith(prefix, StringComparison.Ordinal)))
        {
            using (OpenFieldRow(ui, $"piece-{id}-{field.Id}", field.Label))
            {
                (float fraction, float zero) = styleStudio.SliderPosition(field.Id);
                DescribeSlider(ui, "slider", field.Id, fraction, zero);
                DescribeField(ui, "inp", StyleFieldPrefix + field.Id, SliderFieldWidth);
                if (field.Link is not null)
                {
                    bool follows = styleStudio.LinkOf(field.Id) is not null;
                    DescribeIconButton(ui, "link", DesignerIcon.Droplet, follows ? "Follows the shared style" : "Follow the shared style",
                        $"piece-link:{field.Id}", active: follows);
                }
            }
        }
    }
}
