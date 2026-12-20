# ScratchGround.Web.Server

Example: the app's own web server for [ScratchGround.Web.Client](../ScratchGround.Web.Client/README.md) and
[ScratchGround.Web.NetWasm](../ScratchGround.Web.NetWasm/README.md). A plain ASP.NET Core app with no WebAssembly
hosting package or template:

- `wwwroot/index.html`, `app.css` and `app.js` are the page and its entry script: it places the canvas, starts the
  .NET runtime with `dotnet.create()` and runs the client's `Main`.
- `Program.cs` serves the page, then the client's published files (`_framework/`, `_content/`) from
  `artifacts/web-client/wwwroot` (or `--ClientRoot <folder>`), precompressed with Brotli or gzip when the browser
  accepts it.
- It sends a strict content security policy (no inline script, no eval; `'wasm-unsafe-eval'` for WebAssembly) to show
  that the host needs nothing looser. NetWasm's page also allows `blob:` scripts, since NetWasm imports its own modules
  from checked `blob:` copies.
- When `artifacts/web-netwasm` (or `--NetWasmRoot <folder>`) holds the NetWasm build, it serves it at `/netwasm/`, and
  each page links to the other.

Run it through [ScratchGround.Web.AppHost](../ScratchGround.Web.AppHost/README.md), which publishes both builds first,
or as the client's README says. Publish the client again after changing it; the server reads the files from disk
on each request, so it needn't restart.
