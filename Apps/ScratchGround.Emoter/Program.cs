using ScratchGround.Emoter.Ui;
using ScratchGround.Emoter.Windows;

namespace ScratchGround.Emoter;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        using SingleInstanceGuard? instanceGuard = SingleInstanceGuard.TryAcquire();
        if (instanceGuard is null)
        {
            return 0;
        }

        using EmoterWindow window = new(instanceGuard);
        return window.Run();
    }
}
