using System.Globalization;
using ScratchGround.Style;

namespace ScratchGround.Designer.Style;

// Editing the style's own pieces: the picked piece, its picked point and layer, and the fields for each.
internal sealed partial class StyleStudio
{
    /// <summary>A number the panel shows for a layer or point: its field, name, slider range, and the shared style's
    /// number it can follow.</summary>
    internal readonly record struct PieceField(string Id, string Label, float Min, float Max, string? Link = null);

    /// <summary>What typing a layer's end as this means: all the way down.</summary>
    internal const string WholeWay = "end";

    /// <summary>The style's pieces.</summary>
    internal IReadOnlyList<StylePiece> Pieces => Document.Pieces ?? [];

    /// <summary>The picked piece's place in the list, or -1 while the list shows.</summary>
    internal int PieceIndex { get; private set; } = -1;

    /// <summary>The picked point of the piece, or -1.</summary>
    internal int PointIndex { get; set; } = -1;

    /// <summary>The picked layer of the piece, or -1.</summary>
    internal int LayerIndex { get; set; } = -1;

    /// <summary>The piece being edited, or null.</summary>
    internal StylePiece? Piece => PieceIndex >= 0 && PieceIndex < Pieces.Count ? Pieces[PieceIndex] : null;

    /// <summary>The picked point, or null.</summary>
    internal PiecePoint? Point => Piece is { } piece && PointIndex >= 0 && PointIndex < piece.Points.Count ? piece.Points[PointIndex] : null;

    /// <summary>The picked layer, or null.</summary>
    internal PieceLayer? Layer => Piece is { } piece && LayerIndex >= 0 && LayerIndex < piece.Layers.Count ? piece.Layers[LayerIndex] : null;

    /// <summary>Picks a piece to edit, or none.</summary>
    internal void SelectPiece(int index)
    {
        PieceIndex = index >= 0 && index < Pieces.Count ? index : -1;
        PointIndex = LayerIndex = -1;
    }

    /// <summary>Adds a copy of a piece under a name no other has, and picks it.</summary>
    internal void AddPiece(StylePiece piece)
    {
        Replace(Document with { Pieces = [.. Pieces, piece with { Name = FreeName(piece.Name, -1) }] });
        SelectPiece(Pieces.Count - 1);
    }

    /// <summary>Removes the picked piece.</summary>
    internal void RemovePiece()
    {
        if (Piece is not null)
        {
            IReadOnlyList<StylePiece> left = [.. Pieces.Where((_, i) => i != PieceIndex)];
            SelectPiece(-1);
            Replace(Document with { Pieces = left.Count > 0 ? left : null });
        }
    }

    private string FreeName(string name, int except)
    {
        string free = name;
        for (int n = 2; Pieces.Where((_, i) => i != except).Any(p => string.Equals(p.Name, free, StringComparison.OrdinalIgnoreCase)); n++)
        {
            free = $"{name} {n}";
        }

        return free;
    }

    private void EditPiece(Func<StylePiece, StylePiece> change)
    {
        if (Piece is not { } piece)
        {
            return;
        }

        StylePiece next = change(piece);
        if (next != piece)
        {
            Replace(Document with { Pieces = [.. Pieces.Select((p, i) => i == PieceIndex ? next : p)] });
        }
    }

    private void EditPoint(Func<PiecePoint, PiecePoint> change)
    {
        if (Point is { } point && change(point) is var next && next != point)
        {
            EditPiece(piece => piece with { Points = [.. piece.Points.Select((p, i) => i == PointIndex ? next : p)] });
        }
    }

    private void EditLayer(Func<PieceLayer, PieceLayer> change)
    {
        if (Layer is { } layer && change(layer) is var next && next != layer)
        {
            EditPiece(piece => piece with { Layers = [.. piece.Layers.Select((l, i) => i == LayerIndex ? next : l)] });
        }
    }

    /// <summary>Puts the picked point at a place in the piece's box, keeping what it is tied to.</summary>
    internal void MovePoint(float x, float y)
    {
        if (Piece is { } piece)
        {
            EditPoint(p => p with { X = Tidy(x - p.AnchorX * piece.Width), Y = Tidy(y - p.AnchorY * piece.Height) });
        }
    }

