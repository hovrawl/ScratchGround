namespace ScratchGround.Designer;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        using var window = new DesignerWindow();
        return window.Run();
    }
}
