namespace ScratchGround.Kit;

/// <summary>
/// The icons that most apps repeat: window buttons, add and remove, chevrons, search, menus and the three notice
/// icons. An app keeps its own icons as <see cref="KitIconShape"/> fields beside these.
/// </summary>
public static class KitIcons
{
    /// <summary>A cross: close a window, dialog or notice.</summary>
    public static KitIconShape Close { get; } = KitIconShape.Create(p =>
    {
        p.Line(4, 4, 12, 12);
        p.Line(12, 4, 4, 12);
    });

    /// <summary>A low bar: minimise a window.</summary>
    public static KitIconShape Minimize { get; } = KitIconShape.Create(p => p.Line(3.5f, 8, 12.5f, 8));

    /// <summary>A square: maximise a window.</summary>
    public static KitIconShape Maximize { get; } = KitIconShape.Create(p => p.Closed(3.5f, 3.5f, 12.5f, 3.5f, 12.5f, 12.5f, 3.5f, 12.5f));

    /// <summary>Two squares: restore a maximised window.</summary>
    public static KitIconShape Restore { get; } = KitIconShape.Create(p =>
    {
        p.Closed(3, 5.5f, 10.5f, 5.5f, 10.5f, 13, 3, 13);
        p.Poly(5.5f, 5.5f, 5.5f, 3, 13, 3, 13, 10.5f, 10.5f, 10.5f);
    });

    /// <summary>A plus: add.</summary>
    public static KitIconShape Plus { get; } = KitIconShape.Create(p =>
    {
        p.Line(8, 3, 8, 13);
        p.Line(3, 8, 13, 8);
    });

    /// <summary>A minus: remove or zoom out.</summary>
    public static KitIconShape Minus { get; } = KitIconShape.Create(p => p.Line(3, 8, 13, 8));

    /// <summary>A tick: done or chosen.</summary>
    public static KitIconShape Check { get; } = KitIconShape.Create(p => p.Poly(3, 8.5f, 6.5f, 12, 13, 4.5f));

    /// <summary>A bin: delete.</summary>
    public static KitIconShape Trash { get; } = KitIconShape.Create(p =>
    {
        p.Line(2, 4, 14, 4);
        p.Poly(6, 4, 6, 2, 10, 2, 10, 4);
        p.Poly(3.75f, 4, 4.5f, 14, 11.5f, 14, 12.25f, 4);
    });

    /// <summary>A pencil: edit or rename.</summary>
    public static KitIconShape Pencil { get; } = KitIconShape.Create(p =>
    {
        p.Closed(10.5f, 2.5f, 13.5f, 5.5f, 5.5f, 13.5f, 2.5f, 13.5f, 2.5f, 10.5f);
        p.Line(9, 4, 12, 7);
    });

    /// <summary>A magnifying glass: search.</summary>
    public static KitIconShape Search { get; } = KitIconShape.Create(p =>
    {
        p.Circle(7, 7, 4.25f);
        p.Line(10.25f, 10.25f, 13.5f, 13.5f);
    });

    /// <summary>Three bars: open a menu.</summary>
    public static KitIconShape Menu { get; } = KitIconShape.Create(p =>
    {
        p.Line(2.5f, 4, 13.5f, 4);
        p.Line(2.5f, 8, 13.5f, 8);
        p.Line(2.5f, 12, 13.5f, 12);
    });

    /// <summary>Three dots: more actions.</summary>
    public static KitIconShape More { get; } = KitIconShape.Create(p =>
    {
        p.Dot(3.5f, 8, 1.25f);
        p.Dot(8, 8, 1.25f);
        p.Dot(12.5f, 8, 1.25f);
    });

    /// <summary>Two sliders: settings.</summary>
    public static KitIconShape Settings { get; } = KitIconShape.Create(p =>
    {
        p.Line(2.5f, 4.5f, 8.4f, 4.5f);
        p.Circle(10, 4.5f, 1.6f);
        p.Line(11.6f, 4.5f, 13.5f, 4.5f);
        p.Line(2.5f, 11.5f, 4.4f, 11.5f);
        p.Circle(6, 11.5f, 1.6f);
        p.Line(7.6f, 11.5f, 13.5f, 11.5f);
    });

    /// <summary>A sun: the light theme.</summary>
    public static KitIconShape Sun { get; } = KitIconShape.Create(p =>
    {
        p.Circle(8, 8, 2.9f);
        for (int ray = 0; ray < 8; ray++)
        {
            (float sin, float cos) = MathF.SinCos(ray * MathF.PI / 4);
            p.Line(8 + cos * 4.9f, 8 + sin * 4.9f, 8 + cos * 6.6f, 8 + sin * 6.6f);
        }
    });

