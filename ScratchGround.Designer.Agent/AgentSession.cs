using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace ScratchGround.Designer.Agent;

/// <summary>One connected web Designer: the hello and token check, then requests until the socket closes, with
/// changes on disk pushed as they happen.</summary>
internal sealed class AgentSession(WebSocket socket, ProjectFolder folder, string token, ProjectWatcher watcher, ILogger logger)
{
    private static readonly TimeSpan HelloTimeout = TimeSpan.FromSeconds(15);
    private readonly SemaphoreSlim sendLock = new(1, 1);

    internal async Task RunAsync(CancellationToken stopping)
    {
        using var helloTimeout = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        helloTimeout.CancelAfter(HelloTimeout);
        AgentMessage? hello;
        try
        {
            hello = await ReceiveAsync(helloTimeout.Token);
        }
        catch (OperationCanceledException)
        {
            await CloseAsync(WebSocketCloseStatus.PolicyViolation, "No hello.");
            return;
        }

        if (hello is not { Type: "hello" } || !AgentToken.Matches(token, hello.Token))
        {
            logger.LogWarning("Refused a connection with a wrong or missing token.");
            await SendAsync(new AgentMessage { Type = "error", Code = "token", Message = "The agent's token doesn't match." });
            await CloseAsync(WebSocketCloseStatus.PolicyViolation, "Wrong token.");
            return;
        }

        await SendAsync(new AgentMessage
        {
            Type = "welcome",
            Project = folder.Name,
            ProjectFile = folder.ProjectFile,
            Files = folder.List().ToArray()
        });
        logger.LogInformation("Web Designer connected.");

        watcher.Changed += OnChanged;
        try
        {
            while (!stopping.IsCancellationRequested && socket.State == WebSocketState.Open)
            {
                AgentMessage? request = await ReceiveAsync(stopping);
                if (request is null)
                {
                    break;
                }

                await SendAsync(Handle(request));
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
        {
        }
        finally
        {
            watcher.Changed -= OnChanged;
            logger.LogInformation("Web Designer disconnected.");
        }
    }

    internal AgentMessage Handle(AgentMessage request)
    {
        try
        {
            switch (request.Type)
            {
                case "ping":
                    return new AgentMessage { Type = "pong", Id = request.Id };

                case "read":
                    return new AgentMessage
                    {
                        Type = "files",
                        Id = request.Id,
                        Files = (request.Paths ?? []).Select(path =>
                            new AgentFile(path, folder.IdOf(path), folder.IdOf(path) is null ? null : folder.Read(path))).ToArray()
                    };

                case "write":
                    string id = folder.Write(request.Path ?? "", request.Text ?? "", request.BaseId);
                    logger.LogInformation("Saved {Path}", request.Path);
                    return new AgentMessage { Type = "written", Id = request.Id, Path = request.Path, Files = [new AgentFile(request.Path!, id)] };

                case "delete":
                    folder.Delete(request.Path ?? "", request.BaseId);
                    logger.LogInformation("Deleted {Path}", request.Path);
                    return new AgentMessage { Type = "deleted", Id = request.Id, Path = request.Path };

                default:
                    return Error(request, "unknown", $"Unknown message '{request.Type}'.");
            }
        }
        catch (ConflictException ex)
        {
            return Error(request, "conflict", ex.Message);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or InvalidOperationException)
        {
            return Error(request, "refused", ex.Message);
        }
    }

    private static AgentMessage Error(AgentMessage request, string code, string message) =>
        new() { Type = "error", Id = request.Id, Path = request.Path, Code = code, Message = message };

    private async void OnChanged(IReadOnlyList<string> paths)
    {
        try
        {
            AgentFile[] files = paths.Select(path => new AgentFile(path, folder.IdOf(path))).ToArray();
            await SendAsync(new AgentMessage { Type = "changed", Files = files });
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Couldn't send a change.");
        }
    }

    private async Task<AgentMessage?> ReceiveAsync(CancellationToken cancellation)
    {
        var buffer = new byte[64 * 1024];
        using var message = new MemoryStream();
        while (true)
        {
            WebSocketReceiveResult result = await socket.ReceiveAsync(buffer, cancellation);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            message.Write(buffer, 0, result.Count);
            if (message.Length > 16 * 1024 * 1024)
            {
                throw new WebSocketException("Message too large.");
            }

            if (result.EndOfMessage)
            {
                return JsonSerializer.Deserialize(message.ToArray(), AgentJson.Default.AgentMessage);
            }
        }
    }

    private async Task SendAsync(AgentMessage message)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(message, AgentJson.Default.AgentMessage);
        await sendLock.WaitAsync();
        try
        {
            if (socket.State == WebSocketState.Open)
            {
                await socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);
            }
        }
        finally
        {
            sendLock.Release();
        }
    }

    private async Task CloseAsync(WebSocketCloseStatus status, string reason)
    {
        if (socket.State == WebSocketState.Open)
        {
            await socket.CloseAsync(status, reason, CancellationToken.None);
        }
    }
}
