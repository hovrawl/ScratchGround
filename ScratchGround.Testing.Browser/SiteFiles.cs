using Microsoft.Playwright;

namespace ScratchGround.Testing;

/// <summary>A published site, handed to the browser file by file as it asks, so a test needs no server or port.</summary>
internal static class SiteFiles
{
    // Never leaves the machine: every request to it is answered here. localhost, so the page counts as secure.
    internal const string Origin = "http://localhost:51780";

    internal static async Task ServeAsync(IBrowserContext context, string folder)
    {
        string root = Path.GetFullPath(folder);
        await context.RouteAsync(url => url.StartsWith(Origin + "/", StringComparison.Ordinal), async route =>
        {
            string path = Uri.UnescapeDataString(new Uri(route.Request.Url).AbsolutePath).TrimStart('/');
            string file = Path.GetFullPath(Path.Combine(root, path));
            if (Directory.Exists(file))
            {
                file = Path.Combine(file, "index.html");
            }

            // Nothing outside the site's folder, whatever the page asks for.
            if (!file.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(file))
            {
                await route.FulfillAsync(new RouteFulfillOptions { Status = 404, Body = "Not found" });
                return;
            }

            await route.FulfillAsync(new RouteFulfillOptions { Status = 200, Path = file, ContentType = ContentType(file) });
        });
    }

    private static string ContentType(string file) => Path.GetExtension(file).ToLowerInvariant() switch
    {
        ".html" => "text/html; charset=utf-8",
        ".js" or ".mjs" => "text/javascript; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".json" or ".map" => "application/json",
        ".wasm" => "application/wasm",
        ".svg" => "image/svg+xml",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".ico" => "image/x-icon",
        ".woff2" => "font/woff2",
        ".woff" => "font/woff",
        ".ttf" => "font/ttf",
        _ => "application/octet-stream"
    };
}
