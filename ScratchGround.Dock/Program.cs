using ScratchGround;

namespace ScratchGround.Dock;

internal static class Program
{
    private const float WindowWidth = 680;
    private const float WindowHeight = 260;
    private const float DockPadding = 22;
    private const float ContentGap = 20;
    private const float MinimumCounterWidth = 200;
    private const float CounterHorizontalPadding = 40;
    private static readonly DrawColor Ink = new(.92f, .94f, .98f);
    private static readonly DrawColor Muted = new(.65f, .71f, .79f);
    private static readonly DrawColor Surface = new(.075f, .095f, .14f);
    private static readonly DrawColor Button = new(.12f, .38f, .48f);
    private static readonly TextStyle Heading = new("Segoe UI", 24, 700);
    private static readonly TextStyle Body = new("Segoe UI", 15);
    private static readonly TextStyle ButtonText = new("Segoe UI", 17, 600);
    private static int clickCount;
    private static WindowsUiHost? host;

    [STAThread]
    private static int Main()
    {
        WindowsMonitorInfo monitor = WindowsUiHost.PrimaryMonitor;
        PixelSize pixels = WindowsUiGeometry.ToPixels(WindowWidth, WindowHeight, monitor.Dpi);
        ScreenPixelRect bounds = WindowsUiGeometry.CenteredWithin(monitor.WorkArea, pixels);
        using var uiHost = new WindowsUiHost(new WindowsUiHostOptions("ScratchGround Dock", bounds));
        host = uiHost;
        return uiHost.Run(Describe, Activate);
    }

    internal static IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer text)
    {
        UiBuilder builder = new();
        float counterWidth = MathF.Max(
            MinimumCounterWidth,
            text.Measure($"Clicks: {clickCount}", ButtonText).Width + CounterHorizontalPadding);
        float descriptionWidth = WindowWidth - 2 * DockPadding - ContentGap - counterWidth;
        using (builder.OpenElement("dock", new()
               {
                   Layout = new(ElementDirection.Column, Padding: DockPadding, Gap: 14)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow
                   },
                   Background = new(Surface, 18),
                   Border = new(new DrawColor(.22f, .29f, .39f), 1, 18)
               }))
        {
            using (builder.OpenElement("header", new()
                   {
                       Layout = new(ElementDirection.Row, Gap: 12)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Fixed(44)
                       }
                   }))
            {
                using (builder.OpenElement("title", new()
                       {
                           Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Grow },
                           Text = new("A tiny dock, from the extracted UI library", Heading, Ink)
                       }))
                {
                }

                using (builder.OpenElement("close", new()
                       {
                           Layout = new() { Width = ElementSize.Fixed(88), Height = ElementSize.Grow },
                           Background = new(new DrawColor(.25f, .16f, .2f), 8),
                           Border = new(new DrawColor(.53f, .27f, .32f), 1, 8),
                           Text = new("Close", Body, Ink),
                           Interaction = new("close", 8)
                       }))
                {
                }
            }

            using (builder.OpenElement("content", new()
                   {
                       Layout = new(ElementDirection.Row, Gap: ContentGap)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Grow
                       }
                   }))
            {
                using (builder.OpenElement("description", new()
                       {
                           Layout = new(ElementDirection.Column, Gap: 8)
                           {
                               Width = ElementSize.Fixed(descriptionWidth),
                               Height = ElementSize.Grow
                           },
                           Text = new(
                               "The library owns this window, its message loop, Direct2D drawing, DirectWrite measurement, and the composition surface.",
                               Body, Muted, Wrap: true)
                       }))
                {
                }

                using (builder.OpenElement("counter", new()
                       {
                           Layout = new() { Width = ElementSize.Fixed(counterWidth), Height = ElementSize.Grow },
                           Background = new(Button, 12),
                           Border = new(new DrawColor(.3f, .68f, .73f), 1, 12),
                           Text = new($"Clicks: {clickCount}", ButtonText, Ink),
                           Interaction = new("increment", 12)
                       }))
                {
                }
            }
        }

        return builder.Complete();
    }

    private static void Activate(ArrangedElement element)
    {
        switch (element.Options.Interaction?.Action)
        {
            case "increment":
                clickCount++;
                break;
            case "close":
                host?.Close();
                break;
        }
    }
}