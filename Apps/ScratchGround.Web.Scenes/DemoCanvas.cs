using ScratchGround;

namespace ScratchGround.Web.Scenes;

/// <summary>
/// A small scene that exercises the browser host: text and wrapping, interactive elements with hover and click, two
/// text editors (focus, typing, selection, caret blink, clipboard, scrolling), styled text runs, an image, vector
/// shapes, and an animation that only runs while it is switched on.
/// </summary>
public sealed class DemoCanvas : BrowserUiCanvas
{
    private static readonly TextStyle Title = new("Segoe UI", 26, 600);
    private static readonly TextStyle Body = new("Segoe UI", 15);
    private static readonly TextStyle Small = new("Segoe UI", 13);
    private static readonly TextStyle Mono = new("Cascadia Mono", 13);

    private static readonly DrawColor Page = new(0.07f, 0.08f, 0.11f);
    private static readonly DrawColor Panel = new(0.11f, 0.12f, 0.16f);
    private static readonly DrawColor PanelBorder = new(0.22f, 0.24f, 0.30f);
    private static readonly DrawColor Ink = new(0.92f, 0.94f, 0.97f);
    private static readonly DrawColor Muted = new(0.62f, 0.66f, 0.74f);
    private static readonly DrawColor Accent = new(0.35f, 0.62f, 1.00f);
    private static readonly DrawColor AccentHover = new(0.48f, 0.71f, 1.00f);
    private static readonly DrawColor Button = new(0.18f, 0.20f, 0.26f);
    private static readonly DrawColor ButtonHover = new(0.24f, 0.27f, 0.34f);

    private static readonly DrawColor[] Swatches =
    [
        new(0.95f, 0.36f, 0.36f), new(0.98f, 0.66f, 0.25f), new(0.96f, 0.86f, 0.35f),
        new(0.38f, 0.80f, 0.50f), new(0.35f, 0.62f, 1.00f), new(0.66f, 0.48f, 0.98f)
    ];

    private readonly Dictionary<string, TextEditor> editors;
    private readonly CaretBlinkModel caret = new();
    private readonly PixelImage gradient = MakeGradient(96, 96);
    private string? hovered;
    private string? focusedEditor;
    private int clicks;
    private int picked = 4;
    private bool animating;
    private double phase;
    private string lastInput = "Nothing yet";

    private readonly string runtime;

    /// <param name="canvasId">The id of the page's canvas.</param>
    /// <param name="runtime">The runtime the scene names in its intro, such as ".NET's WebAssembly runtime".</param>
    public DemoCanvas(string canvasId, string runtime)
        : base(new BrowserUiHostOptions(canvasId) { ClearColor = Page })
    {
        this.runtime = runtime;
        editors = new Dictionary<string, TextEditor>(StringComparer.Ordinal)
        {
            ["name"] = new("Type here, then try Ctrl+A, Ctrl+C and Ctrl+V", Body),
            ["notes"] = new(
                "A multi-line editor. It wraps to its width and scrolls with the wheel once the text is taller " +
                "than the box.\n\nEverything you see is drawn by ScratchGround on one canvas: the browser only " +
                "places strings and shapes that the C# side laid out.", Body, multiLine: true)
        };
    }

