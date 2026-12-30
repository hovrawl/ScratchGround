using System.Runtime.CompilerServices;
using ModelContextProtocol.Protocol;
using ScratchGround.Automation;
using ScratchGround.Testing;

namespace ScratchGround.Mcp.Tests;

/// <summary>The server with published apps on their real hosts. They need the web demo published to
/// <c>artifacts/testing-app</c> and Chromium, or the desktop Designer built with <c>-p:UiAutomation=true</c> on
/// Windows.</summary>
public sealed class RealAppTests
{
    private static readonly string Demo = Path.Combine(Repository(), "artifacts", "testing-app", "wwwroot");

    [Fact]
    [Trait("Needs", "browser")]
    public async Task AWebAppIsStartedUsedAndPictured()
    {
        var file = new AppsFile { Apps = { ["demo"] = new AppEntry { Site = Demo, Canvas = "app" } } };
        await using Session session = await Session.StartAsync(file, connect: false);
        Assert.Contains("Clicked 0 times", await session.CallAsync("start_app", ("name", "demo"), ("width", 390), ("height", 844), ("pixelRatio", 2)));
        Assert.Contains("Clicked 1 time", await session.CallAsync("tap", ("target", "increment"), ("pointer", "touch")));
        Assert.Equal("Everything fits.", await session.CallAsync("overflow"));
        Assert.Equal((780, 1688), Size(await session.ResultAsync("screenshot")));
        await session.CallAsync("stop_app", ("name", "demo"));
    }

    [Fact]
    [Trait("Needs", "browser")]
    public async Task APageSomebodyHasOpenConnectsByItsAddress()
    {
        await using Session session = await Session.StartAsync(connect: false);
        using var site = new LocalSite(Demo);
        await using BrowserApp page = await BrowserApp.StartAsync(
            new BrowserOptions(site.Address, "app") { Width = 800, Height = 600, Page = $"?scratchground={session.Apps.OpenLink}" });
        await ArriveAsync(session);
        Assert.True(session.Apps.All.Count == 1, "The page didn't connect. It wrote: " +
            string.Join(" | ", (await page.Page.ConsoleMessagesAsync()).Select(message => message.Text)));

        // The server uses the page from inside. What it does shows on the page.
        Assert.Contains("Clicked 1 time", await session.CallAsync("tap", ("target", "increment")));
        await session.CallAsync("type", ("text", "From outside 7"), ("into", "name"), ("replace", true));
        await page.AdvanceAsync(0.1);
        Assert.Equal("Clicked 1 time", page.Get("increment").Text);
        Assert.Equal("From outside 7", page.Get("name").Text);

        Png picture = Picture(await session.ResultAsync("screenshot"));
        Assert.Equal((800, 600), (picture.Width, picture.Height));
        Assert.True(picture.Rgba.Distinct().Count() > 50, "The picture is almost blank.");
    }

    [Fact]
    [Trait("Needs", "windows")]
    public async Task AWindowsAppIsStartedUsedAndPictured()
    {
        string designer = Path.Combine(Repository(), "ScratchGround.Designer", "bin", "Release", "net11.0-windows", "ScratchGround.Designer.exe");
        var file = new AppsFile { Apps = { ["designer"] = new AppEntry { Run = designer } } };
        await using Session session = await Session.StartAsync(file, connect: false);
        Assert.Contains("welcome-open-sample", await session.CallAsync("start_app", ("name", "designer"), ("width", 1200), ("height", 700)));
        await session.CallAsync("tap", ("target", "action=welcome-open-sample"));
        await session.CallAsync("tap", ("target", "action=select-node:root/toolbar"));
        await session.CallAsync("type", ("text", "header\n"), ("into", "row-id > inp"), ("replace", true));
        Assert.Contains("select-node:root/header", await session.CallAsync("tree"));
        Assert.Equal((1200, 700), Size(await session.ResultAsync("screenshot")));
        await session.CallAsync("stop_app", ("name", "designer"));
        Assert.Contains("No app is running", await session.FailAsync("tree"));
    }

    private static async Task ArriveAsync(Session session)
    {
        for (int tries = 0; session.Apps.All.Count == 0 && tries < 500; tries++)
        {
            await Task.Delay(20);
        }
    }

    private static (int Width, int Height) Size(CallToolResult result) => (Picture(result).Width, Picture(result).Height);

    private static Png Picture(CallToolResult result) => Png.Decode(Assert.IsType<ImageContentBlock>(result.Content[0]).DecodedData.Span);

    private static string Repository([CallerFilePath] string file = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, ".."));
}
