namespace ScratchGround.Kit;

/// <summary>
/// An app's colours, type scale and corner radii. Pass one to the code that describes your UI; nothing in the Kit
/// keeps a current theme of its own.
/// </summary>
/// <remarks>
/// <para>
/// Start from a built-in one in <see cref="KitThemes"/> and change what you need with a record copy:
/// <c>KitThemes.Light with { Accent = myAccent }</c>. An app that needs more colours keeps them in its own record
/// beside the theme, or derives them from it.
/// </para>
/// <para>
/// The slots that carry text or edges have contrast targets, listed on each one, which the built-in themes meet
/// (Catppuccin Latte's green and yellow excepted, as in Catppuccin's own palette). <see cref="KitColors.Contrast"/>
/// checks a theme of your own.
/// </para>
/// </remarks>
public sealed record KitTheme
{
    /// <summary>The name a person picks it by, such as <c>Light</c> or <c>Catppuccin Mocha</c>.</summary>
    public required string Name { get; init; }

    /// <summary>True for a dark theme: light text on dark surfaces.</summary>
    public required bool IsDark { get; init; }

    /// <summary>The text styles.</summary>
    public required KitTypeScale Type { get; init; }

    /// <summary>The corner radius of cards, dialogs and panels, in DIPs.</summary>
    public float Radius { get; init; } = 10;

    /// <summary>The corner radius of buttons and fields, in DIPs.</summary>
    public float ControlRadius { get; init; } = 8;

    /// <summary>The height of buttons, fields and rows of them with a mouse or pen, in DIPs.</summary>
    public float ControlHeight { get; init; } = 32;

    /// <summary>The height of buttons, fields and rows of them with a finger, in DIPs.</summary>
    public float TouchControlHeight { get; init; } = 44;

    /// <summary>The control height for the pointer in use: <see cref="TouchControlHeight"/> when
    /// <paramref name="touch"/> is true, else <see cref="ControlHeight"/>.</summary>
    public float ControlHeightFor(bool touch) => touch ? TouchControlHeight : ControlHeight;

    /// <summary>The window's own background, under everything else.</summary>
    public required DrawColor Window { get; init; }

    /// <summary>Title bars, toolbars and other window chrome.</summary>
    public required DrawColor Chrome { get; init; }

    /// <summary>Side panels and sheets that sit on the window.</summary>
    public required DrawColor Panel { get; init; }

    /// <summary>Cards, dialogs, menus and other raised surfaces.</summary>
    public required DrawColor Card { get; init; }

    /// <summary>A selected card or row.</summary>
    public required DrawColor CardSelected { get; init; }

    /// <summary>The inside of a text field.</summary>
    public required DrawColor Input { get; init; }

    /// <summary>A button's fill when it is not the accent or danger action.</summary>
    public required DrawColor Button { get; init; }

    /// <summary>Quiet lines between panels and around cards. Decorative, so it needs no contrast ratio.</summary>
    public required DrawColor PanelBorder { get; init; }

    /// <summary>Ultra-quiet hairline edge used at rest on crafted cards, pills, and secondary buttons.</summary>
    public DrawColor SubtleBorder { get; init; }

    /// <summary>Overhead specular rim highlight along the top edge of raised controls and cards.</summary>
    public DrawColor HighlightEdge { get; init; }

    /// <summary>The edge of anything a person can press or type in.</summary>
    public required DrawColor ControlBorder { get; init; }

    /// <summary>The ring around the focused control and a focused field's border: 3:1 or more against the surfaces.</summary>
    public required DrawColor Focus { get; init; }

    /// <summary>Body text and icons: 4.5:1 or more against every surface.</summary>
    public required DrawColor Foreground { get; init; }

    /// <summary>Mid-tier secondary body/subtitle text between <see cref="Foreground"/> and <see cref="Muted"/>.</summary>
    public DrawColor Secondary { get; init; }

    /// <summary>Quiet metadata and placeholder text.</summary>
    public required DrawColor Muted { get; init; }

    /// <summary>The fill of the main action and of chosen items.</summary>
    public required DrawColor Accent { get; init; }

    /// <summary>The edge of an accent control.</summary>
    public required DrawColor AccentBorder { get; init; }

    /// <summary>Text and icons on the accent fill: 4.5:1 or more against it.</summary>
    public required DrawColor OnAccent { get; init; }

    /// <summary>The fill of a destructive action, such as Delete.</summary>
    public required DrawColor Danger { get; init; }

    /// <summary>The edge of a danger control.</summary>
    public required DrawColor DangerBorder { get; init; }

    /// <summary>Text and icons on the danger fill: 4.5:1 or more against it.</summary>
    public required DrawColor OnDanger { get; init; }

    /// <summary>Icons and stripes that say something worked.</summary>
    public required DrawColor Success { get; init; }

    /// <summary>Icons and stripes that warn.</summary>
    public required DrawColor Warning { get; init; }