    protected override IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout)
    {
        var ui = new UiBuilder();
        using (ui.OpenElement("root", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column, Padding: 28, Gap: 18)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow
                   }
               }))
        {
            Text(ui, "title", "ScratchGround in the browser", Title, Ink);
            Text(ui, "intro",
                $"This canvas is a ScratchGround scene running on {runtime}. The page around it and " +
                "the server that sent it belong to the app; ScratchGround only draws into the canvas it was given.",
                Body, Muted, wrap: true);

            using (ui.OpenElement("buttons", Row(12)))
            {
                ButtonElement(ui, "increment", $"Clicked {clicks} {(clicks == 1 ? "time" : "times")}", primary: true);
                ButtonElement(ui, "reset", "Reset");
                ButtonElement(ui, "animate", animating ? "Stop animation" : "Start animation");
            }

            using (ui.OpenElement("swatches", Row(10)))
            {
                for (int index = 0; index < Swatches.Length; index++)
                {
                    string id = $"swatch-{index}";
                    bool hover = hovered?.EndsWith(id, StringComparison.Ordinal) == true;
                    using (ui.OpenElement(id, new ElementOptions
                           {
                               Layout = new ElementLayout
                               {
                                   Width = ElementSize.Fixed(36),
                                   Height = ElementSize.Fixed(36)
                               },
                               Background = new ElementBackground(Swatches[index], 8),
                               Border = index == picked
                                   ? new ElementBorder(Ink, 3, 8)
                                   : hover ? new ElementBorder(new DrawColor(1, 1, 1, 0.5f), 2, 8) : null,
                               Interaction = new ElementInteraction($"pick:{index}", 8),
                               Cursor = UiCursor.Pointer
                           }))
                    {
                    }
                }
            }

            using (ui.OpenElement("editors", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Column, Gap: 10) { Width = ElementSize.Grow }
                   }))
            {
                EditorElement(ui, "name", 38);
                EditorElement(ui, "notes", 120);
            }

            using (ui.OpenElement("art", Row(16)))
            {
                using (ui.OpenElement("image", new ElementOptions
                       {
                           Layout = new ElementLayout
                           {
                               Width = ElementSize.Fixed(96),
                               Height = ElementSize.Fixed(96)
                           },
                           Image = new ElementImage(gradient)
                       }))
                {
                }

                using (ui.OpenElement("shapes", new ElementOptions
                       {
                           Layout = new ElementLayout
                           {
                               Width = ElementSize.Fixed(220),
                               Height = ElementSize.Fixed(96)
                           },
                           Background = new ElementBackground(Panel, 12),
                           Border = new ElementBorder(PanelBorder, 1, 12)
                       }))
                {
                }
            }

            string colour = $"Colour {picked + 1}";
            string status = $"Last input: {lastInput}  ·  Picked: {colour}";
            int colourStart = status.IndexOf(colour, StringComparison.Ordinal);
            Text(ui, "status", status, Mono, Muted, runs: TextRuns.Create(status.Length,
            [
                new TextRun(0, "Last input:".Length, Weight: 700, Color: Ink),
                new TextRun(colourStart, colour.Length, Color: Swatches[picked], Underline: true)
            ]));
        }

        return ui.Complete();
    }

    protected override ElementFrame PresentFrame(ElementFrame arrangedFrame)
    {
        ITextEditorLayout layout = Host.TextLayout;
        var snapshots = new Dictionary<string, TextEditorSnapshot>(StringComparer.Ordinal);
        ArrangedElement[] elements = arrangedFrame.Elements.Select(element =>
        {
            if (element.Options.EditableText is null || EditorId(element) is not { } id)
            {
                return element;
            }

            TextEditor editor = editors[id];
            editor.SetBounds(element.Bounds, layout);
            TextEditorSnapshot snapshot = editor.Snapshot(focusedEditor == id && caret.Visible);
            snapshots[element.Path] = snapshot;
            return element with { Options = element.Options with { EditableText = snapshot } };
        }).ToArray();

        List<DrawCommand> commands = [.. arrangedFrame.Commands];
        for (int index = 0; index < commands.Count && index < arrangedFrame.CommandSources.Count; index++)
        {
            if (commands[index] is TextEditorCommand editor &&
                snapshots.TryGetValue(arrangedFrame.CommandSources[index].ElementPath, out TextEditorSnapshot? snapshot))
            {
                commands[index] = editor with { Snapshot = snapshot };
            }
        }

        if (elements.FirstOrDefault(element => element.Id == "shapes") is { } shapes)
        {
            commands.AddRange(Shapes(shapes.Bounds));
        }

        return arrangedFrame with { Elements = elements, Commands = commands };
    }

    protected override void OnActivate(ArrangedElement element)
    {
        string? action = element.Options.Interaction?.Action;
        switch (action)
        {
            case "increment":
                clicks++;
                break;
            case "reset":
                clicks = 0;
                break;
            case "animate":
                animating = !animating;
                break;
            case not null when action.StartsWith("pick:", StringComparison.Ordinal):
                picked = int.Parse(action.AsSpan(5));
                break;
        }
    }

    protected override bool IsTextEditorFocused() => focusedEditor is not null;

    protected override bool OnInput(UiInputEvent input)
    {
        bool changed = false;
        switch (input.Kind)
        {
            case UiInputKind.PointerMoved:
                if (input.ElementPath != hovered)
                {
                    hovered = input.ElementPath;
                    changed = true;
                }

                break;
            case UiInputKind.PointerLeft:
                changed = hovered is not null;
                hovered = null;
                break;
            case UiInputKind.PointerDown:
                lastInput = $"{input.PointerKind} {input.Button} press at {input.X:0}, {input.Y:0}";
                changed = true;
                break;
            case UiInputKind.KeyDown:
                lastInput = $"key {Modifiers(input)}{input.Key}{(input.IsRepeat ? " (repeat)" : "")}";
                changed = true;
                break;
            case UiInputKind.Text:
                lastInput = $"text \"{input.Text}\"";
                changed = true;
                break;
            case UiInputKind.PointerWheel:
                lastInput = $"wheel {input.WheelDelta}{(input.HorizontalWheel ? " horizontal" : "")}";
                changed = true;
                break;
        }

        return HandleEditors(input) | changed;
    }

    protected override bool HasActiveAnimations() => animating;

    protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds) => phase += deltaSeconds;

    private bool HandleEditors(UiInputEvent input)
    {
        ITextEditorLayout layout = Host.TextLayout;
        if (input.Kind == UiInputKind.PointerDown && input.Button == UiPointerButton.Primary)
        {
            ArrangedElement? element = input.PresentedFrame?.Elements.FirstOrDefault(e => e.Path == input.ElementPath);
            string? id = element is null ? null : EditorId(element);
            if (id != focusedEditor)
            {
                if (focusedEditor is not null)
                {
                    editors[focusedEditor].SetFocused(false);
                }

                focusedEditor = id;
                if (id is not null)
                {
                    editors[id].SetFocused(true);
                }
            }

            if (id is not null)
            {
                TextEditor editor = editors[id];
                editor.SetBounds(element!.Bounds, layout);
                editor.PointerDown(input.X, input.Y, input.TimeSeconds, layout);
                caret.Reset();
                return true;
            }

            return false;
        }

        if (input.Kind == UiInputKind.PointerWheel)
        {
            ArrangedElement? element = input.PresentedFrame?.Elements.FirstOrDefault(e => e.Path == input.ElementPath);
            if (element is not null && EditorId(element) is { } wheelId && !input.HorizontalWheel)
            {
                return editors[wheelId].Scroll(input.WheelDelta);
            }

            return false;
        }

        if (focusedEditor is not { } focused)
        {
            return false;
        }

        TextEditor active = editors[focused];
        bool changed = input.Kind switch
        {
            UiInputKind.Text => TypeText(active, input.Text!, layout),
            UiInputKind.PointerMoved => active.PointerMove(input.X, input.Y, layout),
            UiInputKind.PointerUp => Release(active),
            UiInputKind.PointerCaptureLost or UiInputKind.FocusLost => Clear(active),
            UiInputKind.CaretBlink => caret.Toggle(),
            UiInputKind.KeyDown when input.Key == UiKey.Escape => Blur(),
            // Shared input sends Enter only as a key, never as a '\r' character, so the app inserts the line break.
            UiInputKind.KeyDown when input.Key == UiKey.Enter => active.Character('\r', layout),
            UiInputKind.KeyDown when EditorKey(input.Key) is { } key =>
                active.KeyDown(key, input.Control || input.Meta, input.Shift, layout, Host.Clipboard),
            _ => false
        };

        if (input.Kind is UiInputKind.KeyDown or UiInputKind.Text)
        {
            caret.Reset();
        }

        return changed;
    }

    private bool Blur()
    {
        if (focusedEditor is { } id)
        {
            editors[id].SetFocused(false);
            focusedEditor = null;
        }

        return true;
    }

    private static bool TypeText(TextEditor editor, string text, ITextEditorLayout layout)
    {
        bool changed = false;
        foreach (char value in text)
        {
            changed |= editor.Character(value == '\n' ? '\r' : value, layout);
        }

        return changed;
    }

    private static bool Release(TextEditor editor)
    {
        editor.PointerUp();
        return false;
    }

    private static bool Clear(TextEditor editor)
    {
        editor.ClearInteraction();
        return true;
    }

    private static TextEditorKey? EditorKey(UiKey? key) => key switch
    {
        UiKey.A => TextEditorKey.A,
        UiKey.C => TextEditorKey.C,
        UiKey.X => TextEditorKey.X,
        UiKey.V => TextEditorKey.V,
        UiKey.Z => TextEditorKey.Z,
        UiKey.Y => TextEditorKey.Y,
        UiKey.Left => TextEditorKey.Left,
        UiKey.Right => TextEditorKey.Right,
        UiKey.Up => TextEditorKey.Up,
        UiKey.Down => TextEditorKey.Down,
        UiKey.Home => TextEditorKey.Home,
        UiKey.End => TextEditorKey.End,
        UiKey.Backspace => TextEditorKey.Backspace,
        UiKey.Delete => TextEditorKey.Delete,
        _ => null
    };

    private static string Modifiers(UiInputEvent input) =>
        (input.Control ? "Ctrl+" : "") + (input.Meta ? "Meta+" : "") + (input.Alt ? "Alt+" : "") +
        (input.Shift ? "Shift+" : "");

    private static string? EditorId(ArrangedElement element)
    {
        string? action = element.Options.Interaction?.Action;
        return action is not null && action.StartsWith("edit:", StringComparison.Ordinal) ? action[5..] : null;
    }

    private IEnumerable<DrawCommand> Shapes(DrawRect bounds)
    {
        float centerY = bounds.Y + bounds.Height / 2;
        float pulse = animating ? (float)(0.5 + 0.5 * Math.Sin(phase * 4)) : 0.5f;
        float radius = 14 + 10 * pulse;
        float circleX = bounds.X + 48;
        yield return new EllipseCommand(
            new DrawRect(circleX - radius, centerY - radius, radius * 2, radius * 2),
            Fill: Accent with { A = 0.35f + 0.5f * pulse },
            Stroke: AccentHover,
            StrokeWidth: 2);

        float starX = bounds.X + 140;
        float spin = animating ? (float)phase : 0;
        var points = new List<DrawPoint>();
        for (int point = 0; point < 10; point++)
        {
            double angle = spin + point * Math.PI / 5 - Math.PI / 2;
            float length = point % 2 == 0 ? 34 : 14;
            points.Add(new DrawPoint(starX + length * (float)Math.Cos(angle), centerY + length * (float)Math.Sin(angle)));
        }

        yield return new PathCommand(
            [new PathFigure(points[0], points.Skip(1).Select(p => (PathSegment)new LineToSegment(p.X, p.Y)).ToArray())],
            Fill: Swatches[picked],
            Stroke: Ink with { A = 0.8f },
            StrokeWidth: 1.5f);

        yield return new PathCommand(
            [new PathFigure(new DrawPoint(bounds.Right - 36, centerY - 22),
                [new ArcToSegment(bounds.Right - 36, centerY + 22, 22, 22, 0, false, true)], IsClosed: false)],
            Stroke: Muted,
            StrokeWidth: 3);
    }

    private void ButtonElement(UiBuilder ui, string action, string label, bool primary = false)
    {
        bool hover = hovered?.EndsWith(action, StringComparison.Ordinal) == true;
        DrawColor background = primary ? hover ? AccentHover : Accent : hover ? ButtonHover : Button;
        using (ui.OpenElement(action, new ElementOptions
               {
                   Layout = new ElementLayout(Padding: 10),
                   Background = new ElementBackground(background, 8),
                   Interaction = new ElementInteraction(action, 8),
                   Cursor = UiCursor.Pointer
               }))
        {
            Text(ui, "label", label, Body, primary ? new DrawColor(0.04f, 0.06f, 0.10f) : Ink);
        }
    }

    private void EditorElement(UiBuilder ui, string id, float height)
    {
        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(height)
                   },
                   EditableText = editors[id].Snapshot(false),
                   Interaction = new ElementInteraction($"edit:{id}"),
                   Cursor = UiCursor.Text
               }))
        {
        }
    }

    private static ElementOptions Row(float gap) => new()
    {
        Layout = new ElementLayout(ElementDirection.Row, Gap: gap)
    };

    private static void Text(UiBuilder ui, string id, string content, TextStyle style, DrawColor color,
        bool wrap = false, TextRuns? runs = null)
    {
        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout { Width = wrap ? ElementSize.Grow : ElementSize.Fit },
                   Text = new ElementText(content, style, color, wrap, Runs: runs)
               }))
        {
        }
    }

    private static PixelImage MakeGradient(int width, int height)
    {
        byte[] pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                float dx = x - width / 2f;
                float dy = y - height / 2f;
                float distance = MathF.Sqrt(dx * dx + dy * dy) / (width / 2f);
                byte alpha = (byte)(255 * Math.Clamp(1.15f - distance, 0, 1));
                byte red = (byte)(x * 255 / width);
                byte blue = (byte)(y * 255 / height);
                pixels[i] = (byte)(blue * alpha / 255);
                pixels[i + 1] = (byte)(120 * alpha / 255);
                pixels[i + 2] = (byte)(red * alpha / 255);
                pixels[i + 3] = alpha;
            }
        }

        return new PixelImage(width, height, pixels);
    }
}
