using ScratchGround;

namespace Scratch.Library;

public class LibraryWindow : WindowsUiWindow
{
    private const float WindowWidth = 1120;
    private const float WindowHeight = 720;

    public LibraryWindow() : base(CreateHostOptions())
    {
        
    }
    
    private static WindowsUiHostOptions CreateHostOptions()
    {
        (ScreenPixelRect bounds, _) = CurrentCursorMonitorPlacement();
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
        }
        
        return ui.Complete();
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