    /// <summary>Ties the picked point to somewhere else without moving it. Null leaves that way as it is.</summary>
    internal void TiePoint(float? anchorX, float? anchorY)
    {
        if (Piece is not { } piece)
        {
            return;
        }

        EditPoint(p =>
        {
            DrawPoint at = p.At(piece.Width, piece.Height);
            float ax = anchorX ?? p.AnchorX, ay = anchorY ?? p.AnchorY;
            return p with { AnchorX = ax, AnchorY = ay, X = Tidy(at.X - ax * piece.Width), Y = Tidy(at.Y - ay * piece.Height) };
        });
    }

    /// <summary>Adds a point half way along the side after a point, tied like the nearer end of that side, and picks it.</summary>
    internal void AddPointAfter(int index)
    {
        if (Piece is not { } piece || index < 0 || index >= piece.Points.Count)
        {
            return;
        }

        PiecePoint from = piece.Points[index], to = piece.Points[(index + 1) % piece.Points.Count];
        DrawPoint a = from.At(piece.Width, piece.Height), b = to.At(piece.Width, piece.Height);
        float x = (a.X + b.X) / 2, y = (a.Y + b.Y) / 2;
        // Between two ends it belongs to the middle; otherwise to whatever both ends share.
        float ax = from.AnchorX == to.AnchorX ? from.AnchorX : 0.5f, ay = from.AnchorY == to.AnchorY ? from.AnchorY : 0.5f;
        var point = new PiecePoint(ax, ay, Tidy(x - ax * piece.Width), Tidy(y - ay * piece.Height));
        EditPiece(p => p with { Points = [.. p.Points.Take(index + 1), point, .. p.Points.Skip(index + 1)] });
        PointIndex = index + 1;
    }

    /// <summary>Removes the picked point; an outline keeps at least three.</summary>
    /// <returns>Whether it was removed.</returns>
    internal bool RemovePoint()
    {
        if (Point is null || Piece!.Points.Count <= 3)
        {
            return false;
        }

        int gone = PointIndex;
        PointIndex = -1;
        EditPiece(p => p with { Points = [.. p.Points.Where((_, i) => i != gone)] });
        return true;
    }

    /// <summary>Adds a layer on top with a plain start for its kind, and picks it.</summary>
    internal void AddLayer(PieceLayerKind kind)
    {
        PieceLayer layer = kind switch
        {
            PieceLayerKind.Shadow => new(kind, new DrawColor(0, 0, 0), Opacity: 0.35f, Y: 3f, Soft: 3f),
            PieceLayerKind.Gradient => new(kind, PieceColor.To("water.light"), PieceColor.To("water.base")),
            PieceLayerKind.Outline => new(kind, PieceColor.To("outline"), Width: PieceNumber.To("outline")),
            PieceLayerKind.EdgeLight => new(kind, new DrawColor(1, 1, 1), Opacity: 0.5f, Width: 1.25f, Inset: PieceNumber.To("outline")),
            PieceLayerKind.Shine => new(kind, new DrawColor(1, 1, 1), Opacity: 0.2f, Inset: 4f, To: 18f),
            PieceLayerKind.Dots => new(kind, new DrawColor(1, 1, 1), Opacity: 0.2f, Width: 1.25f, Spacing: 6f, Inset: PieceNumber.To("outline"), To: 0f),
            _ => new(kind, PieceColor.To("water.base")),
        };
        // A shadow belongs under everything.
        bool under = kind == PieceLayerKind.Shadow;
        EditPiece(p => p with { Layers = under ? [layer, .. p.Layers] : [.. p.Layers, layer] });
        LayerIndex = under ? 0 : Piece!.Layers.Count - 1;
    }

    /// <summary>Does something to the picked layer: "up" (nearer the top), "down", "copy", "hide" or "remove".</summary>
    internal void ChangeLayer(string what)
    {
        if (Piece is not { } piece || Layer is not { } layer)
        {
            return;
        }

        var layers = piece.Layers.ToList();
        int at = LayerIndex;
        switch (what)
        {
            case "hide":
                EditLayer(l => l with { Hidden = l.Hidden == true ? null : true });
                return;
            case "up" when at < layers.Count - 1:
                (layers[at], layers[at + 1]) = (layers[at + 1], layers[at]);
                LayerIndex = at + 1;
                break;
            case "down" when at > 0:
                (layers[at], layers[at - 1]) = (layers[at - 1], layers[at]);
                LayerIndex = at - 1;
                break;
            case "copy":
                layers.Insert(at + 1, layer);
                LayerIndex = at + 1;
                break;
            case "remove":
                layers.RemoveAt(at);
                LayerIndex = -1;
                break;
            default:
                return;
        }

        EditPiece(p => p with { Layers = layers });
    }

