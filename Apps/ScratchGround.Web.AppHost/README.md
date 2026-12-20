# ScratchGround.Web.AppHost

Example: an [Aspire](https://aspire.dev) AppHost for the browser examples' local loop. Running it:

1. publishes [ScratchGround.Web.Client](../ScratchGround.Web.Client/README.md) (.NET's WebAssembly runtime) to
   `artifacts/web-client` and [ScratchGround.Web.NetWasm](../ScratchGround.Web.NetWasm/README.md) to
   `artifacts/web-netwasm`, side by side;
2. starts [ScratchGround.Web.Server](../ScratchGround.Web.Server/README.md) once both have finished, pointed at
   those folders;
3. shows all three in the Aspire dashboard, with each publish's output in its console logs and links to both pages
   (".NET build" and "NetWasm build") on the server's row.

It's dev tooling only. The server, its pages and its headers stay the app's own, and a real deployment runs the two
`dotnet publish` commands and the server without Aspire.

## Run it

Run this project from your IDE, or from the repository root:

```
dotnet run --project Apps/ScratchGround.Web.AppHost
```

- The builds are Debug by default. Pass `--Configuration Release` to try what a deployment would ship.
- The first run's NetWasm publish downloads NetWasm's SDK and build tools from nuget.org (about 330 MB).
- To pick up a change, restart the AppHost, or press Start on a publish resource in the dashboard and reload the page:
  the server reads the files from disk on each request.

## Debugging

- NetWasm: no browser or IDE debugger yet (NetWasm's own `docs/support-status.md`). Debug builds give C# file and line
  numbers in stack traces.
- .NET's runtime: Visual Studio and VS Code now start WebAssembly debugging themselves rather than through a proxy in
  the server. Whether they attach to this setup, where our own server serves the files, hasn't been checked yet.
