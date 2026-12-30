using ScratchGround;
using ScratchGround.Designer.Shell;

namespace ScratchGround.Designer;

// The Designer's own buttons: centred labels, icons, and the hover and press feedback drawn over them.
// Every shell button carries a DesignerButtonName aspect. After layout the scene draws a light layer over the button
// under the pointer (hover, mouse and pen only) or under the finger (press, which lingers briefly after a tap so it
// can be seen), then the icons, and the status bar shows the name of a hovered or pressed button.
internal sealed partial class DesignerScene
{
    private const float IconSize = 16f;
    private const float ButtonRadius = 5f;
    // Controls are taller when the Designer is used with a finger: 28 for a mouse or pen, 36 for touch. The shell
    // starts from what the page says about its pointer and follows the last press after that.
    private const float MouseControlHeight = 28f;
    private const float TouchControlHeight = 36f;
    private bool touchSizes;

    /// <summary>The height of buttons, fields and rows of them, for the pointer in use.</summary>
    internal float ControlHeight => touchSizes ? TouchControlHeight : MouseControlHeight;

    // The inset that puts a line of 11 to 12 DIP text in the middle of a control-height row.
    private float RowTextInset => MathF.Floor((ControlHeight - 16) / 2);

    /// <summary>True for controls sized for a finger.</summary>
    internal bool TouchSizes
    {
        get => touchSizes;
        set => touchSizes = value;
    }
    private const double PressFlashSeconds = 0.18;

    // A button whose label is on show needs no name in the status bar; it still gets hover and press feedback.
    private static readonly DesignerButtonName TextButtonName = new(string.Empty);

    private readonly FramePresentation shellPaint = new();
    private readonly DesignerPaint shellPainter = new();
    private readonly Dictionary<string, string> buttonNamesByPath = new(StringComparer.Ordinal);
    private string? hoveredButtonPath;
    private string? pressedButtonPath;
    private string? flashButtonPath;
    private double flashUntilSeconds;

    // A side panel at least this wide names its icon buttons; narrower ones show icons, with names in the status bar.
    private const float WideDockWidth = 360f;

    // The top bar names its buttons unless the window is compact (an iPad held upright, a phone).
    private string? TopBarLabel(string label) => shellSize == UiSizeClass.Compact ? null : label;

    private static DesignerIcon GetDockTabIcon(DockPanelId panel) => panel switch
    {
        DockPanelId.Hierarchy => DesignerIcon.Tree,
        DockPanelId.Project => DesignerIcon.Folder,
        DockPanelId.Widgets => DesignerIcon.Widgets,
        DockPanelId.Actions => DesignerIcon.Bolt,
        DockPanelId.Inspector => DesignerIcon.Sliders,
        DockPanelId.WidgetData => DesignerIcon.Pencil,
        DockPanelId.Animation => DesignerIcon.Curve,
        DockPanelId.Shape => DesignerIcon.Shapes,
        DockPanelId.Code => DesignerIcon.Code,
        DockPanelId.Sizes => DesignerIcon.Devices,
        DockPanelId.Style => DesignerIcon.Droplet,
        DockPanelId.Source => DesignerIcon.Source,
        _ => DesignerIcon.Widgets
    };

    // Keeps frames coming while a tapped button's press layer fades out.
    private bool ShellNeedsFrames => flashButtonPath is not null;

    // The name of the button under the pointer or finger, for the status bar.
    private string? ButtonHint
    {
        get
        {
            string? path = pressedButtonPath ?? flashButtonPath ?? hoveredButtonPath;
            return path is not null && buttonNamesByPath.TryGetValue(path, out string? name) && name.Length > 0 ? name : null;
        }
    }

