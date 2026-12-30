using System.Diagnostics;
using System.Net.WebSockets;
using System.Text.Json;
using ScratchGround.Automation;
using ScratchGround.Testing;

namespace ScratchGround.Mcp;

/// <summary>A running app that connected by itself: a window, or a page in somebody's own browser. It is used from inside,
/// so a person can carry on with their mouse meanwhile.</summary>
internal sealed class LiveApp(string name, WebSocket socket) : UiApp
{
    // Long enough for a picture of a big window, short enough to notice an app that hangs or a tab in the background.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    private readonly SemaphoreSlim turn = new(1);
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private ElementFrame? frame;
    private bool busy;

    internal string Name => name;

    internal bool IsConnected => socket.State == WebSocketState.Open;

    public override ElementFrame Frame => frame ?? throw new InvalidOperationException("The app has not drawn a frame.");

    public override double Now => clock.Elapsed.TotalSeconds;

    public override bool IsBusy => busy;

    internal override ElementFrame? FrameOrNull => frame;

    internal override string PictureSet => "live";

    // Leaves the app running: it was there before this was.
    public override ValueTask DisposeAsync()
    {
        socket.Abort();
        return ValueTask.CompletedTask;
    }

    internal override async Task InputAsync(AutomatedInput input) =>
        (await AskAsync("input", input)).Dispose();

    internal override Task PassAsync(double seconds) =>
        seconds <= 0 ? Task.CompletedTask : Task.Delay(TimeSpan.FromSeconds(seconds));

    internal override async Task CatchUpAsync()
    {
        using JsonDocument answer = await AskAsync("catchUp");
        JsonElement root = answer.RootElement;
        busy = root.GetProperty("animating").GetBoolean() || root.GetProperty("pending").GetBoolean();
        if (root.TryGetProperty("frame", out JsonElement drawn))
        {
            frame = FrameWire.Read(drawn);
        }

        if (root.TryGetProperty("stopped", out JsonElement stopped))
        {
            throw Failure($"The app threw and stopped: {stopped.GetString()}");
        }
    }

    internal override async Task<ElementFrame> ArrangedAsync()
    {
        using JsonDocument answer = await AskAsync("arranged");
        return FrameWire.Read(answer.RootElement.GetProperty("frame"));
    }

    internal override async Task<byte[]?> TakePictureAsync()
    {
        using JsonDocument answer = await AskAsync("picture");
        return answer.RootElement.GetProperty("png").GetBytesFromBase64();
    }

    private async Task<JsonDocument> AskAsync(string op, AutomatedInput? input = null)
    {
        string request = input is { } given
            ? $$"""{"op":"{{op}}","input":{{JsonSerializer.Serialize(given, AutomationJson.Default.AutomatedInput)}}}"""
            : $$"""{"op":"{{op}}"}""";
        await turn.WaitAsync();
        try
        {
            using var patience = new CancellationTokenSource(Patience);
            await AutomationLink.SendAsync(socket, request, patience.Token);
            string answer = await AutomationLink.ReceiveAsync(socket, patience.Token) ?? throw Gone(null);
            JsonDocument document = JsonDocument.Parse(answer);
            if (document.RootElement.TryGetProperty("error", out JsonElement error))
            {
                using (document)
                {
                    throw new NotSupportedException(error.GetString());
                }
            }

            return document;
        }
        catch (Exception exception) when (exception is WebSocketException or IOException or ObjectDisposedException)
        {
            throw Gone(exception);
        }
        catch (OperationCanceledException exception)
        {
            // An answer that comes late would be taken for the next one's.
            socket.Abort();
            throw new UiTestException($"{name} didn't answer within {Patience.TotalSeconds:0} s, so the connection was dropped. " +
                                      "A page in a background tab doesn't draw: bring it to the front and load it again.", exception);
        }
        finally
        {
            turn.Release();
        }
    }

    private UiTestException Gone(Exception? why) => new($"{name} has closed or lost its connection.", why);
}
