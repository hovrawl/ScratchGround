using System.Text.Json;
using System.Text.Json.Serialization;

namespace ScratchGround.Style;

/// <summary>
/// A painted piece of UI of your own: an outline drawn through points, and the layers painted into it, bottom first.
/// </summary>
/// <remarks>
/// <para>
/// Each point is tied to a place in the piece's box (a corner, the middle of a side, the centre) and keeps its distance
/// from there, so one piece fits any size: a slant stays as steep, and a cut corner as deep, however wide the panel is.
/// </para>
/// <para>
/// Colours and numbers are the piece's own, or linked to the style's theme (<see cref="PieceColor.To"/>,
/// <see cref="PieceNumber.To"/>), so changing the theme changes every piece that follows it.
/// </para>
/// </remarks>
/// <param name="Name">The name an app draws it by.</param>
/// <param name="Width">The width it was drawn at, in logical units: its size where nothing else decides one.</param>
/// <param name="Height">The height it was drawn at.</param>
/// <param name="Points">The outline's points in order; the last joins the first.</param>
/// <param name="Layers">What is painted, bottom first.</param>
public sealed record StylePiece(
    string Name, float Width, float Height, IReadOnlyList<PiecePoint> Points, IReadOnlyList<PieceLayer> Layers);

/// <summary>One point of a <see cref="StylePiece"/>'s outline.</summary>
/// <param name="AnchorX">What it is tied to across: 0 for the left side, 0.5 for the middle, 1 for the right side.</param>
/// <param name="AnchorY">What it is tied to down: 0 for the top, 0.5 for the middle, 1 for the bottom.</param>
/// <param name="X">How far right of there it is, in logical units; negative for left.</param>
/// <param name="Y">How far below there it is; negative for above.</param>
/// <param name="Round">How far the corner is rounded; null for a sharp one.</param>
public sealed record PiecePoint(float AnchorX, float AnchorY, float X = 0, float Y = 0, PieceNumber? Round = null)
{
    /// <summary>Where the point is in a box.</summary>
    /// <param name="width">The box's width.</param>
    /// <param name="height">The box's height.</param>
    /// <returns>The point, from the box's top left.</returns>
    public DrawPoint At(float width, float height) => new(AnchorX * width + X, AnchorY * height + Y);
}

/// <summary>What one layer of a <see cref="StylePiece"/> paints.</summary>
public enum PieceLayerKind
{
    /// <summary>The outline's shape in one colour, softened and moved: a drop shadow. Uses X, Y and Soft.</summary>
    Shadow,
    /// <summary>The shape in one colour. Uses Inset.</summary>
    Fill,
    /// <summary>The shape from one colour at the top to another at the bottom. Uses Color2, From, To and Inset.</summary>
    Gradient,
    /// <summary>A line along the edge. Uses Width and Inset.</summary>
    Outline,
    /// <summary>A thin light just inside the edge, fading out going down. Uses Width, To and Inset.</summary>
    EdgeLight,
    /// <summary>A band of light over the shape. Uses From, To and Inset.</summary>
    Shine,
    /// <summary>Halftone dots, growing going down. Uses Width (the dots' radius), Spacing, From, To and Inset.</summary>
    Dots,
}

/// <summary>One layer of a <see cref="StylePiece"/>. Each kind uses the numbers its description names; the others are
/// ignored. Distances are logical units.</summary>
/// <param name="Kind">What it paints.</param>
/// <param name="Color">Its colour; for a gradient, the colour at the top.</param>
/// <param name="Color2">A gradient's colour at the bottom; null for the same as <paramref name="Color"/>.</param>
/// <param name="Opacity">How solid it is, from 0 to 1; null for 1.</param>
/// <param name="Inset">How far in from the outline it starts; null for 0.</param>
/// <param name="Width">How thick a line is, or a dot's largest radius; null for 1.</param>
/// <param name="X">How far right a shadow falls; null for 0.</param>
/// <param name="Y">How far down a shadow falls; null for 0.</param>
/// <param name="Soft">How far a shadow's edge fades either side; null for a crisp one.</param>
/// <param name="Spacing">How often dots repeat across and down; null for 6.</param>
/// <param name="From">How far down from the top it starts; null for the top.</param>
/// <param name="To">How far down from the top it ends; null for all the way.</param>
/// <param name="Hidden">Kept, but not painted.</param>
public sealed record PieceLayer(
    PieceLayerKind Kind,
    PieceColor Color,
    PieceColor? Color2 = null,
    PieceNumber? Opacity = null,
    PieceNumber? Inset = null,
    PieceNumber? Width = null,
    PieceNumber? X = null,
    PieceNumber? Y = null,
    PieceNumber? Soft = null,
    PieceNumber? Spacing = null,
    PieceNumber? From = null,
    PieceNumber? To = null,
    bool? Hidden = null);

