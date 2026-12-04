using ScratchGround;

namespace Scratch.Library;

public class LibraryWindow : WindowsUiWindow
{
    private bool draggingWindow;
    private int lastDragX;
    private int lastDragY;
    private const float WindowWidth = 1120;
    private const float WindowHeight = 720;
    private readonly WindowState windowState;
    private string? pressedElementPath;
    private string? feedbackElementPath;

    public LibraryWindow() : base(CreateHostOptions())
    {
        (ScreenPixelRect bounds, var dpi) = CurrentCursorMonitorPlacement();
        windowState = new(bounds, dpi);
    }
    
    private static WindowsUiHostOptions CreateHostOptions()
    {
        (ScreenPixelRect bounds, var dpi) = CurrentCursorMonitorPlacement();
        var hotKey = new WindowsUiHotKey(WindowsUiKey.Space, control: true, alt: true);
        return new WindowsUiHostOptions("Scratch Library", bounds, hotKey: hotKey);
    }
    private static (ScreenPixelRect Bounds, uint Dpi) CurrentCursorMonitorPlacement()
    {
        WindowsMonitorInfo monitor = WindowsUiHost.CursorMonitor;
        PixelSize pixels = WindowsUiGeometry.ToPixels(WindowWidth, WindowHeight, monitor.Dpi);
        return (WindowsUiGeometry.CenteredWithin(monitor.WorkArea, pixels), monitor.Dpi);
    }

