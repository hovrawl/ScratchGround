# Plan: the web Designer on Cloudflare

Implementation plan, 2026-12-23, against `main` at `1f3c9cb`. Builds on [The Designer in a browser](designer-in-browser.md),
whose decisions it follows: design and animation first with plain file sync, no compiler in the browser, builds later,
and the Designer split into a shared core, the desktop app and a web client. Nothing here is built yet.

## What ships

A web Designer at an address on your Cloudflare account (`designer.<your domain>` below), for visual design of
ScratchGround UI and animations, with light code editing. It opens a project that lives on another machine (your PC or
a cloud box) through a small agent on that machine, reached through a Cloudflare Tunnel, and saves back to it. Builds
stay on that machine and come in a later checkpoint.

```
Browser (any device, iPad included)                 Cloudflare                     Project machine
+-----------------------------------+      +---------------------------+     +------------------------------+
| ScratchGround.Designer.Web        |      | Worker: static assets     |     | ScratchGround.Designer.Agent |
|  Designer.Core engine on          |<-----| (the published web client)|     |  127.0.0.1:<port>            |
|  ScratchGround.Ui.Browser         |      |                           |     |  files: list, read, write,   |
|  OPFS working copy                |      | Access: who may sign in   |     |  watch (later: build)        |
|                                   |=====>| Tunnel: agent.<domain>  ==|====>|  cloudflared (outbound only) |
+-----------------------------------+ wss  +---------------------------+     +------------------------------+
```

## Projects

| Project | Kind | New or changed |
| --- | --- | --- |
| `ScratchGround.Designer.Core` | `net11.0` class library on `ScratchGround.Ui.Core` and Roslyn (syntax only) | New: the engine, moved from the desktop project behind small seams. |
| `ScratchGround.Designer` | `net11.0-windows` `WinExe` | Changed: becomes the desktop shell over the core. Same name, same behaviour. |
| `ScratchGround.Designer.Web` | `net11.0` `Microsoft.NET.Sdk.WebAssembly` app on `ScratchGround.Ui.Browser`, with its own `wwwroot` page | New: the browser shell, bespoke to the web. |
| `ScratchGround.Designer.Agent` | `net11.0` ASP.NET Core minimal app, later a `dotnet` tool | New: serves files over a WebSocket; later runs builds. |
| `deploy/designer-web/` | `wrangler.jsonc`, `_headers` | New: the Cloudflare Worker's configuration. |
| `.github/workflows/deploy-designer-web.yml` | GitHub Actions | New: publish and deploy. The existing `publish-ui.yml` is untouched. |

All four projects reference `ScratchGround.Ui.Core` (directly or through a host), so `Directory.Build.targets` attaches
the SGUI build rules to them with no new wiring. `ScratchGround.Tests` moves its Designer reference to the core.

## Checkpoints

Each checkpoint is one pull request, runnable on its own, with the desktop Designer working after every one. Builds and
tests run on Linux here; what needs Windows or your Cloudflare account is listed as yours at each step.

### 1. Split the Designer

Move the engine into `ScratchGround.Designer.Core`: `DesignerScene`, `DesignerEditing`, `Model/`, `CodeGen/`,
`Preview/`, `Runtime/`, `Animation/`, `Shapes/`, `Widgets/`, `Persistence/SceneJsonSerializer` and the importers,
writer and workspace in `Project/`. The desktop project keeps `Program`, `DesignerWindow`, `WindowState`,
`RecentProjectsStore`, `ProjectFileWatcher` and `LiveProjectAssemblyHost`.

Seams, each the smallest that works:

- `IDesignerFiles`: list, read text and bytes, write, exists and last write time, all relative to a project root. The
  desktop implementation is the disk, so every current `File` and `Directory` call keeps its behaviour.
