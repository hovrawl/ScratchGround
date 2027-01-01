using ScratchGround.Testing;
using ScratchGround.Web.Scenes;

namespace ScratchGround.Mcp.Tests;

/// <summary>The web demo running headless, seen by the automation as if it were in a page: same canvas, same host, frames
/// drawn as they are asked for. Its picture is plain blue.</summary>
internal sealed class DemoHost : IUiAutomationHost, IAsyncDisposable
{
    private const int Width = 390, Height = 844;

    private readonly HeadlessApp app = HeadlessApp.Start(() => new DemoCanvas("demo", "a test"), new HeadlessOptions(Width, Height));

    public ValueTask DisposeAsync() => app.DisposeAsync();

    string IUiAutomationHost.AutomationName => "demo";
    ElementFrame? IUiAutomationHost.PresentedFrame => app.Frame;
    float IUiAutomationHost.PixelScale => 1;
    bool IUiAutomationHost.IsAnimating => app.IsAnimating;
    bool IUiAutomationHost.IsFramePending => false;
    Exception? IUiAutomationHost.StoppedBy => null;
    void IUiAutomationHost.WatchArranged(Action<ElementFrame>? arranged) => app.Use(host => host.WatchArranged(arranged));

    void IUiAutomationHost.Automate(in AutomatedInput input)
    {
        AutomatedInput given = input;
        app.Use(host => host.Automate(given));
    }

    async Task IUiAutomationHost.AutomateAsync(Action action)
    {
        action();
        // A page would draw by itself.
        await app.PassAsync(1 / 60d);
    }

    (int Width, int Height, byte[] Rgba)? IUiAutomationHost.DrawPicture()
    {
        byte[] rgba = new byte[Width * Height * 4];
        for (int at = 0; at < rgba.Length; at += 4)
        {
            (rgba[at + 2], rgba[at + 3]) = (255, 255);
        }

        return (Width, Height, rgba);
    }
}
