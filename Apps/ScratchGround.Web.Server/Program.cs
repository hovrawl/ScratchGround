using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

// The app owns this server: its page, its headers, its routes. ScratchGround's browser host only needs the published
// WebAssembly files (_framework/ and _content/) to be reachable from the page. The same demo built with NetWasm is
// served at /netwasm/ when its publish output is there, so the two builds can be compared side by side.
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
WebApplication app = builder.Build();

string clientRoot = Path.GetFullPath(app.Configuration["ClientRoot"] ??
                                     Path.Combine(app.Environment.ContentRootPath, "..", "..", "artifacts",
                                         "web-client", "wwwroot"));
if (!Directory.Exists(Path.Combine(clientRoot, "_framework")))
{
    app.Logger.LogError(
        "No published WebAssembly app at {ClientRoot}. Run: dotnet publish Apps/ScratchGround.Web.Client -c Release " +
        "-o artifacts/web-client (or pass --ClientRoot <folder holding _framework>).", clientRoot);
}

string netWasmRoot = Path.GetFullPath(app.Configuration["NetWasmRoot"] ??
                                      Path.Combine(app.Environment.ContentRootPath, "..", "..", "artifacts",
                                          "web-netwasm"));
bool hasNetWasm = File.Exists(Path.Combine(netWasmRoot, "index.html"));

// The browser Designer (ScratchGround.Designer.Web) is a static site of its own, with its own page; served at
// /designer/ when its publish output is there, for trying it locally before it's deployed.
string designerRoot = Path.GetFullPath(app.Configuration["DesignerRoot"] ??
                                       Path.Combine(app.Environment.ContentRootPath, "..", "..", "artifacts",
                                           "designer-web", "wwwroot"));
bool hasDesigner = File.Exists(Path.Combine(designerRoot, "index.html"));

// A strict content security policy: no inline script and no eval. WebAssembly needs 'wasm-unsafe-eval' to compile.
// NetWasm checks each of its JavaScript modules' bytes and imports them from blob: URLs, so its page also allows
// blob: scripts.
app.Use(async (context, next) =>
{
    string scripts = context.Request.Path.StartsWithSegments("/netwasm")
        ? "script-src 'self' blob: 'wasm-unsafe-eval'"
        : "script-src 'self' 'wasm-unsafe-eval'";
    // The Designer talks to GitHub's API from the page; nothing else here connects anywhere.
    string connect = context.Request.Path.StartsWithSegments("/designer")
        ? "connect-src 'self' https://api.github.com ws://127.0.0.1:* ws://localhost:* wss://*.trycloudflare.com"
        : "connect-src 'self'";
    context.Response.Headers.ContentSecurityPolicy =
        $"default-src 'self'; {scripts}; style-src 'self'; img-src 'self' data:; " +
        $"{connect}; object-src 'none'; base-uri 'none'";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    await next();
});

// The page and its script come from this app's wwwroot.
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions { OnPrepareResponse = NoCache });

// The WebAssembly app's files, served precompressed (Brotli, then gzip) when the browser accepts it.
var clientFiles = new PhysicalFileProvider(Directory.Exists(clientRoot) ? clientRoot : app.Environment.ContentRootPath);
var contentTypes = new FileExtensionContentTypeProvider();
contentTypes.Mappings[".dat"] = "application/octet-stream";
contentTypes.Mappings[".mjs"] = "text/javascript";
contentTypes.Mappings[".type-symbols"] = "application/octet-stream";
contentTypes.Mappings[".method-symbols"] = "application/octet-stream";
contentTypes.Mappings[".wasm"] = "application/wasm";
contentTypes.Mappings[".webcil"] = "application/octet-stream";
app.Use(async (context, next) =>
{
    string path = context.Request.Path.Value ?? "";
    string accept = context.Request.Headers.AcceptEncoding.ToString();
    foreach ((string encoding, string extension) in new[] { ("br", ".br"), ("gzip", ".gz") })
    {
        if (accept.Contains(encoding, StringComparison.OrdinalIgnoreCase) &&
            contentTypes.TryGetContentType(path, out string? type) &&
            clientFiles.GetFileInfo(path + extension).Exists)
        {
            context.Request.Path = path + extension;
            context.Response.Headers.ContentEncoding = encoding;
            context.Response.Headers.Vary = "Accept-Encoding";
            context.Items["content-type"] = type;
            break;
        }
    }

    await next();
});
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = clientFiles,
    ContentTypeProvider = new PrecompressedContentTypes(contentTypes),
    OnPrepareResponse = context =>
    {
        if (context.Context.Items["content-type"] is string type)
        {
            context.Context.Response.ContentType = type;
        }

        NoCache(context);
    }
});

// The NetWasm build: its own page and its browser/ folder, published with
// dotnet publish Apps/ScratchGround.Web.NetWasm -c Release -o artifacts/web-netwasm.
if (hasNetWasm)
{
    var netWasmFiles = new PhysicalFileProvider(netWasmRoot);
    app.Use(async (context, next) =>
    {
        // The page's relative URLs need the trailing slash.
        if (context.Request.Path.Value == "/netwasm")
        {
            context.Response.Redirect("/netwasm/");
            return;
        }

        await next();
    });
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = netWasmFiles, RequestPath = "/netwasm" });
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = netWasmFiles,
        RequestPath = "/netwasm",
        ContentTypeProvider = contentTypes,
        OnPrepareResponse = NoCache
    });
}
else
{
    app.Logger.LogInformation(
        "No NetWasm build at {NetWasmRoot}, so /netwasm/ is not served. Run: dotnet publish " +
        "Apps/ScratchGround.Web.NetWasm -c Release -o artifacts/web-netwasm (or pass --NetWasmRoot <folder>).",
        netWasmRoot);
}

// The browser Designer, published with
// dotnet publish ScratchGround.Designer.Web -c Release -o artifacts/designer-web.
if (hasDesigner)
{
    var designerFiles = new PhysicalFileProvider(designerRoot);
    app.Use(async (context, next) =>
    {
        if (context.Request.Path.Value == "/designer")
        {
            context.Response.Redirect("/designer/");
            return;
        }

        await next();
    });
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = designerFiles, RequestPath = "/designer" });
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = designerFiles,
        RequestPath = "/designer",
        ContentTypeProvider = contentTypes,
        OnPrepareResponse = NoCache
    });
}

app.Run();

static void NoCache(StaticFileResponseContext context) =>
    context.Context.Response.Headers.CacheControl = "no-cache";

/// <summary>Content types for precompressed files: <c>dotnet.js.br</c> is served as JavaScript.</summary>
internal sealed class PrecompressedContentTypes(FileExtensionContentTypeProvider inner) : IContentTypeProvider
{
    public bool TryGetContentType(string subpath, out string contentType)
    {
        string path = subpath.EndsWith(".br", StringComparison.Ordinal) || subpath.EndsWith(".gz", StringComparison.Ordinal)
            ? subpath[..^3]
            : subpath;
        return inner.TryGetContentType(path, out contentType!);
    }
}
