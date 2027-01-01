using ScratchGround.Kit;

namespace ScratchGround.Designer.Shell;

/// <summary>
/// The Designer's colours: the Kit's light or dark theme at the Designer's compact sizes, with the extra colours its
/// canvases need. The scene picks one for each frame, from the person's choice and what the system asks for.
/// </summary>
/// <remarks>
/// A scene's own content never takes a colour from here: the artboard always shows what the app will draw, whichever
/// theme the Designer is in.
/// </remarks>
internal sealed record DesignerTheme(KitTheme Kit)
{
    /// <summary>The pane behind the artboard, and the wells of the animation graph and timeline.</summary>
    public required DrawColor Viewport { get; init; }

    /// <summary>The fill of a finding that overflows, and of a syntax error.</summary>
    public required DrawColor Overflow { get; init; }

    /// <summary>The fill of a finding that is only cut off.</summary>
    public required DrawColor Warning { get; init; }

    /// <summary>The lines that join the hierarchy's rows.</summary>
    public required DrawColor TreeGuide { get; init; }

    /// <summary>The label that follows a dragged hierarchy row, and the row's edge.</summary>
    public required DrawColor DragFill { get; init; }

    /// <inheritdoc cref="DragFill"/>
    public required DrawColor DragBorder { get; init; }

    /// <summary>The same while letting go would cancel the drag.</summary>
    public required DrawColor DragCancelFill { get; init; }

    /// <inheritdoc cref="DragCancelFill"/>
    public required DrawColor DragCancelBorder { get; init; }

    /// <summary>The artboard's edge.</summary>
    public required DrawColor ArtboardBorder { get; init; }

    /// <summary>The outline of the selected element. It is drawn over the artboard, which can be any colour.</summary>
    public required DrawColor Selection { get; init; }

    /// <summary>The selected element's padding.</summary>
    public required DrawColor PaddingGuide { get; init; }

    /// <summary>The Animation Studio's graph and timeline.</summary>
    public required AnimationColors Animation { get; init; }

    /// <summary>The Shape Studio's canvas.</summary>
    public required ShapeColors Shape { get; init; }

    /// <summary>The pane behind the Style Studio's gallery.</summary>
    public required DrawColor GalleryBackdrop { get; init; }

    /// <summary>The colour for text and icons on a fill: the accent and danger fills have their own, and everything
    /// else takes the foreground.</summary>
    public DrawColor On(DrawColor fill) =>
        fill == Kit.Accent ? Kit.OnAccent : fill == Kit.Danger ? Kit.OnDanger : Kit.Foreground;

    /// <summary>The dark theme: Crafted Utility obsidian canvas with quiet specular surfaces and violet-indigo accents.</summary>
    public static DesignerTheme Dark { get; } = new(Compact(KitThemes.Dark))
    {
        Viewport = KitColors.FromRgb(0x07080b),
        Overflow = new(0.36f, 0.12f, 0.14f),
        Warning = new(0.36f, 0.27f, 0.10f),
        TreeGuide = new(1f, 1f, 1f, 0.14f),
        DragFill = KitColors.FromRgb(0x5b4ad6).WithAlpha(0.28f),
        DragBorder = KitColors.FromRgb(0x8b7cf6),
        DragCancelFill = new(0.36f, 0.14f, 0.16f, 0.94f),
        DragCancelBorder = new(0.92f, 0.42f, 0.45f),
        ArtboardBorder = new(1f, 1f, 1f, 0.14f),
        Selection = KitColors.FromRgb(0x8b7cf6).WithAlpha(0.96f),
        PaddingGuide = new(0.24f, 0.84f, 0.55f, 0.72f),
        GalleryBackdrop = KitColors.FromRgb(0x0e1015),
        Animation = new AnimationColors
        {
            Grid = new(0.18f, 0.23f, 0.34f, 0.85f),
            Curve = new(0.36f, 0.78f, 1.00f),
            Playhead = new(0.98f, 0.72f, 0.28f, 0.95f),
            Keyframe = new(0.42f, 0.94f, 0.68f),
            KeyframeSelected = new(1.00f, 0.82f, 0.32f),
            Track = new(0.24f, 0.42f, 0.68f, 0.85f),
            TrackSelected = new(0.36f, 0.66f, 0.98f, 0.95f),
            Custom = new(0.56f, 0.36f, 0.78f, 0.88f),
            Surface = new(0.24f, 0.66f, 0.52f, 0.88f),
            Lane = new(0.10f, 0.13f, 0.19f, 0.90f),
        },
        Shape = new ShapeColors
        {
            Backdrop = new(0.05f, 0.065f, 0.10f),
            Canvas = new(0.08f, 0.10f, 0.15f),
            CanvasBorder = new(0.28f, 0.36f, 0.52f),
            Grid = new(0.15f, 0.19f, 0.28f, 0.65f),
            MajorGrid = new(0.22f, 0.28f, 0.40f, 0.85f),
            Guide = new(0.95f, 0.72f, 0.28f, 0.75f),
            Vertex = new(0.32f, 0.72f, 1.00f),
            Selected = new(1.00f, 0.78f, 0.24f),
            Control = new(0.96f, 0.48f, 0.74f),
            HandleEdge = new(0.04f, 0.05f, 0.08f),
        },
    };

