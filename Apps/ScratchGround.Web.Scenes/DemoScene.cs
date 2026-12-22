using ScratchGround;

namespace ScratchGround.Web.Scenes;

/// <summary>
/// The demo scene's description, written as a static method over <see cref="DemoState"/>: the canvas calls it from
/// <see cref="DemoCanvas"/>'s <c>Describe</c>, and tests call it to lay the scene out at phone and desktop sizes.
/// </summary>
/// <remarks>
/// It fits from a 320-wide phone held upright to a desktop window: the page scrolls up and down
/// (<see cref="ScrollArea"/>), and the layout switches on <see cref="UiBuilder.Viewport"/>: two panes from
/// <see cref="TwoPaneWidth"/> wide, one stacked column below it, where the art row stacks too when it is narrower than
/// its two pieces side by side.
/// </remarks>
public static class DemoScene
{
    internal static readonly TextStyle Title = new("Segoe UI", 26, 600);
    internal static readonly TextStyle Body = new("Segoe UI", 15);
    internal static readonly TextStyle Mono = new("Cascadia Mono", 13);

    internal static readonly DrawColor Page = new(0.07f, 0.08f, 0.11f);
    internal static readonly DrawColor Panel = new(0.11f, 0.12f, 0.16f);
    internal static readonly DrawColor PanelBorder = new(0.22f, 0.24f, 0.30f);
    internal static readonly DrawColor Ink = new(0.92f, 0.94f, 0.97f);
    internal static readonly DrawColor Muted = new(0.62f, 0.66f, 0.74f);
    internal static readonly DrawColor Accent = new(0.35f, 0.62f, 1.00f);
    internal static readonly DrawColor AccentHover = new(0.48f, 0.71f, 1.00f);
    internal static readonly DrawColor Button = new(0.18f, 0.20f, 0.26f);
    internal static readonly DrawColor ButtonHover = new(0.24f, 0.27f, 0.34f);

    internal static readonly DrawColor[] Swatches =
    [
        new(0.95f, 0.36f, 0.36f), new(0.98f, 0.66f, 0.25f), new(0.96f, 0.86f, 0.35f),
        new(0.38f, 0.80f, 0.50f), new(0.35f, 0.62f, 1.00f), new(0.66f, 0.48f, 0.98f),
        new(0.95f, 0.50f, 0.75f), new(0.30f, 0.78f, 0.80f), new(0.78f, 0.62f, 0.45f),
        new(0.55f, 0.85f, 0.30f), new(0.60f, 0.64f, 0.72f), new(0.90f, 0.42f, 0.20f)
    ];

    private const float PagePadding = 20;
    private const float ImageSize = 96;
    private const float ShapesWidth = 220;
    private const float ArtGap = 16;

    /// <summary>The width, in DIPs, from which the controls and the art sit in two panes side by side: where the
    /// scene's <see cref="UiSizeClass.Medium"/> class starts.</summary>
    public const float TwoPaneWidth = 720;

    /// <summary>The scene's size classes: Compact below <see cref="TwoPaneWidth"/>, Medium from it, Expanded from
    /// 1100.</summary>
    public static UiSizeClasses SizeClasses => Layouts.SizeClasses;

    private static readonly DemoLayouts Layouts = new();

    /// <summary>Describes the whole scene from <paramref name="state"/>, at the size in
    /// <see cref="UiBuilder.Viewport"/>.</summary>
    /// <param name="ui">The builder to describe into. Its viewport picks the layout by size class: one stacked column
    /// when Compact, two panes when Medium, and Expanded falls back to Medium.</param>
    /// <param name="state">What to show.</param>
    public static void Describe(UiBuilder ui, DemoState state) => Layouts.Describe(ui, state);

    /// <summary>One layout per size class. Only Compact and Medium are written; Expanded uses Medium's.</summary>
    private sealed class DemoLayouts : ResponsiveScene<DemoState>
    {
        public override UiSizeClasses SizeClasses { get; } = new(MediumFrom: TwoPaneWidth, ExpandedFrom: 1100);