    /// <summary>A crescent moon: the dark theme.</summary>
    public static KitIconShape Moon { get; } = KitIconShape.Create(p =>
        p.Figure(13.4f, 9.6f).Arc(6.4f, 2.6f, 5.9f, clockwise: true, large: true).Arc(13.4f, 9.6f, 5.4f, clockwise: false).Close());

    /// <summary>A screen: the theme that follows the system.</summary>
    public static KitIconShape Screen { get; } = KitIconShape.Create(p =>
    {
        p.Closed(1.75f, 2.75f, 14.25f, 2.75f, 14.25f, 11, 1.75f, 11);
        p.Line(8, 11, 8, 13.5f);
        p.Line(5, 13.5f, 11, 13.5f);
    });

    /// <summary>A chevron pointing up.</summary>
    public static KitIconShape ChevronUp { get; } = KitIconShape.Create(p => p.Poly(4, 10, 8, 6, 12, 10));

    /// <summary>A chevron pointing down: open a list.</summary>
    public static KitIconShape ChevronDown { get; } = KitIconShape.Create(p => p.Poly(4, 6, 8, 10, 12, 6));

    /// <summary>A chevron pointing left: back.</summary>
    public static KitIconShape ChevronLeft { get; } = KitIconShape.Create(p => p.Poly(10, 4, 6, 8, 10, 12));

    /// <summary>A chevron pointing right: forward or open.</summary>
    public static KitIconShape ChevronRight { get; } = KitIconShape.Create(p => p.Poly(6, 4, 10, 8, 6, 12));

    /// <summary>An arrow into a tray: download.</summary>
    public static KitIconShape Download { get; } = KitIconShape.Create(p =>
    {
        p.Line(8, 2, 8, 10.5f);
        p.Poly(4.5f, 7, 8, 10.5f, 11.5f, 7);
        p.Poly(2.5f, 11, 2.5f, 13.5f, 13.5f, 13.5f, 13.5f, 11);
    });

    /// <summary>A folder: open or choose a folder.</summary>
    public static KitIconShape Folder { get; } = KitIconShape.Create(p =>
    {
        p.Closed(1.5f, 3, 6, 3, 7.5f, 4.75f, 14.5f, 4.75f, 14.5f, 13, 1.5f, 13);
        p.Line(1.5f, 6.75f, 14.5f, 6.75f);
    });

    /// <summary>An arrow out of a box: open somewhere else, such as a web page.</summary>
    public static KitIconShape ExternalLink { get; } = KitIconShape.Create(p =>
    {
        p.Poly(9, 2.5f, 13.5f, 2.5f, 13.5f, 7);
        p.Line(13.5f, 2.5f, 7.5f, 8.5f);
        p.Poly(11.5f, 9.5f, 11.5f, 13.5f, 2.5f, 13.5f, 2.5f, 4.5f, 6.5f, 4.5f);
    });

    /// <summary>An i in a circle: a notice that informs.</summary>
    public static KitIconShape Info { get; } = KitIconShape.Create(p =>
    {
        p.Circle(8, 8, 6.25f);
        p.Line(8, 7.25f, 8, 11.25f);
        p.Dot(8, 4.9f, 0.9f);
    });

    /// <summary>An exclamation mark in a triangle: a warning.</summary>
    public static KitIconShape Warning { get; } = KitIconShape.Create(p =>
    {
        p.Closed(8, 1.75f, 14.75f, 13.75f, 1.25f, 13.75f);
        p.Line(8, 6, 8, 9.5f);
        p.Dot(8, 11.6f, 0.9f);
    });

    /// <summary>A cross in a circle: an error.</summary>
    public static KitIconShape Error { get; } = KitIconShape.Create(p =>
    {
        p.Circle(8, 8, 6.25f);
        p.Line(5.75f, 5.75f, 10.25f, 10.25f);
        p.Line(10.25f, 5.75f, 5.75f, 10.25f);
    });

    /// <summary>A speech bubble: chat or messages.</summary>
    public static KitIconShape Chat { get; } = KitIconShape.Create(p =>
    {
        p.Closed(2.5f, 3.25f, 13.5f, 3.25f, 13.5f, 10.75f, 6.75f, 10.75f, 3.5f, 13.5f, 4.25f, 10.75f, 2.5f, 10.75f);
    });