    /// <summary>The light theme: Crafted Utility cool paper canvas with elevated white panels and indigo accents.</summary>
    public static DesignerTheme Light { get; } = new(Compact(KitThemes.Light))
    {
        Viewport = KitColors.FromRgb(0xeceef3),
        Overflow = new(0.985f, 0.850f, 0.860f),
        Warning = new(0.990f, 0.920f, 0.740f),
        TreeGuide = new(0.06f, 0.09f, 0.16f, 0.16f),
        DragFill = KitColors.FromRgb(0x4f46e5).WithAlpha(0.14f),
        DragBorder = KitColors.FromRgb(0x4f46e5),
        DragCancelFill = new(0.985f, 0.870f, 0.880f, 0.96f),
        DragCancelBorder = new(0.76f, 0.22f, 0.27f),
        ArtboardBorder = new(0.06f, 0.09f, 0.16f, 0.18f),
        Selection = KitColors.FromRgb(0x4f46e5).WithAlpha(0.96f),
        PaddingGuide = new(0.08f, 0.50f, 0.24f, 0.82f),
        GalleryBackdrop = KitColors.FromRgb(0xf0f2f6),
        Animation = new AnimationColors
        {
            Grid = new(0.70f, 0.75f, 0.83f, 0.85f),
            Curve = new(0.08f, 0.42f, 0.80f),
            Playhead = new(0.76f, 0.42f, 0.02f, 0.95f),
            Keyframe = new(0.06f, 0.50f, 0.30f),
            KeyframeSelected = new(0.76f, 0.42f, 0.02f),
            Track = new(0.48f, 0.64f, 0.88f, 0.90f),
            TrackSelected = new(0.13f, 0.42f, 0.82f, 0.95f),
            Custom = new(0.52f, 0.32f, 0.76f, 0.88f),
            Surface = new(0.10f, 0.54f, 0.40f, 0.88f),
            Lane = new(0.780f, 0.810f, 0.860f, 0.90f),
        },
        Shape = new ShapeColors
        {
            Backdrop = new(0.855f, 0.875f, 0.910f),
            Canvas = new(0.985f, 0.990f, 1.000f),
            CanvasBorder = new(0.55f, 0.62f, 0.73f),
            Grid = new(0.82f, 0.86f, 0.92f, 0.65f),
            MajorGrid = new(0.68f, 0.74f, 0.83f, 0.85f),
            Guide = new(0.72f, 0.42f, 0.04f, 0.80f),
            Vertex = new(0.10f, 0.50f, 0.94f),
            Selected = new(0.98f, 0.68f, 0.10f),
            Control = new(0.84f, 0.24f, 0.56f),
            HandleEdge = new(1f, 1f, 1f),
        },
    };

    /// <summary>The theme to draw with, from the person's choice and what the host says the system asks for.</summary>
    public static DesignerTheme Resolve(KitThemePreference preference, UiAppearance appearance) =>
        KitThemes.Resolve(preference, appearance).IsDark ? Dark : Light;

    private static KitTheme Compact(KitTheme theme) => theme with { Type = KitTypeScale.Compact(), ControlHeight = 28 };
}

/// <summary>The colours of the Animation Studio's graph and timeline.</summary>
internal sealed record AnimationColors
{
    public required DrawColor Grid { get; init; }
    public required DrawColor Curve { get; init; }
    public required DrawColor Playhead { get; init; }
    public required DrawColor Keyframe { get; init; }
    public required DrawColor KeyframeSelected { get; init; }
    public required DrawColor Track { get; init; }
    public required DrawColor TrackSelected { get; init; }
    public required DrawColor Custom { get; init; }
    public required DrawColor Surface { get; init; }
    public required DrawColor Lane { get; init; }
}

/// <summary>The colours of the Shape Studio's canvas and handles.</summary>
internal sealed record ShapeColors
{
    public required DrawColor Backdrop { get; init; }
    public required DrawColor Canvas { get; init; }
    public required DrawColor CanvasBorder { get; init; }
    public required DrawColor Grid { get; init; }
    public required DrawColor MajorGrid { get; init; }
    public required DrawColor Guide { get; init; }
    public required DrawColor Vertex { get; init; }
    public required DrawColor Selected { get; init; }
    public required DrawColor Control { get; init; }
    public required DrawColor HandleEdge { get; init; }
}