    /// <summary>The numbers a kind of layer uses.</summary>
    internal static IReadOnlyList<PieceField> LayerFields(PieceLayerKind kind, float height)
    {
        var from = new PieceField("layer:from", "Starts at", 0, height);
        var to = new PieceField("layer:to", "Ends at", 0, height);
        var inset = new PieceField("layer:inset", "Inset", 0, 16, "outline");
        PieceField Strength(string? link = null) => new("layer:opacity", "Strength", 0, 1, link);
        return kind switch
        {
            PieceLayerKind.Shadow => [Strength("shadowOpacity"), new("layer:x", "Across", -16, 16, "shadowX"),
                new("layer:y", "Down", -16, 16, "shadowY"), new("layer:soft", "Softness", 0, 16, "shadowSoft")],
            PieceLayerKind.Gradient => [Strength(), inset, from, to],
            PieceLayerKind.Outline => [Strength(), new("layer:width", "Thickness", 0, 16, "outline"), inset],
            PieceLayerKind.EdgeLight => [Strength("bevel"), new("layer:width", "Thickness", 0, 8), inset, to],
            PieceLayerKind.Shine => [Strength("gloss"), inset, from, to],
            PieceLayerKind.Dots => [Strength("dotStrength"), new("layer:width", "Dot size", 0, 6, "dotSize"),
                new("layer:spacing", "Spacing", 2, 24, "dotSpacing"), inset, from, to],
            _ => [Strength(), inset],
        };
    }

    /// <summary>A layer kind's name.</summary>
    internal static string LayerName(PieceLayerKind kind) => kind == PieceLayerKind.EdgeLight ? "Edge light" : kind.ToString();

    /// <summary>The piece's, point's and layer's fields that show, for syncing and for their sliders.</summary>
    internal IEnumerable<PieceField> PieceFields()
    {
        if (Piece is not { } piece)
        {
            yield break;
        }

        yield return new("piece:width", "Width", 8, 400);
        yield return new("piece:height", "Height", 8, 400);
        if (Point is not null)
        {
            yield return new("point:x", "Across", -100, 100);
            yield return new("point:y", "Down", -100, 100);
            yield return new("point:round", "Rounding", 0, 60, "corners");
        }

        if (Layer is { } layer)
        {
            foreach (PieceField field in LayerFields(layer.Kind, piece.Height))
            {
                yield return field;
            }
        }
    }

    private static bool IsPieceField(string id) =>
        id.StartsWith("piece:", StringComparison.Ordinal) || id.StartsWith("point:", StringComparison.Ordinal) ||
        id.StartsWith("layer:", StringComparison.Ordinal);

    // The number behind a field: null when it isn't set, which each field reads its own way.
    private PieceNumber? NumberOf(string id) => id switch
    {
        "piece:width" => Piece?.Width,
        "piece:height" => Piece?.Height,
        "point:x" => Point?.X,
        "point:y" => Point?.Y,
        "point:round" => Point?.Round ?? 0,
        "layer:opacity" => Layer?.Opacity ?? 1,
        "layer:inset" => Layer?.Inset ?? 0,
        "layer:width" => Layer?.Width ?? 1,
        "layer:x" => Layer?.X ?? 0,
        "layer:y" => Layer?.Y ?? 0,
        "layer:soft" => Layer?.Soft ?? 0,
        "layer:spacing" => Layer?.Spacing ?? 6,
        "layer:from" => Layer?.From ?? 0,
        "layer:to" => Layer?.To,
        _ => null,
    };

    /// <summary>The shared style's number a field follows, or null for its own.</summary>
    internal string? LinkOf(string id) => NumberOf(id)?.Link;

