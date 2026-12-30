namespace ScratchGround.Testing.Windows.Tests;

/// <summary>A window that writes down what reaches it.</summary>
internal sealed class SmallWindow() : WindowsUiWindow(
    new WindowsUiHostOptions("Small window", new ScreenPixelRect(100, 100, 400, 300)))
{
    private int taps, wheel;
    private string typed = "", keys = "";
    private bool hovered, spinning;

    protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout)
    {
        using (ui.OpenElement("root", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column)
                   {
                       Width = ElementSize.Grow, Height = ElementSize.Grow, Padding = 16, ChildGap = 8
                   },
                   Background = new ElementBackground(ui.Appearance.ColorScheme == UiColorScheme.Dark
                       ? new DrawColor(.1f, .1f, .12f)
                       : new DrawColor(1, 1, 1))
               }))
        {
            Button(ui, "tap", $"Tapped {taps}", hovered ? new DrawColor(.6f, .8f, 1) : new DrawColor(.8f, .9f, 1));
            Button(ui, "spin", spinning ? "Stop" : "Spin", new DrawColor(.8f, .9f, 1));
            Button(ui, "break", "Break", new DrawColor(1, .8f, .8f));
            Label(ui, "typed", typed);
            Label(ui, "keys", keys);
            Label(ui, "wheel", wheel.ToString());
        }
    }

    protected override void OnActivate(ArrangedElement element)
    {
        switch (element.Options.Interaction?.Action)
        {
            case "tap":
                taps++;
                break;
            case "spin":
                spinning = !spinning;
                break;
            case "break":
                throw new InvalidOperationException("It broke.");
        }
    }

    protected override bool HasActiveAnimations() => spinning;

    protected override bool OnInput(WindowsUiInputEvent input)
    {
        switch (input.Kind)
        {
            case WindowsUiInputKind.PointerMoved:
                hovered = input.ElementPath is { } path && path.EndsWith(":tap", StringComparison.Ordinal);
                break;
            case WindowsUiInputKind.Character when input.Character >= ' ':
                typed += input.Character;
                break;
            case WindowsUiInputKind.KeyDown:
                keys = $"{(input.Control ? "Ctrl+" : "")}{(input.Shift ? "Shift+" : "")}{input.Key}";
                break;
            case WindowsUiInputKind.PointerWheel:
                wheel += input.WheelDelta;
                break;
        }

        return true;
    }

    private static void Button(UiBuilder ui, string action, string text, DrawColor color)
    {
        using (ui.OpenElement(action, new ElementOptions
               {
                   Layout = new ElementLayout { Padding = 8 },
                   Background = new ElementBackground(color, 6),
                   Interaction = new ElementInteraction(action)
               }))
        {
            Label(ui, "label", text);
        }
    }

    private static void Label(UiBuilder ui, string id, string text)
    {
        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout(),
                   Text = new ElementText(text.Length == 0 ? " " : text, new TextStyle("Segoe UI", 14), new DrawColor(.4f, .45f, .5f))
               }))
        {
        }
    }
}
