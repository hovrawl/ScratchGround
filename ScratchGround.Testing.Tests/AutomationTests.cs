using ScratchGround.Automation;
using ScratchGround.Testing;
using ScratchGround.Web.Scenes;
using Xunit;

namespace ScratchGround.Testing.Tests;

/// <summary>What a live app sends to a test has to answer the same questions the app's own frame does.</summary>
public class AutomationTests
{
    [Fact]
    public async Task AFrameSentAndReadBackReadsTheSame()
    {
        await using HeadlessApp app = HeadlessApp.Start(() => new DemoCanvas("app", "a test"), new HeadlessOptions(390, 844));

        ElementFrame read = Sent(app, "frame");

        Assert.Equal(app.Tree(), UiTree.Write(read));
        Assert.Equal(app.Frame.Viewport, read.Viewport);
        Assert.Equal(app.Frame.Elements.Select(element => (element.Path, element.Id, element.Bounds)),
            read.Elements.Select(element => (element.Path, element.Id, element.Bounds)));
    }

    [Theory]
    [InlineData(390, 844)]
    [InlineData(1280, 800)]
    public async Task AFrameReadBackHitTestsTheSame(float width, float height)
    {
        await using HeadlessApp app = HeadlessApp.Start(() => new DemoCanvas("app", "a test"), new HeadlessOptions(width, height));
        ElementFrame read = Sent(app, "frame");

        for (float y = 3; y < height; y += 11)
        {
            for (float x = 3; x < width; x += 11)
            {
                Assert.Equal(app.Frame.HitTest(x, y)?.Path, read.HitTest(x, y)?.Path);
            }
        }
    }

    [Fact]
    public async Task AFrameReadBackFindsTheSameOverflow()
    {
        await using HeadlessApp app = HeadlessApp.Start(() => new DemoCanvas("app", "a test"), new HeadlessOptions(200, 300));
        ElementFrame arranged = await app.ArrangedAsync();
        await app.ResizeAsync(180, 260);

        IReadOnlyList<LayoutOverflow> here = await app.FindOverflowAsync();
        IReadOnlyList<LayoutOverflow> read = Read(app, "arranged").FindOverflow();

        Assert.NotNull(arranged);
        Assert.NotEmpty(here);
        Assert.Equal(here.Select(Line), read.Select(Line));

        static string Line(LayoutOverflow finding) =>
            $"{finding.Grade} {finding.Axis} {finding.Amount:0.##} {finding.Container?.Path} {string.Join(',', finding.Elements.Select(element => element.Path))}";
    }

    [Fact]
    public async Task ARequestThatMakesNoSenseIsAnsweredWithAnError()
    {
        await using HeadlessApp app = HeadlessApp.Start(() => new DemoCanvas("app", "a test"));
        AutomationSession session = Session(app);

        Assert.Contains("\"error\"", session.Answer("{\"op\":\"fly\"}"));
        Assert.Contains("\"error\"", session.Answer("not json"));
    }

    private static AutomationSession Session(HeadlessApp app)
    {
        AutomationSession? session = null;
        app.Use(host => session = new AutomationSession(host));
        return session!;
    }

    private static ElementFrame Sent(HeadlessApp app, string op) => Parse(Session(app).Answer($$"""{"op":"{{op}}"}"""));

    private static ElementFrame Read(HeadlessApp app, string op)
    {
        // Attaching takes over the watch, so draw a frame with it on.
        AutomationSession session = Session(app);
        app.ResizeAsync(181, 260).GetAwaiter().GetResult();
        app.ResizeAsync(180, 260).GetAwaiter().GetResult();
        return Parse(session.Answer($$"""{"op":"{{op}}"}"""));
    }

    private static ElementFrame Parse(string answer) =>
        FrameWire.Read(System.Text.Json.JsonDocument.Parse(answer).RootElement.GetProperty("frame"));
}
