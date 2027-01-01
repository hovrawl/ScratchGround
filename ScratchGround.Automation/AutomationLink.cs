using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net.WebSockets;
using System.Text;

namespace ScratchGround.Automation;

/// <summary>The app's end of a connection to a tool on the same computer. The app calls the tool, never the other way
/// round, so an app opens no port.</summary>
/// <param name="Port">The tool's port on this computer.</param>
/// <param name="Token">What the tool knows its apps by. Anything without it is turned away.</param>
internal sealed record AutomationLink(int Port, string Token)
{
    /// <summary>Reads <c>port.token</c>. There is no way to name another computer.</summary>
    internal static bool TryParse(string? text, [NotNullWhen(true)] out AutomationLink? link)
    {
        link = null;
        if (text?.Split('.') is not [{ } port, { Length: >= 16 } token] ||
            !int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number is 0 or > 65535 ||
            !token.All(char.IsAsciiLetterOrDigit))
        {
            return false;
        }

        link = new AutomationLink(number, token);
        return true;
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Port}.{Token}");

    /// <summary>Connects and answers the tool until it goes away.</summary>
    internal async Task RunAsync(AutomationSession session)
    {
        try
        {
            using var socket = new ClientWebSocket();
            await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{Port}/{Token}?name={Uri.EscapeDataString(session.Name)}"),
                CancellationToken.None);
            // One request at a time, so an app handles a test's steps in the order they were made.
            while (await ReceiveAsync(socket, CancellationToken.None) is { } request)
            {
                await SendAsync(socket, await session.AnswerAsync(request), CancellationToken.None);
            }
        }
        catch (Exception exception) when (exception is WebSocketException or IOException or OperationCanceledException)
        {
            // The tool isn't there, or has gone. The app carries on without it.
            Console.WriteLine($"ScratchGround.Automation: no tool at {Port} on this computer ({exception.Message})");
        }
    }

    internal static Task SendAsync(WebSocket socket, string message, CancellationToken cancel) =>
        socket.SendAsync(Encoding.UTF8.GetBytes(message), WebSocketMessageType.Text, endOfMessage: true, cancel);

    /// <summary>The next whole message, or null when the other end has closed.</summary>
    internal static async Task<string?> ReceiveAsync(WebSocket socket, CancellationToken cancel)
    {
        byte[] buffer = new byte[16 * 1024];
        using var message = new MemoryStream();
        while (true)
        {
            WebSocketReceiveResult part = await socket.ReceiveAsync(buffer, cancel);
            if (part.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            message.Write(buffer, 0, part.Count);
            if (part.EndOfMessage)
            {
                return Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
            }
        }
    }
}