/// <summary>A number in a <see cref="StylePiece"/>: its own, or one of the theme's.</summary>
/// <param name="Value">Its own value; what it was when linked, for a link.</param>
/// <param name="Link">The theme number it follows (one of <see cref="Links"/>), or null for its own value.</param>
/// <remarks>In a style file: a number, or <c>"@outline"</c> for a link.</remarks>
[JsonConverter(typeof(PieceNumberJsonConverter))]
public readonly record struct PieceNumber(float Value, string? Link = null)
{
    private static readonly (string Name, Func<StyleTheme, float> Read)[] All =
    [
        ("outline", t => t.OutlineWidth), ("corners", t => t.CornerRadius), ("chamfer", t => t.Chamfer),
        ("bevel", t => t.Bevel), ("gloss", t => t.Gloss),
        ("dotSpacing", t => t.Halftone.Period), ("dotSize", t => t.Halftone.DotRadius), ("dotStrength", t => t.Halftone.Strength),
        ("shadowX", t => t.Shadow.OffsetX), ("shadowY", t => t.Shadow.OffsetY),
        ("shadowSoft", t => t.Shadow.Softness), ("shadowOpacity", t => t.Shadow.Opacity),
    ];

    /// <summary>The theme numbers that can be followed.</summary>
    public static IReadOnlyList<string> Links { get; } = [.. All.Select(link => link.Name)];

    /// <summary>A number that follows one of the theme's.</summary>
    /// <param name="link">One of <see cref="Links"/>.</param>
    /// <returns>The number.</returns>
    /// <exception cref="ArgumentException">The theme has no such number.</exception>
    public static PieceNumber To(string link) => Links.Contains(link)
        ? new PieceNumber(0, link)
        : throw new ArgumentException($"The theme has no number called '{link}'.", nameof(link));

    /// <summary>The value to paint with.</summary>
    /// <param name="theme">The theme links follow.</param>
    /// <returns>The theme's value for a link, otherwise its own.</returns>
    public float Resolve(StyleTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        string? link = Link;
        int index = link is null ? -1 : Array.FindIndex(All, each => each.Name == link);
        return index < 0 ? Value : All[index].Read(theme);
    }

    /// <summary>A number of its own.</summary>
    /// <param name="value">The value.</param>
    public static implicit operator PieceNumber(float value) => new(value);
}

/// <summary>A colour in a <see cref="StylePiece"/>: its own, or one of the theme's.</summary>
/// <param name="Value">Its own colour.</param>
/// <param name="Link">The theme colour it follows (<c>outline</c>, or a role and tone such as <c>water.light</c>), or
/// null for its own.</param>
/// <remarks>In a style file: <c>"#2F86E5"</c>, or <c>"@water.light"</c> for a link.</remarks>
[JsonConverter(typeof(PieceColorJsonConverter))]
public readonly record struct PieceColor(DrawColor Value, string? Link = null)
{
    /// <summary>The theme colours that can be followed: the outline, then each role's light, base and dark.</summary>
    public static IReadOnlyList<string> Links { get; } =
    [
        "outline",
        .. Enum.GetValues<StyleRole>().SelectMany(role => new[] { "light", "base", "dark" }.Select(tone => Name(role) + "." + tone)),
    ];

    /// <summary>A colour that follows one of the theme's.</summary>
    /// <param name="link">One of <see cref="Links"/>.</param>
    /// <returns>The colour.</returns>
    /// <exception cref="ArgumentException">The theme has no such colour.</exception>
    public static PieceColor To(string link) => Links.Contains(link)
        ? new PieceColor(default, link)
        : throw new ArgumentException($"The theme has no colour called '{link}'.", nameof(link));

    /// <summary>The colour to paint with.</summary>
    /// <param name="theme">The theme links follow.</param>
    /// <returns>The theme's colour for a link, otherwise its own.</returns>
    public DrawColor Resolve(StyleTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        if (Link is null)
        {
            return Value;
        }

        int dot = Link.IndexOf('.');
        if (dot < 0 || !Enum.TryParse(Link[..dot], ignoreCase: true, out StyleRole role))
        {
            return Link == "outline" ? theme.Outline : Value;
        }

        StyleRoleColors tones = theme.Palette[role];
        return Link[(dot + 1)..] switch { "light" => tones.Light, "dark" => tones.Dark, _ => tones.Base };
    }

    /// <summary>A colour of its own.</summary>
    /// <param name="value">The colour.</param>
    public static implicit operator PieceColor(DrawColor value) => new(value);

    private static string Name(StyleRole role)
    {
        string name = role.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }
}

/// <summary>Writes a <see cref="PieceNumber"/> as a number, or <c>"@name"</c> for a link.</summary>
internal sealed class PieceNumberJsonConverter : JsonConverter<PieceNumber>
{
    public override PieceNumber Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            return new PieceNumber(reader.GetSingle());
        }

        string? text = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
        return text is ['@', .. string link] && PieceNumber.Links.Contains(link)
            ? PieceNumber.To(link)
            : throw new JsonException($"'{text}' is not a number; write one, or a theme number such as \"@outline\".");
    }

    public override void Write(Utf8JsonWriter writer, PieceNumber value, JsonSerializerOptions options)
    {
        if (value.Link is null)
        {
            writer.WriteNumberValue(value.Value);
        }
        else
        {
            writer.WriteStringValue("@" + value.Link);
        }
    }
}

/// <summary>Writes a <see cref="PieceColor"/> as <c>#RRGGBB</c>, or <c>@name</c> for a link.</summary>
internal sealed class PieceColorJsonConverter : JsonConverter<PieceColor>
{
    private static readonly HexColorJsonConverter Hex = new();

    public override PieceColor Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String && reader.GetString() is ['@', .. string link])
        {
            return PieceColor.Links.Contains(link)
                ? PieceColor.To(link)
                : throw new JsonException($"'@{link}' is not a theme colour; write one such as \"@outline\" or \"@water.light\".");
        }

        return new PieceColor(Hex.Read(ref reader, typeof(DrawColor), options));
    }

    public override void Write(Utf8JsonWriter writer, PieceColor value, JsonSerializerOptions options)
    {
        if (value.Link is null)
        {
            Hex.Write(writer, value.Value, options);
        }
        else
        {
            writer.WriteStringValue("@" + value.Link);
        }
    }
}