    /// <summary>Angle brackets and slash: code or source editor.</summary>
    public static KitIconShape Code { get; } = KitIconShape.Create(p =>
    {
        p.Poly(5.25f, 4.5f, 2, 8, 5.25f, 11.5f);
        p.Poly(10.75f, 4.5f, 14, 8, 10.75f, 11.5f);
        p.Line(9.25f, 3.5f, 6.75f, 12.5f);
    });

    /// <summary>A forked branch: version control or Git.</summary>
    public static KitIconShape GitBranch { get; } = KitIconShape.Create(p =>
    {
        p.Circle(4.5f, 3.75f, 1.5f);
        p.Circle(4.5f, 12.25f, 1.5f);
        p.Circle(11.5f, 5.5f, 1.5f);
        p.Line(4.5f, 5.25f, 4.5f, 10.75f);
        p.Poly(11.5f, 7, 11.5f, 8.75f, 4.5f, 10.5f);
    });

    /// <summary>An upward arrow: send a message or submit.</summary>
    public static KitIconShape Send { get; } = KitIconShape.Create(p =>
    {
        p.Line(8, 12.75f, 8, 3.5f);
        p.Poly(4.25f, 7, 8, 3.25f, 11.75f, 7);
    });

    /// <summary>A sword: combat, abilities or action.</summary>
    public static KitIconShape Sword { get; } = KitIconShape.Create(p =>
    {
        p.Poly(13.25f, 2.75f, 10.75f, 2.75f, 5.25f, 8.25f, 7.75f, 10.75f, 13.25f, 5.25f, 13.25f, 2.75f);
        p.Line(4.25f, 7.25f, 8.75f, 11.75f);
        p.Line(5.75f, 10.25f, 3.25f, 12.75f);
    });

    /// <summary>A person silhouette: characters, cast or users.</summary>
    public static KitIconShape Users { get; } = KitIconShape.Create(p =>
    {
        p.Circle(8, 5.25f, 2.5f);
        p.Poly(3, 13.5f, 4.25f, 10.5f, 11.75f, 10.5f, 13, 13.5f);
    });

    /// <summary>A four-point sparkle: visual effects, magic or polish.</summary>
    public static KitIconShape Sparkles { get; } = KitIconShape.Create(p =>
    {
        p.Closed(8, 2, 9.5f, 6.5f, 14, 8, 9.5f, 9.5f, 8, 14, 6.5f, 9.5f, 2, 8, 6.5f, 6.5f);
    });

    /// <summary>A folded map: levels, regions or world.</summary>
    public static KitIconShape Map { get; } = KitIconShape.Create(p =>
    {
        p.Closed(2, 4, 6, 2.5f, 10, 4, 14, 2.5f, 14, 12, 10, 13.5f, 6, 12, 2, 13.5f);
        p.Line(6, 2.5f, 6, 12);
        p.Line(10, 4, 10, 13.5f);
    });

    /// <summary>A counter-clockwise clock arrow: versions or history.</summary>
    public static KitIconShape History { get; } = KitIconShape.Create(p =>
    {
        p.Circle(8.5f, 8, 5.25f);
        p.Line(8.5f, 5.25f, 8.5f, 8.25f);
        p.Line(8.5f, 8.25f, 10.75f, 9.75f);
    });

    /// <summary>Every stock icon by name, for galleries and tests.</summary>
    public static IReadOnlyList<(string Name, KitIconShape Icon)> All { get; } =
    [
        (nameof(Close), Close), (nameof(Minimize), Minimize), (nameof(Maximize), Maximize), (nameof(Restore), Restore),
        (nameof(Plus), Plus), (nameof(Minus), Minus), (nameof(Check), Check), (nameof(Trash), Trash),
        (nameof(Pencil), Pencil), (nameof(Search), Search), (nameof(Menu), Menu), (nameof(More), More),
        (nameof(Settings), Settings), (nameof(ChevronUp), ChevronUp), (nameof(ChevronDown), ChevronDown),
        (nameof(ChevronLeft), ChevronLeft), (nameof(ChevronRight), ChevronRight), (nameof(Download), Download),
        (nameof(Folder), Folder), (nameof(ExternalLink), ExternalLink), (nameof(Info), Info),
        (nameof(Warning), Warning), (nameof(Error), Error), (nameof(Chat), Chat), (nameof(Code), Code),
        (nameof(GitBranch), GitBranch), (nameof(Send), Send), (nameof(Sword), Sword), (nameof(Users), Users),
        (nameof(Sparkles), Sparkles), (nameof(Map), Map), (nameof(History), History),
    ];
}
