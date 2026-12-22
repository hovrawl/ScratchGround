using System.Net;
using ScratchGround.Designer.Agent;

// The Designer agent: dotnet run --project ScratchGround.Designer.Agent -- <path to .csproj or its folder>
//   [--port 47120] [--origin https://another-web-designer.example]
AgentOptions options = AgentOptions.Parse(args);
var folder = new ProjectFolder(options.ProjectPath);
string token = AgentToken.LoadOrCreate(AgentToken.DefaultPath);

WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
// Loopback only: nothing on the network can reach the agent unless a tunnel on this machine forwards to it.
builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, options.Port));
builder.Logging.AddSimpleConsole(console => console.SingleLine = true);
using var watcher = new ProjectWatcher(folder);

WebApplication app = builder.Build();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(30) });

app.MapGet("/", () => Results.Text($"ScratchGround Designer agent for {folder.Name}. The web Designer connects to /designer."));
app.Map("/designer", async (HttpContext context, ILogger<AgentSession> logger) =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        return Results.BadRequest("Connect with a WebSocket.");
    }

    string? origin = context.Request.Headers.Origin;
    if (!options.AllowsOrigin(origin))
    {
        logger.LogWarning("Refused a connection from origin {Origin}.", origin ?? "(none)");
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    }

    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    await new AgentSession(socket, folder, token, watcher, logger).RunAsync(context.RequestAborted);
    return Results.Empty;
});

Console.WriteLine();
Console.WriteLine($"  ScratchGround Designer agent for {folder.Name} ({Path.Combine(folder.Root, folder.ProjectFile)})");
Console.WriteLine($"  Address:  ws://127.0.0.1:{options.Port}/designer (this machine only)");
Console.WriteLine($"  Token:    {token}");
Console.WriteLine($"  The token is kept in {AgentToken.DefaultPath}; the web Designer asks for it once.");
Console.WriteLine();
app.Run();
