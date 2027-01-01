using System.IO.Pipelines;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using ScratchGround.Automation;

namespace ScratchGround.Mcp.Tests;

/// <summary>An assistant talking to the server, with the demo connected as an app somebody has open.</summary>
internal sealed class Session : IAsyncDisposable
{
    private readonly DemoHost demo = new();
    private readonly CancellationTokenSource stop = new();
    private McpServer server = null!;
    private McpClient client = null!;

    private Session(AppsFile file) => Apps = new RunningApps(file);

    internal RunningApps Apps { get; }

    internal static async Task<Session> StartAsync(AppsFile? file = null, bool connect = true)
    {
        var session = new Session(file ?? new AppsFile());
        var toServer = new Pipe();
        var toClient = new Pipe();
        session.server = AppServer.Create(new StreamServerTransport(toServer.Reader.AsStream(), toClient.Writer.AsStream()), session.Apps);
        _ = session.server.RunAsync(session.stop.Token);
        session.client = await McpClient.CreateAsync(new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream()));
        if (connect)
        {
            _ = session.Apps.OpenLink.RunAsync(new AutomationSession(session.demo));
            for (int tries = 0; session.Apps.All.Count == 0 && tries < 500; tries++)
            {
                await Task.Delay(10);
            }
        }

        return session;
    }

    /// <summary>Calls a tool and returns its text, which must be an answer.</summary>
    internal async Task<string> CallAsync(string tool, params (string Name, object? Value)[] arguments)
    {
        CallToolResult result = await ResultAsync(tool, arguments);
        Assert.True(result.IsError != true, Text(result));
        return Text(result);
    }

    /// <summary>Calls a tool that must fail, and returns why it says it did.</summary>
    internal async Task<string> FailAsync(string tool, params (string Name, object? Value)[] arguments)
    {
        CallToolResult result = await ResultAsync(tool, arguments);
        Assert.True(result.IsError == true, Text(result));
        return Text(result);
    }

    internal async Task<CallToolResult> ResultAsync(string tool, params (string Name, object? Value)[] arguments) =>
        await client.CallToolAsync(tool, arguments.ToDictionary(argument => argument.Name, argument => argument.Value));

    public async ValueTask DisposeAsync()
    {
        await client.DisposeAsync();
        stop.Cancel();
        await server.DisposeAsync();
        await Apps.DisposeAsync();
        await demo.DisposeAsync();
    }

    private static string Text(CallToolResult result) => string.Join('\n', result.Content.OfType<TextContentBlock>().Select(block => block.Text));
}
