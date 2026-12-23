namespace ScratchGroundApp;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        using var window = new MainWindow();
        return window.Run();
    }
}
