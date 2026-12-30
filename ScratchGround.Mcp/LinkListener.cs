using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using ScratchGround.Automation;

namespace ScratchGround.Mcp;

/// <summary>Where running apps connect: a port only this computer can reach, and only with a token this run made up.
/// </summary>
internal sealed class LinkListener : IDisposable
{
    private readonly TcpListener listener;
    private readonly CancellationTokenSource stop = new();
    private readonly Action<string, string, WebSocket> connected;
    private readonly HashSet<string> tokens = [];

    /// <param name="connected">Called with the token an app used, its name and the connection.</param>
    /// <param name="port">The port, or 0 for any that is free.</param>
    internal LinkListener(Action<string, string, WebSocket> connected, int port = 0)
    {
        this.connected = connected;
        listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        _ = AcceptAsync();
    }

    /// <summary>Makes a way in for one app or for any number, as the caller likes.</summary>
    internal AutomationLink NewLink()
    {
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        lock (tokens)
        {
            tokens.Add(token);
        }

        return new AutomationLink(((IPEndPoint)listener.LocalEndpoint).Port, token);
    }

    public void Dispose()
    {
        stop.Cancel();
        listener.Stop();
    }

    private async Task AcceptAsync()
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(stop.Token);
            }
            catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }

            _ = GreetAsync(client);
        }
    }

    // A WebSocket handshake: read the request, check the token, answer. Anything odd is hung up on without a word.
    private async Task GreetAsync(TcpClient client)
    {
        try
        {
            NetworkStream stream = client.GetStream();
            using var patience = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            patience.CancelAfter(TimeSpan.FromSeconds(5));
            string request = await ReadRequestAsync(stream, patience.Token);
            string[] lines = request.Split("\r\n");
            string? key = lines.Select(line => line.Split(':', 2))
                .FirstOrDefault(header => header.Length == 2 && header[0].Equals("Sec-WebSocket-Key", StringComparison.OrdinalIgnoreCase))?[1].Trim();
            if (lines[0].Split(' ') is not ["GET", { } target, _] || key is null)
            {
                client.Dispose();
                return;
            }

            var address = new Uri(new Uri("http://localhost"), target);
            string token = address.AbsolutePath.TrimStart('/');
            bool known;
            lock (tokens)
            {
                known = tokens.Contains(token);
            }

            if (!known)
            {
                client.Dispose();
                return;
            }

            string accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
            await stream.WriteAsync(Encoding.ASCII.GetBytes(
                $"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n"),
                patience.Token);
            string name = address.Query.StartsWith("?name=", StringComparison.Ordinal) ? Uri.UnescapeDataString(address.Query[6..]) : "app";
            connected(token, name, WebSocket.CreateFromStream(stream, isServer: true, subProtocol: null, TimeSpan.FromSeconds(30)));
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException or UriFormatException or SocketException)
        {
            client.Dispose();
        }
    }

    private static async Task<string> ReadRequestAsync(NetworkStream stream, CancellationToken cancel)
    {
        byte[] buffer = new byte[8 * 1024];
        int length = 0;
        while (length < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(length), cancel);
            if (read == 0)
            {
                break;
            }

            length += read;
            if (buffer.AsSpan(0, length).EndsWith("\r\n\r\n"u8))
            {
                return Encoding.ASCII.GetString(buffer, 0, length);
            }
        }

        throw new IOException("Not a request.");
    }
}