- `IDesignerShell`: open and save pickers, window actions (close, minimise, maximise, move) and whether the shell has
  them, the clipboard (Core's `ITextClipboard`), and a "files changed" event.
- Input on Core's `UiInputEvent` and `UiKey`; `DesignerWindow` converts `WindowsUiInputEvent` before passing it on.
- A core copy of the surface animation sample (offset, scale, opacity), used by `PreviewAnimationEngine` and
  `PreviewComposer`. Generated code keeps naming `WindowsUiSurfaceAnimation`.

Done when: `ScratchGround.Tests` passes unchanged in what it checks (it already compiles and runs generated scenes),
and the solution builds. **Yours:** run the desktop Designer on Windows and click through the welcome screen, a project,
Preview, Anim and Sizes.

### 2. The web client, data only

`ScratchGround.Designer.Web`: a `BrowserUiCanvas` that hosts `DesignerScene`, plus its page (`wwwroot/index.html`,
`app.js`, `app.css`) and a small script module for browser storage.

- Files: the working copy lives in OPFS, through a browser `IDesignerFiles` that calls a few `[JSImport]` functions.
  Recent projects and settings go in IndexedDB. `navigator.storage.persist()` is asked for on first save.
- Open and save: `<input type="file">` and a download everywhere; the File System Access pickers where the browser has
  them (Chrome and Edge).
- What works: New Blank Scene, the starter sample, open and save `.sgscene.json`, the whole editor, Preview, the
  Animation Studio, Shape Studio and Sizes. No project panel yet.
- Size: no compiler is loaded, so publish trims (Roslyn's assemblies rooted, since the importer uses them).
  Record the download size; the goal is under the 12 MB the untrimmed spike needed.
- Local runs: add the client to `ScratchGround.Web.AppHost`, the same way the demo is published and served today.

Done when: the client publishes, runs under the existing server, and a scene saved there opens in the desktop Designer
and the other way round. **Yours:** try it in Chrome, Safari and on the iPad.

### 3. Deploy to Cloudflare

Host the published `wwwroot` as a Worker with static assets (Cloudflare Pages would also work). The limits fit: 25 MiB per file (the largest file is Roslyn's C# assembly, about 7 MB) and 20,000 files on the free plan
(the spike had under 200 files before compression copies).

`deploy/designer-web/wrangler.jsonc`:

```jsonc
{
  "name": "scratchground-designer",
  "compatibility_date": "2026-12-01",
  "assets": { "directory": "../../artifacts/designer-web/wwwroot" }
}
```

`deploy/designer-web/_headers`, copied into the published `wwwroot`:

```
/*
  Content-Security-Policy: default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self'; img-src 'self' data:; connect-src 'self' wss://agent.<your domain>; object-src 'none'; base-uri 'none'
  X-Content-Type-Options: nosniff
/_framework/*
  Cache-Control: public, max-age=31536000, immutable
```

- Compression: publish with `-p:CompressionEnabled=false`, so the `.br` and `.gz` copies aren't uploaded, and let
  Cloudflare compress. It compresses `application/wasm` and JavaScript by default. Check in this checkpoint that
  `_framework/*.wasm` responses come back compressed, and that the few unfingerprinted files (`dotnet.js`, the page) are
  not cached as immutable.
- The CSP is the one `ScratchGround.Web.Server` already sends, plus the agent's address in `connect-src`.
- Workflow `deploy-designer-web.yml`: on push to `main` that touches the Designer or the UI libraries, and on manual
  run. Steps: check out, set up .NET 11, `dotnet publish ScratchGround.Designer.Web -c Release -o
  artifacts/designer-web -p:CompressionEnabled=false`, copy `_headers`, then `cloudflare/wrangler-action` with
  `command: deploy`. Pull requests can run `wrangler versions upload` instead, for a preview version that doesn't
  change the live site (check that preview addresses are on for the Worker).

**Yours:** these are account and secret steps I can't take for you.

1. In Cloudflare, create an API token with permission to edit Workers scripts, and note your account ID.
2. Add both to the ScratchGround repository's Actions secrets as `CLOUDFLARE_API_TOKEN` and `CLOUDFLARE_ACCOUNT_ID`.
3. Choose the address, for example `designer.<your domain>` on a zone in your account, and add it to the Worker as a
   custom domain.
4. Decide whether the web client is public or behind Cloudflare Access. It holds no secrets, but it is your unreleased
   tool; Access with a one-person email policy keeps it private.

Done when: a push to `main` deploys, and the live address loads the Designer and saves a scene in browser storage.

### 4. The agent and file sync

`ScratchGround.Designer.Agent`, started in a project folder: `dotnet run --project ScratchGround.Designer.Agent --
<path to .csproj>` (later `dotnet tool install`).

- Listens on `127.0.0.1` only, on a fixed default port that can be changed.
- One WebSocket at `/designer`. JSON messages: `hello` (token, client version), `project.open`, `files.list`,
  `file.read`, `file.write` (with the content hash the client last saw), `files.changed` (pushed from a
  `FileSystemWatcher`), `error`.
- A random token is created on first start, kept in the agent's own settings, and printed. The web client asks for it
  once and keeps it in IndexedDB. Without it, the agent closes the socket.
- Checks the WebSocket's `Origin` against an allow list: the Cloudflare address and `localhost` during development.
- Every path is resolved under the project folder; `..`, absolute paths and links that lead outside are refused.
  `bin`, `obj`, `.git` and `.vs` are never listed, as the desktop workspace does today.
- A write whose hash doesn't match the file on disk is refused as a conflict; the client shows it and offers to reload
  or overwrite.
- The web client gets an agent `IDesignerFiles`: reads come from the OPFS working copy, which the agent fills on open
  and keeps current from `files.changed`; Save writes through to the agent.

With the project's files in place, the Proj panel, scene import from C#, source-read widget previews and `Save -> Proj`
work as on the desktop, since they run in the core.

Done when: on one machine, the agent and the locally served web client open a sample app (for example the Dock),
edit a scene, save, and the desktop Designer and a `git diff` show the change. Tests cover path confinement, the
token, the origin check and conflict refusal.

### 5. Reach the agent through a Cloudflare Tunnel

So the hosted web client, on any device, can open a project on your PC or a cloud machine.

- On the project machine, `cloudflared` runs a named tunnel with one public hostname, `agent.<your domain>`, pointing
  at `http://localhost:<agent port>`. The tunnel only makes outbound connections, so nothing on the machine is opened
  to the internet.
- A Cloudflare Access application on `agent.<your domain>` lets only you through; the agent's token is a second lock.
- The web client connects to `wss://agent.<your domain>/designer`. Cloudflare supports WebSockets on all plans.
- Checks for this checkpoint, before relying on them: the WebSocket works through the tunnel with Access in front, the
  Access sign-in carries over to a WebSocket opened from `designer.<your domain>` (if it doesn't, serve both from one
  hostname or use an Access service token for the socket), and an idle socket survives long design sessions (the
  client pings, and reconnects and resyncs from its working copy when Cloudflare closes it).
- On a desktop with Chrome, connecting straight to `ws://localhost` from the hosted page also works, after Chrome's
  Local Network Access prompt; keep it as the no-tunnel option.

**Yours:** install `cloudflared` on the project machine, create the tunnel and the hostname, and set the Access policy.
The agent's README will list the commands.

Done when: from the iPad, the hosted Designer opens a project on your PC, edits a scene and an animation, and saves.

### 6. Light code editing

A code panel in the web client that opens a project `.cs` file in a `TextEditor` (monospace, line numbers, find), parses
it with Roslyn's syntax tree on each pause in typing and lists syntax errors, and saves through the agent. It sits in
the core, so the desktop Designer gets it too. No compile and no IntelliSense.

Done when: a widget method edited in the web client saves, the agent's machine shows the change, and the source-read
preview updates.

### Later: builds through the agent

`build.run` and `build.result` messages; the agent runs `dotnet build` on its machine with fixed arguments, sends back
diagnostics and the built assembly, and the web client loads it for live widgets and project shapes. That needs the
trimming decision from [the research note](designer-in-browser.md#compiling-in-the-browser) (the client stops trimming,
or keeps the framework members user code calls) and the question of where previewed widgets live. Not planned in detail
until the design checkpoints are in use.

## Risks

| Risk | What happens | Mitigation |
| --- | --- | --- |
| The web client is large | Slow first load on a phone or iPad | Trim (checkpoint 2), Cloudflare compression, immutable caching of `_framework`; measure each checkpoint. |
| Browser storage is cleared | Unsaved work in the working copy is lost | The agent owns the real files; the client saves often and shows unsaved state. |
| Access and a cross-origin WebSocket don't work together | The hosted client can't reach the agent | Checked first in checkpoint 5; fall back to one hostname or a service token. |
| Desktop behaviour changes in the split | The tool you use today regresses | Checkpoint 1 moves code without changing it; tests plus your Windows click-through. |
| The agent is reachable by someone else | Files on the machine could be read or written | Loopback only, tunnel plus Access, token, origin check, path confinement; no build verb until later. |

## Open questions

- Which domain and subdomains should the Designer and the agent use?
- Public web client, or behind Access?
- Where will the agent mostly run: your Windows PC, or a cloud machine? It changes which install steps the agent's README
  leads with.
- Should the `WindowsUiInputEvent` to `UiInputEvent` conversion live in the desktop Designer, or in the Windows host for
  other apps too?

## Sources

- [Workers limits](https://developers.cloudflare.com/workers/platform/limits/), Cloudflare: static asset file size and
  count.
- [Static Assets](https://developers.cloudflare.com/workers/static-assets/), Cloudflare.
- [Content compression](https://developers.cloudflare.com/speed/optimization/content/compression/), Cloudflare: the
  types compressed by default, `application/wasm` included.
- [WebSockets](https://developers.cloudflare.com/network/websockets/), Cloudflare: supported on all plans, idle timeout.
- [Protocols for published applications](https://developers.cloudflare.com/cloudflare-one/networks/connectors/cloudflare-tunnel/routing-to-tunnel/protocols/),
  Cloudflare Tunnel: publishing a local `http://localhost:<port>` service to a hostname.
- [Host and deploy Blazor WebAssembly](https://learn.microsoft.com/en-us/aspnet/core/blazor/host-and-deploy/webassembly),
  Microsoft: static hosting, precompression and `CompressionEnabled`.
- [Local Network Access](https://developer.chrome.com/docs/modern-web-guidance/guides/security/local-network-access),
  Chrome.