    /// <summary>A progress bar or spinner.</summary>
    public required DrawColor Progress { get; init; }

    /// <summary>A layer drawn over a control under the pointer.</summary>
    public required DrawColor Hover { get; init; }

    /// <summary>A layer drawn over a control while it is pressed.</summary>
    public required DrawColor Press { get; init; }

    /// <summary>The layer that dims the window behind a dialog or loader.</summary>
    public required DrawColor Scrim { get; init; }

    /// <summary>Selected text in a field.</summary>
    public required DrawColor Selection { get; init; }

    /// <summary>A scrollbar's thumb.</summary>
    public required DrawColor ScrollThumb { get; init; }

    /// <summary>The shadow under cards and floating windows.</summary>
    public required DrawColor Shadow { get; init; }

    /// <summary>Every colour slot, by name, in the order the theme lists them. JSON palettes and tools such as a
    /// theme editor read and write a theme through these.</summary>
    public static IReadOnlyList<KitThemeSlot> Slots { get; } =
    [
        new("Window", static t => t.Window, static (t, c) => t with { Window = c }),
        new("Chrome", static t => t.Chrome, static (t, c) => t with { Chrome = c }),
        new("Panel", static t => t.Panel, static (t, c) => t with { Panel = c }),
        new("Card", static t => t.Card, static (t, c) => t with { Card = c }),
        new("CardSelected", static t => t.CardSelected, static (t, c) => t with { CardSelected = c }),
        new("Input", static t => t.Input, static (t, c) => t with { Input = c }),
        new("Button", static t => t.Button, static (t, c) => t with { Button = c }),
        new("PanelBorder", static t => t.PanelBorder, static (t, c) => t with { PanelBorder = c }),
        new("SubtleBorder", static t => t.SubtleBorder, static (t, c) => t with { SubtleBorder = c }),
        new("HighlightEdge", static t => t.HighlightEdge, static (t, c) => t with { HighlightEdge = c }),
        new("ControlBorder", static t => t.ControlBorder, static (t, c) => t with { ControlBorder = c }),
        new("Focus", static t => t.Focus, static (t, c) => t with { Focus = c }),
        new("Foreground", static t => t.Foreground, static (t, c) => t with { Foreground = c }),
        new("Secondary", static t => t.Secondary, static (t, c) => t with { Secondary = c }),
        new("Muted", static t => t.Muted, static (t, c) => t with { Muted = c }),
        new("Accent", static t => t.Accent, static (t, c) => t with { Accent = c }),
        new("AccentBorder", static t => t.AccentBorder, static (t, c) => t with { AccentBorder = c }),
        new("OnAccent", static t => t.OnAccent, static (t, c) => t with { OnAccent = c }),
        new("Danger", static t => t.Danger, static (t, c) => t with { Danger = c }),
        new("DangerBorder", static t => t.DangerBorder, static (t, c) => t with { DangerBorder = c }),
        new("OnDanger", static t => t.OnDanger, static (t, c) => t with { OnDanger = c }),
        new("Success", static t => t.Success, static (t, c) => t with { Success = c }),
        new("Warning", static t => t.Warning, static (t, c) => t with { Warning = c }),
        new("Progress", static t => t.Progress, static (t, c) => t with { Progress = c }),
        new("Hover", static t => t.Hover, static (t, c) => t with { Hover = c }),
        new("Press", static t => t.Press, static (t, c) => t with { Press = c }),
        new("Scrim", static t => t.Scrim, static (t, c) => t with { Scrim = c }),
        new("Selection", static t => t.Selection, static (t, c) => t with { Selection = c }),
        new("ScrollThumb", static t => t.ScrollThumb, static (t, c) => t with { ScrollThumb = c }),
        new("Shadow", static t => t.Shadow, static (t, c) => t with { Shadow = c }),
    ];

    /// <summary>The look of a <see cref="TextEditor"/> field in this theme.</summary>
    /// <param name="cornerRadius">The field's corner radius; <see cref="ControlRadius"/> when not given.</param>
    public TextEditorAppearance EditorAppearance(float? cornerRadius = null) => new(
        TextColor: Foreground,
        BackgroundColor: Input,
        BorderColor: ControlBorder,
        FocusBorderColor: Focus,
        SelectionColor: Selection,
        CaretColor: Foreground,
        CornerRadius: cornerRadius ?? ControlRadius)
    {
        ScrollbarColor = ScrollThumb,
    };
}

/// <summary>One named colour slot of a <see cref="KitTheme"/>.</summary>
/// <param name="Name">The slot's name, as written in a JSON palette.</param>
/// <param name="Read">Reads the slot from a theme.</param>
/// <param name="Write">Returns a copy of a theme with the slot set.</param>
public readonly record struct KitThemeSlot(string Name, Func<KitTheme, DrawColor> Read, Func<KitTheme, DrawColor, KitTheme> Write);
