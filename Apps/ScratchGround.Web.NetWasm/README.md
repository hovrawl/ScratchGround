# ScratchGround.Web.NetWasm

Example: the [ScratchGround.Web](../ScratchGround.Web.Client/README.md) demo scene compiled by
[NetWasm](https://github.com/zion-sati/netwasm) instead of .NET's own WebAssembly runtime. It runs the same
`DemoCanvas` from [ScratchGround.Web.Scenes](../ScratchGround.Web.Scenes/README.md), with no change to
`ScratchGround.Ui.Browser`.

- `ScratchGround.Web.NetWasm.csproj` uses `NetWasm.Sdk/0.17.1`, targets `net10.0-netwasm` and builds a JavaScript
  module (`OutputType` `JsModule`) for the page host.
- `Program.cs` has the module's one export, `scratchGroundDemoMount`, which mounts the scene. NetWasm ends the app when
  `Main` returns, so the scene is started from an export instead.
- `index.html` and `app.mjs` are the page and its entry script: it imports `browser/ScratchGround.Web.NetWasm.mjs`,
  calls `open()` and then the export. NetWasm bundles `scratchground.js` into the module at build time, from
  `ScratchGround.Ui.Browser`'s static web assets.

It is not in `ScratchGround.slnx`: restoring it downloads NetWasm's SDK, compiler and build tools from nuget.org (about
330 MB of packages, over 1 GB unpacked). NetWasm's runtime and generated code are MIT; its compiler is under the NetWasm
Community License, which is free for individuals and for organisations under 250 staff and USD 10M revenue. See
[supporting NetWasm beside dotnet wasm](../../docs/research/netwasm-plan.md).

## Run it

Run [ScratchGround.Web.AppHost](../ScratchGround.Web.AppHost/README.md): it publishes this project and the .NET
build, then starts the server. Or, from the repository root, with any .NET SDK 10.0.303 or later (.NET 11 included):

```
dotnet publish Apps/ScratchGround.Web.NetWasm -c Release -o artifacts/web-netwasm
dotnet publish Apps/ScratchGround.Web.Client -c Release -o artifacts/web-client
dotnet run --project Apps/ScratchGround.Web.Server
```

Then open `/netwasm/` on the address the server prints. The page links to the .NET build of the same scene, so the two
can be compared. The server sends NetWasm's page a content security policy that also allows `blob:` scripts, which
NetWasm needs for its checked modules.

The manual check in the client's README applies here too.
