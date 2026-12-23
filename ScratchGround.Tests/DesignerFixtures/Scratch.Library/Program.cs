namespace Scratch.Library;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        using var window = new LibraryWindow();
        return window.Run();
    }
}