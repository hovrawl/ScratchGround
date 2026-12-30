using ScratchGround.Style;

namespace ScratchGround.Designer.Style;

/// <summary>Pieces to start from. Adding one copies it into the style, where nothing ties it to the template again.</summary>
internal static class PieceTemplates
{
    private static readonly DrawColor White = new(1, 1, 1), Black = new(0, 0, 0);

    /// <summary>The templates, simplest first.</summary>
    internal static IReadOnlyList<StylePiece> All { get; } =
    [
        new("Box", 160, 100, Box(8), [new(PieceLayerKind.Fill, new DrawColor(0.29f, 0.33f, 0.45f))]),
        new("Button", 150, 44, Box(22), Raised("accentGreen", "dark")),
        new("Panel", 200, 130, Box(10), Flat("neutralDark", 14)),
        new("Slanted", 200, 130, [P(0, 0, 28, 0, 6), P(1, 0, 0, 0, 6), P(1, 1, -28, 0, 6), P(0, 1, 0, 0, 6)], Flat("water", 18)),
        new("Notched", 200, 130, [P(0, 0, 18, 0), P(1, 0, -48, 0), P(1, 0, -34, 14), P(1, 0, 0, 14, 8), P(1, 1, 0, -18), P(1, 1, -18, 0),
            P(0, 1, 0, 0, 8), P(0, 0, 0, 18)], Flat("fire", 24)),
        new("Tab", 110, 36, [P(0, 0, 8, 0), P(1, 0, -8, 0), P(1, 0, 0, 8), P(1, 1, 0, 0), P(0, 1, 0, 0), P(0, 0, 0, 8)], Raised("water", "dark")),
        new("Badge", 56, 56, [P(0.5f, 0, 0, 0, 3), P(1, 0.5f, 0, 0, 3), P(0.5f, 1, 0, 0, 3), P(0, 0.5f, 0, 0, 3)], Raised("light", "dark")),
        new("Banner", 200, 40, [P(0, 0, 0, 0), P(1, 0, 0, 0), P(1, 0.5f, -14, 0), P(1, 1, 0, 0), P(0, 1, 0, 0), P(0, 0.5f, 14, 0)], Raised("shadow", "dark")),
        new("Bar", 200, 18, [P(0, 0, 6, 0, 2), P(1, 0, 0, 0, 2), P(1, 1, -6, 0, 2), P(0, 1, 0, 0, 2)], Raised("fire", null)),
        new("Bubble", 180, 90, [P(0, 0, 0, 0, 12), P(1, 0, 0, 0, 12), P(1, 1, 0, -14, 12), P(0, 1, 56, -14), P(0, 1, 36, 0, 2), P(0, 1, 34, -14),
            P(0, 1, 0, -14, 12)], Flat("light", 16)),
    ];

    private static PiecePoint P(float anchorX, float anchorY, float x, float y, float round = 0) =>
        new(anchorX, anchorY, x, y, round > 0 ? round : null);

    private static PiecePoint[] Box(float round) => [P(0, 0, 0, 0, round), P(1, 0, 0, 0, round), P(1, 1, 0, 0, round), P(0, 1, 0, 0, round)];

    private static PieceLayer Shadow() => new(PieceLayerKind.Shadow, Black, Opacity: PieceNumber.To("shadowOpacity"),
        X: PieceNumber.To("shadowX"), Y: PieceNumber.To("shadowY"), Soft: PieceNumber.To("shadowSoft"));

    // Shaded all the way down with a shine over the top, for something to press.
    private static PieceLayer[] Raised(string role, string? dots) =>
    [
        Shadow(),
        new(PieceLayerKind.Fill, PieceColor.To("outline")),
        new(PieceLayerKind.Gradient, PieceColor.To(role + ".light"), PieceColor.To(role + ".base"), Inset: PieceNumber.To("outline")),
        new(PieceLayerKind.EdgeLight, White, Opacity: PieceNumber.To("bevel"), Width: 1.25f, Inset: PieceNumber.To("outline"), To: 24f),
        new(PieceLayerKind.Shine, White, Opacity: PieceNumber.To("gloss"), Inset: 4f, To: 18f),
        .. dots is null ? Array.Empty<PieceLayer>() : [new(PieceLayerKind.Dots, PieceColor.To(role + "." + dots), Opacity: PieceNumber.To("dotStrength"),
            Width: PieceNumber.To("dotSize"), Spacing: PieceNumber.To("dotSpacing"), Inset: PieceNumber.To("outline"), From: 12f)],
    ];

    // One colour below a lighter top, for something to put things on.
    private static PieceLayer[] Flat(string role, float top) =>
    [
        Shadow(),
        new(PieceLayerKind.Fill, PieceColor.To("outline")),
        new(PieceLayerKind.Gradient, PieceColor.To(role + ".light"), PieceColor.To(role + ".base"), Inset: PieceNumber.To("outline"), To: top),
        new(PieceLayerKind.EdgeLight, White, Opacity: PieceNumber.To("bevel"), Width: 1.25f, Inset: PieceNumber.To("outline")),
    ];
}
