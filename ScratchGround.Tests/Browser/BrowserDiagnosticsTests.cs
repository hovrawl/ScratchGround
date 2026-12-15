using Microsoft.Extensions.Logging;
using ScratchGround.Browser.Starling;
using ScratchGround.Browser.Starling.Diagnostics;
using ScratchGround.Browser.Starling.Engine;
using ScratchGround.Browser.Starling.Tabs;

namespace ScratchGround.Tests.Browser;

[CollectionDefinition(nameof(BrowserDiagnosticsCollection), DisableParallelization = true)]
public sealed class BrowserDiagnosticsCollection;

[Collection(nameof(BrowserDiagnosticsCollection))]
public sealed class BrowserDiagnosticsTests : IDisposable
{
    private readonly StringWriter capture = new();

    public BrowserDiagnosticsTests()
    {
        BrowserDiagnostics.Configure(enableVerbose: false, writer: capture);
    }

    public void Dispose()
    {
        BrowserDiagnostics.Configure(enableVerbose: false, writer: null);
        capture.Dispose();
    }

    [Fact]
    public void LoggerFactory_FiltersStarlingInfoByDefault_AndLogsWarningsAndErrors()
    {
        ILogger starlingLogger = BrowserDiagnostics.LoggerFactory.CreateLogger("Starling.Js.Runtime");
        ILogger browserLogger = BrowserDiagnostics.LoggerFactory.CreateLogger("Browser.Nav");

        starlingLogger.LogInformation("ignored info");
        starlingLogger.LogWarning("js warning");
        browserLogger.LogInformation("nav started");

        string output = capture.ToString();
        Assert.DoesNotContain("ignored info", output);
        Assert.Contains("[WARN] [Starling.Runtime] js warning", output);
        Assert.Contains("[INFO] [Browser.Nav] nav started", output);
    }

    [Fact]
    public void LoggerFactory_VerboseModeIncludesStarlingDebugAndInfo()
    {
        BrowserDiagnostics.Configure(enableVerbose: true, writer: capture);
        ILogger starlingLogger = BrowserDiagnostics.LoggerFactory.CreateLogger("Starling.Net.HttpClient");

        starlingLogger.LogDebug("request headers");
        starlingLogger.LogInformation("response 200");

        string output = capture.ToString();
        Assert.Contains("[DBUG] [Starling.HttpClient] request headers", output);
        Assert.Contains("[INFO] [Starling.HttpClient] response 200", output);
    }

    [Fact]
    public void LogError_IncludesFullExceptionDetails()
    {
        Exception caught;
        try
        {
            throw new InvalidOperationException("boom from engine");
        }
        catch (Exception ex)
        {
            caught = ex;
        }

        BrowserDiagnostics.LogError("Browser.PageHost", "Failed to render", caught);

        string output = capture.ToString();
        Assert.Contains("[ERR ] [Browser.PageHost] Failed to render", output);
        Assert.Contains("System.InvalidOperationException: boom from engine", output);
        Assert.Contains(nameof(LogError_IncludesFullExceptionDetails), output);
    }

    [Fact]
    public async Task TabWorker_LogsUnhandledSessionExceptionsToDiagnostics()
    {
        var session = new ThrowingPageSession();
        await using var worker = new TabWorker(session, TabLifecycleState.Active);

        worker.Navigate("https://broken.example/");
        await worker.FlushAsync();

        string output = capture.ToString();
        Assert.Contains("[ERR ] [Browser.Worker]", output);
        Assert.Contains("InvalidOperationException: simulated crash", output);
        Assert.Equal("simulated crash", worker.LatestSnapshot.ErrorMessage);
    }

    [Fact]
    public void LaunchOptions_ParsesVerboseFlags()
    {
        Assert.False(BrowserLaunchOptions.Parse([]).Verbose);
        Assert.True(BrowserLaunchOptions.Parse(["--verbose"]).Verbose);
        Assert.True(BrowserLaunchOptions.Parse(["-v", "--minimal", "https://example.com"]).Verbose);
    }

    private sealed class ThrowingPageSession : IBrowserPageSession
    {
        public Task<BrowserPageResult> NavigateAsync(string url, CancellationToken ct)
            => throw new InvalidOperationException("simulated crash");

        public Task<BrowserPageResult> BackAsync(CancellationToken ct) => Task.FromResult(BrowserPageResult.Fail("nope"));
        public Task<BrowserPageResult> ForwardAsync(CancellationToken ct) => Task.FromResult(BrowserPageResult.Fail("nope"));
        public Task<BrowserPageResult> ReloadAsync(CancellationToken ct) => Task.FromResult(BrowserPageResult.Fail("nope"));
        public Task<BrowserPageState> ResizeAsync(int cssWidth, int cssHeight, CancellationToken ct) => Task.FromResult(BrowserPageState.Empty);
        public Task<BrowserPageState> SetDeviceScaleAsync(double scale, CancellationToken ct) => Task.FromResult(BrowserPageState.Empty);
        public Task<BrowserPageState> ScrollToAsync(double x, double y, CancellationToken ct) => Task.FromResult(BrowserPageState.Empty);
        public Task<BrowserPageState> ScrollAsync(double x, double y, double deltaX, double deltaY, CancellationToken ct) => Task.FromResult(BrowserPageState.Empty);
        public Task<BrowserPageState> MoveAsync(double x, double y, CancellationToken ct) => Task.FromResult(BrowserPageState.Empty);
        public Task<BrowserPageState> MouseDownAsync(double x, double y, int button, bool shift, bool ctrl, bool alt, CancellationToken ct) => Task.FromResult(BrowserPageState.Empty);
        public Task<BrowserPageResult> MouseUpAsync(double x, double y, int button, bool shift, bool ctrl, bool alt, CancellationToken ct) => Task.FromResult(BrowserPageResult.Ok(BrowserPageState.Empty));
        public Task<BrowserPageState> TypeTextAsync(string text, CancellationToken ct) => Task.FromResult(BrowserPageState.Empty);
        public Task<BrowserPageState> PressKeyAsync(string key, bool shift, bool ctrl, bool alt, CancellationToken ct) => Task.FromResult(BrowserPageState.Empty);
        public Task<BrowserPageState> AdvanceAsync(long? elapsedMs, CancellationToken ct) => Task.FromResult(BrowserPageState.Empty);
        public Task<bool> NeedsRenderAsync(CancellationToken ct) => Task.FromResult(false);
        public Task<RgbaFrame> RenderAsync(CancellationToken ct) => Task.FromResult(new RgbaFrame(1, 1, [0, 0, 0, 255]));
        public Task<BrowserPageState> GetStateAsync(CancellationToken ct) => Task.FromResult(BrowserPageState.Empty);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
