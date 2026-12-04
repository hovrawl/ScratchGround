using ScratchGround;

namespace ScratchGround.Visualiser;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        using var window = new VisualiserWindow();
        return window.Run();
    }
}