    private void SetNumber(string id, PieceNumber? number)
    {
        switch (id)
        {
            case "piece:width" when number is { } width:
                EditPiece(p => p with { Width = Math.Clamp(width.Value, 4, 2000) });
                break;
            case "piece:height" when number is { } height:
                EditPiece(p => p with { Height = Math.Clamp(height.Value, 4, 2000) });
                break;
            case "point:x" when number is { } x:
                EditPoint(p => p with { X = Math.Clamp(x.Value, -2000, 2000) });
                break;
            case "point:y" when number is { } y:
                EditPoint(p => p with { Y = Math.Clamp(y.Value, -2000, 2000) });
                break;
            case "point:round":
                EditPoint(p => p with { Round = number is { Link: null, Value: <= 0 } ? null : number });
                break;
            default:
                EditLayer(l => id switch
                {
                    "layer:opacity" => l with { Opacity = number },
                    "layer:inset" => l with { Inset = number },
                    "layer:width" => l with { Width = number },
                    "layer:x" => l with { X = number },
                    "layer:y" => l with { Y = number },
                    "layer:soft" => l with { Soft = number },
                    "layer:spacing" => l with { Spacing = number },
                    "layer:from" => l with { From = number is { Value: <= 0 } ? null : number },
                    "layer:to" => l with { To = number },
                    _ => l,
                });
                break;
        }
    }

    /// <summary>Makes a field follow the shared style's number, or keeps that number as its own when it already does.</summary>
    internal void ToggleLink(string id)
    {
        if (PieceFields().FirstOrDefault(f => f.Id == id) is { Link: { } link })
        {
            SetNumber(id, NumberOf(id) is { Link: not null } linked ? linked.Resolve(Document.Theme) : PieceNumber.To(link));
        }
    }

    /// <summary>Gives the layer's first ("color") or second ("color2") colour.</summary>
    internal PieceColor? ColorOf(string which) => which == "color2" ? Layer?.Color2 ?? Layer?.Color : Layer?.Color;

    /// <summary>Sets one of the layer's colours.</summary>
    internal void SetColor(string which, PieceColor color) =>
        EditLayer(l => which == "color2" ? l with { Color2 = color } : l with { Color = color });

    /// <summary>A linked colour's name as the panel shows it: "Green light" for <c>accentGreen.light</c>.</summary>
    internal static string ColorName(string link)
    {
        string name = link.Replace("accentGreen", "green", StringComparison.Ordinal).Replace("neutralDark", "dark", StringComparison.Ordinal)
            .Replace('.', ' ');
        return char.ToUpperInvariant(name[0]) + name[1..];
    }

    /// <summary>A colour as text: its name when it follows the shared style, otherwise #RRGGBB.</summary>
    internal static string ColorText(PieceColor color) => color.Link is { } link ? ColorName(link) : FormatHex(color.Value);

    private string PieceFieldText(string id)
    {
        if (id == "piece:name")
        {
            return Piece?.Name ?? string.Empty;
        }

        if (id is "layer:color" or "layer:color2")
        {
            return ColorOf(id["layer:".Length..]) is { } color ? ColorText(color) : string.Empty;
        }

        if (NumberOf(id) is not { } number)
        {
            return id == "layer:to" && Layer is not null ? WholeWay : string.Empty;
        }

        return number.Resolve(Document.Theme).ToString("0.##", CultureInfo.InvariantCulture);
    }

    private bool TrySetPieceField(string id, string text)
    {
        text = text.Trim();
        if (id == "piece:name")
        {
            if (text.Length == 0)
            {
                return false;
            }

            EditPiece(p => p with { Name = FreeName(text, PieceIndex) });
            return true;
        }

        if (id is "layer:color" or "layer:color2")
        {
            string? link = PieceColor.Links.FirstOrDefault(l => string.Equals(ColorName(l), text, StringComparison.OrdinalIgnoreCase));
            if (link is null && !TryParseHex(text, out _))
            {
                return false;
            }

            TryParseHex(text, out DrawColor own);
            SetColor(id["layer:".Length..], link is not null ? PieceColor.To(link) : own);
            return true;
        }

        if (id == "layer:to" && string.Equals(text, WholeWay, StringComparison.OrdinalIgnoreCase))
        {
            SetNumber(id, null);
            return true;
        }

        if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) || !float.IsFinite(value))
        {
            return false;
        }

        // Typing the number a link already gives keeps the link.
        if (NumberOf(id) is not { } now || PieceFieldText(id) != value.ToString("0.##", CultureInfo.InvariantCulture))
        {
            SetNumber(id, value);
        }

        return true;
    }

    // Offsets are kept to a tenth of a unit, so a tie moved to the middle of an odd width stays where it was.
    private static float Tidy(float value) => MathF.Round(value * 10) / 10;
}