    protected override IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout)
    {
        var ui = new UiBuilder();
        using (ui.OpenElement("root", new()
               {
                   Layout = new(ElementDirection.Column, Padding: 14, Gap: 8)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow
                   },
                   Background = new(ColorPalette.Surface, 18),
                   Border = new(ColorPalette.PanelBorder, 1, 18)
               }))
        {
            
            // header toolbar
            using (ui.OpenElement("toolbar", new()
                   {
                       Layout = new(ElementDirection.Row, Gap: 8)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Fixed(40)
                       }
                   }))
            {
                using (ui.OpenElement("header-drag-region", new()
                       {
                           Layout = new(ElementDirection.Row)
                           {
                               Width = ElementSize.Grow,
                               Height = ElementSize.Grow
                           },
                           Interaction = new("drag-window")
                       }))
                {
                    Label(ui, "title", "Scratch Library", TextStyles.HeadingStyle, ColorPalette.Foreground);
                    Spacer(ui, "title-spacer");
                }

                Button(ui, "minimize", "−", "minimize", new(.20f, .24f, .32f), 36);
                Button(ui, "close", "×", "close", new(.55f, .20f, .23f), 36);
            }

            // content
            using (ui.OpenElement("content", new ()
                   {
                       Border = new ElementBorder(ColorPalette.PanelBorder),
                       Layout = new(ElementDirection.Row)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Grow,
                           Gap = 20f
                       },
                   }))
            {
                // left nav
                using (ui.OpenElement("left-nav", new ()
                   {
                       Layout = new(ElementDirection.Column)
                       {
                           Width = ElementSize.Fixed(300F),
                           Height = ElementSize.Grow
                       },
                       Border = new ElementBorder(ColorPalette.PanelBorder),
                       Background = new (new DrawColor(.187F, .167F, .255F))
                   }))
                {

                    // Add Book Button
                    // File picker to choose an lcpl file
                    // we have a "book" model that can hold the memory of the added item, cache it to disk
                    
                }
                // right books
                using (ui.OpenElement("right-container", new ()
                       {
                           Layout = new(ElementDirection.Column)
                           {
                               Width = ElementSize.Grow,
                               Height = ElementSize.Grow,
                           },
                           Border = new ElementBorder(ColorPalette.PanelBorder)
                       }))
                {
                    using (ui.OpenElement("book-list", new ()
                           {
                               Layout = new(ElementDirection.Column)
                               {
                                   Width = ElementSize.Grow,
                                   Height = ElementSize.Grow,
                               },
                               Border = new ElementBorder(ColorPalette.PanelBorder)
                           }))
                    {

                        // RenderBook
                        // A book loads the "book" item from the model, its the lcpl backed file
                        // we can fetch metadata via http
                        // it has name, image, publisher
                        // we can then download the book and decrypt it
                        // the lcpl offers a hint of how to decrypt, we display a dialog to enter passkey
                        // decryption service can decrypt and save on disk
                        // after, offer user to save to a new location, and remove decrypted copy.
                        
                    }
                }
            }
            
            // footer
            
        }
        
        return ui.Complete();
    }

    protected override void OnActivate(ArrangedElement element)
    {
        string? action = element.Options.Interaction?.Action;
        switch (action)
        {
            case "close":
                Host.Close();
                break;

            case "minimize":
                Host.Minimize();
                break;
        }
    }

    protected override bool OnInput(WindowsUiInputEvent input) 
    {
        var frame = input.PresentedFrame ?? throw new ArgumentNullException(nameof(input.PresentedFrame));
        
        if (input.Kind == WindowsUiInputKind.PointerDown)
        {
            var headerDragPath = frame.Elements.SingleOrDefault(element => element.Id == "header-drag-region")?.Path;


            if (input.ElementPath == headerDragPath)
            {
                draggingWindow = true;
                lastDragX = input.ClientX;
                lastDragY = input.ClientY;
                return true;
            }
        }

        if (input.Kind == WindowsUiInputKind.PointerMoved && draggingWindow)
        {
            int deltaX = input.ClientX - lastDragX;
            int deltaY = input.ClientY - lastDragY;
            bool moved = windowState.MoveByPixels(deltaX, deltaY, Host.SetBounds);
            if (moved)
            {
                lastDragX = input.ClientX - deltaX;
                lastDragY = input.ClientY - deltaY;
            }
            else
            {
                lastDragX = input.ClientX;
                lastDragY = input.ClientY;
            }

            return moved;
        }

        if (input.Kind == WindowsUiInputKind.PointerUp)
        {
            if (draggingWindow)
            {
                draggingWindow = false;
                pressedElementPath = null;
                return true;
            }

            if (pressedElementPath is not null)
            {
                feedbackElementPath = pressedElementPath;
                pressedElementPath = null;
            }
        }

        return false;
    }

    
    private static void Button(UiBuilder ui, string id, string label, string action, DrawColor color,
        float? height = null)
    {
        using (ui.OpenElement(id, new()
               {
                   Layout = new(ElementDirection.Row, Padding: 10)
                   {
                       Width = ElementSize.Fit,
                       Height = height is { } fixedHeight ? ElementSize.Fixed(fixedHeight) : ElementSize.Grow
                   },
                   Background = new(color, 7),
                   Interaction = new(action, 7)
               }))
        {
            Label(ui, "label", label, TextStyles.ButtonStyle, ColorPalette.Foreground);
        }
    }
    
    private static void Label(UiBuilder ui, string id, string content, TextStyle style, DrawColor color,
        bool growWidth = false, bool wrap = false, float? fixedWidth = null)
    {
        using (ui.OpenElement(id, new()
               {
                   Layout = new()
                   {
                       Width = fixedWidth is { } width
                           ? ElementSize.Fixed(width)
                           : growWidth
                               ? ElementSize.Grow
                               : ElementSize.Fit
                   },
                   Text = new(content, style, color, wrap)
               }))
        {
        }
    }

    private static void Spacer(UiBuilder ui, string id, bool growHeight = false)
    {
        using (ui.OpenElement(id, new()
               {
                   Layout = new()
                   {
                       Width = growHeight ? ElementSize.Fit : ElementSize.Grow,
                       Height = growHeight ? ElementSize.Grow : ElementSize.Fit
                   }
               }))
        {
        }
    }
}

static class ColorPalette
{
    public static readonly DrawColor Foreground = new(.93f, .95f, .99f);
    public static readonly DrawColor Muted = new(.66f, .72f, .82f);
    public static readonly DrawColor Surface = new(.07f, .09f, .14f);
    public static readonly DrawColor ViewportSurface = new(.035f, .045f, .075f);
    public static readonly DrawColor PanelBorder = new(.20f, .25f, .36f);
}

static class TextStyles
{
    public static readonly TextStyle HeadingStyle = new("Segoe UI", 23, 600);
    public static readonly TextStyle BodyStyle = new("Segoe UI", 15);
    public static readonly TextStyle DetailStyle = new("Segoe UI", 12);
    public static readonly TextStyle ButtonStyle = new("Segoe UI", 13, 600);

}