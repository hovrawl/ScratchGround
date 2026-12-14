using ScratchGround.Emoter.Ui;

namespace ScratchGround.Emoter;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        using EmoterWindow window = new();
        return window.Run();
    }
}
