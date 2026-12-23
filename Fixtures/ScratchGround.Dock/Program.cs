using ScratchGround;

namespace ScratchGround.Dock;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        using var window = new DockWindow();
        return window.Run();
    }
}