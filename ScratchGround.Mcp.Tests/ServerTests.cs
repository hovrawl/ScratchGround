using ModelContextProtocol.Protocol;
using ScratchGround.Automation;

namespace ScratchGround.Mcp.Tests;

public sealed class ServerTests
{
    [Fact]
    public async Task AnAssistantReadsAndUsesAnAppThatConnected()
    {
        await using Session session = await Session.StartAsync();
        Assert.Contains("demo, in somebody's own window or tab", await session.CallAsync("apps"));
        Assert.Contains("increment [increment]", await session.CallAsync("tree"));

        string tapped = await session.CallAsync("tap", ("target", "increment"));
        Assert.Contains("\"Clicked 1 time\"", tapped);
        Assert.Contains("\"Clicked 0 times\"", tapped);

        await session.CallAsync("type", ("text", "Hello 42"), ("into", "name"), ("replace", true));
        Assert.Contains("\"Hello 42\"", await session.CallAsync("tree"));

        await session.CallAsync("press_key", ("key", "Backspace"));
        Assert.Contains("text: Hello 4\n", await session.CallAsync("inspect", ("target", "name")));
    }

    [Fact]
    public async Task AnElementOutOfViewIsScrolledTo()
    {
        await using Session session = await Session.StartAsync();
        Assert.Contains("out of view", await session.FailAsync("tap", ("target", "swatch-11")));
        await session.CallAsync("scroll", ("target", "swatch-11"));
        await session.CallAsync("tap", ("target", "swatch-11"), ("pointer", "touch"));
        Assert.Contains("Colour 12", await session.CallAsync("tree", ("within", "status")));
    }

    [Fact]
    public async Task APictureIsOfTheAppOrOfOneElement()
    {
        await using Session session = await Session.StartAsync();
        Png whole = Picture(await session.ResultAsync("screenshot"));
        Assert.Equal((390, 844), (whole.Width, whole.Height));

        Png part = Picture(await session.ResultAsync("screenshot", ("target", "increment")));
        Assert.InRange(part.Width, 40, 300);
        Assert.InRange(part.Height, 20, 80);

        static Png Picture(CallToolResult result)
        {
            ImageContentBlock image = Assert.IsType<ImageContentBlock>(result.Content[0]);
            Assert.Equal("image/png", image.MimeType);
            return Png.Decode(image.DecodedData.Span);
        }
    }

    [Fact]
    public async Task AnElementIsNamedByWhatItIs()
    {
        await using Session session = await Session.StartAsync();
        Assert.Contains("Clicked 1 time", await session.CallAsync("tap", ("target", "role=button:Clicked 0 times")));
        await session.CallAsync("type", ("text", "Ada"), ("into", "name"), ("replace", true));

        // Being an editor, its value and that it has the keyboard are known without the app saying so.
        string field = await session.CallAsync("inspect", ("target", "role=text box[0]"));
        Assert.Contains("role: text box", field);
        Assert.Contains("value: Ada", field);
        Assert.Contains("state: focused", field);
        Assert.Contains("\"Ada\" text box (focused)", await session.CallAsync("tree"));
        Assert.Contains("'knob' isn't a role", await session.FailAsync("tap", ("target", "role=knob")));
    }

    [Fact]
    public async Task WaitingSaysWhatNeverCame()
    {
        await using Session session = await Session.StartAsync();
        await session.CallAsync("wait", ("text", "Clicked 0"));
        Assert.Contains("Waited 0.2 s for \"Saved\"", await session.FailAsync("wait", ("text", "Saved"), ("seconds", 0.2)));
    }

    [Fact]
    public async Task OnlyWhatTheProjectListsCanBeStarted()
    {
        await using Session session = await Session.StartAsync(connect: false);
        Assert.Contains("No app is running", await session.FailAsync("tree"));
        Assert.Contains("doesn't list an app called calc", await session.FailAsync("start_app", ("name", "calc")));
    }

    [Fact]
    public async Task AProgramThatNeverConnectsSaysWhatItWrote()
    {
        var file = new AppsFile { Apps = { ["broken"] = new AppEntry { Run = "dotnet", Arguments = ["no-such-command"] } } };
        await using Session session = await Session.StartAsync(file, connect: false);
        string why = await session.FailAsync("start_app", ("name", "broken"));
        Assert.Contains("broken ended before it connected", why);
        Assert.Contains("no-such-command", why);
    }

    [Fact]
    public async Task AStoppedAppIsGone()
    {
        await using Session session = await Session.StartAsync();
        await session.CallAsync("stop_app", ("name", "demo"));
        Assert.Contains("No app is running", await session.FailAsync("tree"));
    }

    [Theory]
    [InlineData("0123456789ABCDEF0123456789ABCDEF")]
    [InlineData("")]
    public async Task AnAppWithoutTheTokenIsTurnedAway(string token)
    {
        await using Session session = await Session.StartAsync(connect: false);
        await using var demo = new DemoHost();
        // Returns once it is hung up on.
        await (session.Apps.OpenLink with { Token = token }).RunAsync(new AutomationSession(demo));
        Assert.Empty(session.Apps.All);
    }

    [Theory]
    [InlineData("5178.0123456789ABCDEF", true)]
    [InlineData("example.com.0123456789ABCDEF", false)]
    [InlineData("5178@example.com.0123456789ABCDEF", false)]
    [InlineData("5178.0123456789ABCDEF/../x", false)]
    [InlineData("5178.short", false)]
    [InlineData("99999.0123456789ABCDEF", false)]
    [InlineData(null, false)]
    public void AConnectionCanOnlyNameAPortOnThisComputer(string? text, bool good) =>
        Assert.Equal(good, AutomationLink.TryParse(text, out _));

    [Fact]
    public void TheAppsFileSaysWhatIsWrongWithIt()
    {
        string file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, """{ "apps": { "web": { "site": "wwwroot", "canvas": "main" }, "desktop": { "run": "dotnet", "arguments": ["run"] } } }""");
            Assert.Equal(["web", "desktop"], AppsFile.Read(file).Apps.Keys);
            File.WriteAllText(file, """{ "apps": { "web": { } } }""");
            Assert.Contains("'web' needs either", Assert.Throws<InvalidDataException>(() => AppsFile.Read(file)).Message);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