    // Tracks hover and press from the host's hit test; true when what is drawn changes.
    private bool UpdateButtonFeedback(UiInputEvent input)
    {
        string? before = hoveredButtonPath + "|" + pressedButtonPath + "|" + flashButtonPath + "|" + touchSizes;
        string? hit = input.ElementPath is { } path && buttonNamesByPath.ContainsKey(path) ? path : null;
        switch (input.Kind)
        {
            case UiInputKind.PointerMoved:
                // A finger has no hover; a press that slides off its button stops showing as pressed.
                hoveredButtonPath = input.PointerKind == UiPointerKind.Touch ? null : hit;
                if (pressedButtonPath is not null && pressedButtonPath != hit)
                {
                    pressedButtonPath = null;
                }

                break;
            case UiInputKind.PointerDown when input.Button == UiPointerButton.Primary:
                pressedButtonPath = hit;
                flashButtonPath = null;
                if (input.PointerKind == UiPointerKind.Touch)
                {
                    hoveredButtonPath = null;
                }

                break;
            case UiInputKind.PointerUp:
                if (pressedButtonPath is not null)
                {
                    flashButtonPath = pressedButtonPath;
                    flashUntilSeconds = lastInputTimeSeconds + PressFlashSeconds;
                }

                pressedButtonPath = null;
                // A finger makes the controls bigger and a mouse makes them smaller again; a pen leaves them. Not before
                // it lifts, or the button would move from under it and the tap would miss.
                if (input.PointerKind != UiPointerKind.Pen)
                {
                    touchSizes = input.PointerKind == UiPointerKind.Touch;
                }

                break;
            case UiInputKind.PointerCaptureLost:
            case UiInputKind.FocusLost:
                pressedButtonPath = null;
                hoveredButtonPath = null;
                break;
        }

        return before != hoveredButtonPath + "|" + pressedButtonPath + "|" + flashButtonPath + "|" + touchSizes;
    }

    private void AdvanceButtonFlash()
    {
        if (flashButtonPath is not null && lastInputTimeSeconds >= flashUntilSeconds)
        {
            flashButtonPath = null;
        }
    }

    // The part of an element its clipping ancestors leave visible, or null when they leave all of it.
    private static DrawRect? ClipOver(ElementFrame frame, ArrangedElement element)
    {
        DrawRect bounds = element.Bounds;
        float left = bounds.X, top = bounds.Y, right = bounds.Right, bottom = bounds.Bottom;
        foreach (string path in element.ClipAncestors)
        {
            if (frame.FindElement(path) is { } clip)
            {
                left = MathF.Max(left, clip.Bounds.X);
                top = MathF.Max(top, clip.Bounds.Y);
                right = MathF.Min(right, clip.Bounds.Right);
                bottom = MathF.Min(bottom, clip.Bounds.Bottom);
            }
        }

        return left == bounds.X && top == bounds.Y && right == bounds.Right && bottom == bounds.Bottom
            ? null
            : new DrawRect(left, top, MathF.Max(0, right - left), MathF.Max(0, bottom - top));
    }

    // Draws the state layers and icons over the arranged shell, and learns which paths are buttons.
    private ElementFrame PaintShellButtons(ElementFrame frame)
    {
        buttonNamesByPath.Clear();
        shellPaint.Begin(frame);
        string? layerPath = pressedButtonPath ?? flashButtonPath ?? hoveredButtonPath;
        foreach (ArrangedElement element in frame.Elements)
        {
            IReadOnlyList<IElementPaintAspect> aspects = element.Options.PaintAspects;
            for (int i = 0; i < aspects.Count; i++)
            {
                if (aspects[i] is DesignerButtonName name)
                {
                    buttonNamesByPath[element.Path] = name.Name;
                    if (element.Path == layerPath)
                    {
                        float radius = element.Options.Background?.Radius ?? 5f;
                        shellPaint.DrawAfterElement(element.Path, new RoundedRectangleCommand(element.Bounds, radius,
                            layerPath == hoveredButtonPath && pressedButtonPath is null && flashButtonPath is null
                                ? theme.Kit.Hover
                                : theme.Kit.Press));
                    }
                }
                else if (aspects[i] is DesignerIconAspect icon)
                {
                    // Drawn after the button that holds the slot, since an empty slot has no commands of its own.
                    int slash = element.Path.LastIndexOf('/');
                    string anchor = slash > 0 ? element.Path[..slash] : element.Path;
                    // A button without a box may have nothing drawn inside its panel's clip to follow, so an icon
                    // that is scrolled past the panel's edge is cut there itself.
                    DrawRect? cut = ClipOver(frame, element);
                    if (cut is { } room && (room.Width <= 0 || room.Height <= 0))
                    {
                        continue;
                    }

                    if (cut is { } edge)
                    {
                        shellPaint.DrawAfterElement(anchor, new PushClipCommand(edge));
                    }

                    foreach (DrawCommand command in DesignerIcons.Draw(icon.Icon, element.Bounds, icon.Color))
                    {
                        shellPaint.DrawAfterElement(anchor, command);
                    }

                    if (cut is not null)
                    {
                        shellPaint.DrawAfterElement(anchor, new PopClipCommand());
                    }
                }
            }
        }

        // A button that is gone (a panel closed under the pointer) no longer shows as hovered or pressed.
        if (hoveredButtonPath is not null && !buttonNamesByPath.ContainsKey(hoveredButtonPath))
        {
            hoveredButtonPath = null;
        }

        return shellPaint.Build();
    }

