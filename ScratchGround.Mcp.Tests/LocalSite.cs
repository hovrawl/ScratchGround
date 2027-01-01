using System.Net;

namespace ScratchGround.Mcp.Tests;

/// <summary>A folder on a small web server on this computer, as a dev server shows a page. A page a browser didn't get
/// from this computer may not open a connection to it.</summary>
internal sealed class LocalSite : IDisposable
{
    private readonly HttpListener listener = new();
    private readonly string root;

    internal LocalSite(string folder)
    {
        root = Path.GetFullPath(folder);
        Address = $"http://localhost:{FreePort()}";
        listener.Prefixes.Add(Address + "/");
        listener.Start();
        _ = ServeAsync();
    }

    internal string Address { get; }

    public void Dispose() => listener.Close();

    private async Task ServeAsync()
    {
        while (listener.IsListening)
        {
            HttpListenerContext request;
            try
            {
                request = await listener.GetContextAsync();
            }
            catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException)
            {
                return;
            }

            string path = request.Request.Url!.AbsolutePath.TrimStart('/');
            string file = Path.GetFullPath(Path.Combine(root, path.Length == 0 ? "index.html" : path));
            using HttpListenerResponse response = request.Response;
            if (!file.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(file))
            {
                response.StatusCode = 404;
                continue;
            }

            response.ContentType = Path.GetExtension(file) switch
            {
                ".html" => "text/html; charset=utf-8",
                ".js" or ".mjs" => "text/javascript",
                ".css" => "text/css",
                ".json" => "application/json",
                ".wasm" => "application/wasm",
                _ => "application/octet-stream"
            };
            await response.OutputStream.WriteAsync(await File.ReadAllBytesAsync(file));
        }
    }

    private static int FreePort()
    {
        using var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }
}