        protected override void DescribeCompact(UiBuilder ui, DemoState state) => DescribePage(ui, state, twoPanes: false);

        protected override void DescribeMedium(UiBuilder ui, DemoState state) => DescribePage(ui, state, twoPanes: true);
    }

    private static void DescribePage(UiBuilder ui, DemoState state, bool twoPanes)
    {
        UiViewport viewport = ui.Viewport;
        float width = viewport.IsKnown ? viewport.Width : 1280;

        // The root is the page's scroll viewport: it scrolls up and down and doesn't cut anything sideways, so a
        // page too wide for the screen shows as overflow instead of being hidden. While an on-screen keyboard covers
        // the bottom, the page gets that much more room at its end, so everything can still scroll above it.
        using (ui.OpenElement("root", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column, Padding: PagePadding, Gap: 18)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow,
                       Sides = viewport.BottomInset > 0
                           ? new ElementPadding(PagePadding, PagePadding, PagePadding, PagePadding + viewport.BottomInset)
                           : null
                   },
                   Clip = state.Page.Clip(horizontal: false)
               }))
        {
            Text(ui, "title", "ScratchGround in the browser", Title, Ink, wrap: true);
            Text(ui, "intro",
                $"This canvas is a ScratchGround scene running on {state.Runtime}. The page around it and " +
                "the server that sent it belong to the app; ScratchGround only draws into the canvas it was given.",
                Body, Muted, wrap: true);

            if (twoPanes)
            {
                // Wide (a desktop window, a phone on its side): the controls on the left, the art in its own column on
                // the right. The ids inside don't change, so editors, hover and focus carry over when the layout
                // switches.
                using (ui.OpenElement("panes", new ElementOptions
                       {
                           Layout = new ElementLayout(ElementDirection.Row, Gap: 24) { Width = ElementSize.Grow }
                       }))
                {
                    using (ui.OpenElement("controls", new ElementOptions
                           {
                               Layout = new ElementLayout(ElementDirection.Column, Gap: 18) { Width = ElementSize.Grow }
                           }))
                    {
                        Controls(ui, state, state.SwatchesWide);
                    }

                    Art(ui, state, ElementDirection.Column);
                }
            }
            else
            {
                // Narrow (a phone held upright): one column. The image and the shapes side by side need 332 units;
                // they stack too when the page is narrower.
                Controls(ui, state, state.SwatchesNarrow);
                bool sideBySide = width - 2 * PagePadding >= ImageSize + ArtGap + ShapesWidth;
                Art(ui, state, sideBySide ? ElementDirection.Row : ElementDirection.Column);
            }

            string colour = $"Colour {state.Picked + 1}";
            string status = $"Last input: {state.LastInput}  ·  Picked: {colour}";
            int colourStart = status.IndexOf(colour, StringComparison.Ordinal);
            Text(ui, "status", status, Mono, Muted, runs: TextRuns.Create(status.Length,
            [
                new TextRun(0, "Last input:".Length, Weight: 700, Color: Ink),
                new TextRun(colourStart, colour.Length, Color: Swatches[state.Picked], Underline: true)
            ]));
        }
    }

    private static void Controls(UiBuilder ui, DemoState state, ScrollArea swatches)
    {
        using (ui.OpenElement("buttons", Row(12)))
        {
            ButtonElement(ui, state, "increment",
                $"Clicked {state.Clicks} {(state.Clicks == 1 ? "time" : "times")}", primary: true);
            ButtonElement(ui, state, "reset", "Reset");
            ButtonElement(ui, state, "animate", state.Animating ? "Stop animation" : "Start animation");
        }

        // Twelve swatches are wider than a phone: the strip scrolls sideways (a finger drags it, a sideways wheel or
        // Shift and the wheel scroll it) and cuts nothing at its top and bottom, so the picked swatch's border shows.
        using (ui.OpenElement("swatches", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Gap: 10) { Width = ElementSize.Grow },
                   Clip = swatches.Clip(horizontal: false)
               }))
        {
            for (int index = 0; index < Swatches.Length; index++)
            {
                string id = $"swatch-{index}";
                bool hover = state.Hovered?.EndsWith(id, StringComparison.Ordinal) == true;
                using (ui.OpenElement(id, new ElementOptions
                       {
                           Layout = new ElementLayout
                           {
                               Width = ElementSize.Fixed(36),
                               Height = ElementSize.Fixed(36)
                           },
                           Background = new ElementBackground(Swatches[index], 8),
                           Border = index == state.Picked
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
            EditorElement(ui, state, "name", 38);
            EditorElement(ui, state, "notes", 120);
        }
    }

    private static void Art(UiBuilder ui, DemoState state, ElementDirection direction)
    {
        using (ui.OpenElement("art", new ElementOptions
               {
                   Layout = new ElementLayout(direction, Gap: ArtGap)
               }))
        {
            using (ui.OpenElement("image", new ElementOptions
                   {
                       Layout = new ElementLayout
                       {
                           Width = ElementSize.Fixed(ImageSize),
                           Height = ElementSize.Fixed(ImageSize)
                       },
                       Image = new ElementImage(state.Gradient)
                   }))
            {
            }

            using (ui.OpenElement("shapes", new ElementOptions
                   {
                       Layout = new ElementLayout
                       {
                           Width = ElementSize.Fixed(ShapesWidth),
                           Height = ElementSize.Fixed(ImageSize)
                       },
                       Background = new ElementBackground(Panel, 12),
                       Border = new ElementBorder(PanelBorder, 1, 12)
                   }))
            {
            }
        }
    }

    /// <summary>The vector shapes drawn into the <c>shapes</c> box, moved by the animation.</summary>
    /// <param name="bounds">The box's bounds.</param>
    /// <param name="state">The picked colour and the animation's state.</param>
    /// <returns>The commands to draw.</returns>
    public static IEnumerable<DrawCommand> Shapes(DrawRect bounds, DemoState state)
    {
        float centerY = bounds.Y + bounds.Height / 2;
        float pulse = state.Animating ? (float)(0.5 + 0.5 * Math.Sin(state.Phase * 4)) : 0.5f;
        float radius = 14 + 10 * pulse;
        float circleX = bounds.X + 48;
        yield return new EllipseCommand(
            new DrawRect(circleX - radius, centerY - radius, radius * 2, radius * 2),
            Fill: Accent with { A = 0.35f + 0.5f * pulse },
            Stroke: AccentHover,
            StrokeWidth: 2);

        float starX = bounds.X + 140;
        float spin = state.Animating ? (float)state.Phase : 0;
        var points = new List<DrawPoint>();
        for (int point = 0; point < 10; point++)
        {
            double angle = spin + point * Math.PI / 5 - Math.PI / 2;
            float length = point % 2 == 0 ? 34 : 14;
            points.Add(new DrawPoint(starX + length * (float)Math.Cos(angle), centerY + length * (float)Math.Sin(angle)));
        }

        yield return new PathCommand(
            [new PathFigure(points[0], points.Skip(1).Select(p => (PathSegment)new LineToSegment(p.X, p.Y)).ToArray())],
            Fill: Swatches[state.Picked],
            Stroke: Ink with { A = 0.8f },
            StrokeWidth: 1.5f);

        yield return new PathCommand(
            [new PathFigure(new DrawPoint(bounds.Right - 36, centerY - 22),
                [new ArcToSegment(bounds.Right - 36, centerY + 22, 22, 22, 0, false, true)], IsClosed: false)],
            Stroke: Muted,
            StrokeWidth: 3);
    }

    private static void ButtonElement(UiBuilder ui, DemoState state, string action, string label, bool primary = false)
    {
        bool hover = state.Hovered?.EndsWith(action, StringComparison.Ordinal) == true;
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

    private static void EditorElement(UiBuilder ui, DemoState state, string id, float height)
    {
        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(height)
                   },
                   EditableText = state.Editors[id].Snapshot(false),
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

    internal static PixelImage MakeGradient(int width, int height)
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