    // What a button's element carries: its painted picture, and its name for the status bar.
    private IReadOnlyList<IElementPaintAspect> ButtonAspects(DesignerButtonName name, DrawColor fill, DrawColor border, float height,
        float radius = ButtonRadius, bool on = false) =>
        [shellPainter.Button(fill, border, height, radius, on, shellPixelScale), name];

    // A thin upright line between groups of buttons in a bar.
    private void DescribeDivider(UiBuilder ui, string id)
    {
        using (ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Fixed(1), Height = ElementSize.Fixed(ControlHeight - 10) },
            Background = new ElementBackground(PanelBorder, 0)
        })) { }
    }

    // The label of a text button, centred; it shortens with an ellipsis when the row runs out of room.
    private static void DescribeButtonLabel(UiBuilder ui, string label, DrawColor color)
    {
        using (ui.OpenElement("lbl", new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Fit with { Shrink = true }, Height = ElementSize.Fit },
            Text = new ElementText(label, SmallStyle, color)
        })) { }
    }

    private static void DescribeIconSlot(UiBuilder ui, DesignerIcon icon, DrawColor color)
    {
        using (ui.OpenElement("ico", new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Fixed(IconSize), Height = ElementSize.Fixed(IconSize) },
            PaintAspects = [new DesignerIconAspect(icon, color)]
        })) { }
    }

    /// <summary>
    /// A button with an icon, and its label beside it when <paramref name="label"/> is given (callers pass it when
    /// there is room). <paramref name="name"/> is always shown in the status bar while it is hovered or pressed.
    /// </summary>
    private void DescribeIconButton(
        UiBuilder ui,
        string id,
        DesignerIcon icon,
        string name,
        string action,
        string? label = null,
        DrawColor? fill = null,
        bool active = false,
        float? height = null,
        bool grow = false,
        bool quiet = false)
    {
        float h = height ?? ControlHeight;
        DrawColor surface = fill ?? (active ? AccentFill : ButtonSurface);
        DrawColor edge = surface == AccentFill ? AccentBorder : ControlBorder;
        // A quiet button (a fold arrow, a panel's own header buttons) shows only its icon until it is active or
        // pressed, so a row of them doesn't add a box beside every line.
        bool boxed = !quiet || active || fill is not null;
        // A growing button shares its row's spare width; an icon-only one is otherwise square.
        ElementSize width = grow
            ? ElementSize.Grow with { Min = h, Shrink = true }
            : label is null
                ? ElementSize.Fixed(h)
                : ElementSize.Fit with { Min = h, Shrink = true };
        using (ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Padding: label is null ? 0 : 6, Gap: 5)
            {
                Width = width,
                Height = ElementSize.Fixed(h),
                AlignX = ElementAlign.Center,
                AlignY = ElementAlign.Center
            },
            Background = boxed ? new ElementBackground(surface, ButtonRadius) : null,
            Border = boxed ? new ElementBorder(edge, 1, ButtonRadius) : null,
            Interaction = new ElementInteraction(action, ButtonRadius),
            Semantics = new ElementSemantics(UiRole.Button, name, active ? UiStates.Selected : UiStates.None),
            PaintAspects = boxed ? ButtonAspects(new DesignerButtonName(name), surface, edge, h) : [new DesignerButtonName(name)]
        }))
        {
            DrawColor ink = boxed ? theme.On(surface) : Foreground;
            DescribeIconSlot(ui, icon, ink);
            if (label is not null)
            {
                DescribeButtonLabel(ui, label, ink);
            }
        }
    }
}
