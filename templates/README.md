# ScratchGround.Templates

`dotnet new` templates for apps on ScratchGround and its Kit. Each starts from the same habits: the Kit's light and
dark themes following the system, hover and press feedback, tooltips, a borderless Windows window with its own title
bar, and a browser page that matches the canvas before the first frame.

```sh
dotnet new install ScratchGround.Templates
dotnet new scratchground-app -n MyApp
```

The packages are on GitHub Packages, which asks for a GitHub token with `read:packages` even for public packages; the
generated `nuget.config` says how to add one.

## Options

| Option | Values | What it does |
| --- | --- | --- |
| `--platform` | `windows` (default), `web`, `both` | A Windows window, a browser page, or both. |
| `--structure` | `scene` (default), `inline` | `scene` puts the UI in `AppScene`, in a Core project, and the window or page forwards its hooks to it. `inline` describes the UI in the window (or page) class itself, for a small app on one platform. With `--platform both` the UI is always a scene, so it is written once. |
| `--cloudflare` | `false` (default), `true` | With a web app, adds `deploy/web` (a Cloudflare Worker that serves the published files) and a GitHub Actions workflow that publishes and deploys it. |
| `--scratchGroundVersion` | `0.3.0` | The ScratchGround package version to reference. |

## What you get

- `MyApp.Core/AppScene.cs` (scene): the UI, what its actions do and how it reacts to input; `IAppHost.cs` is what it
  asks of the window or page (move, minimise, close).
- `MyApp.Windows`: `Program.cs` and `MainWindow.cs`, a borderless window centred on the cursor's monitor, moved by its
  title bar with `KitWindowState`.
- `MyApp.Web`: `Program.cs`, `AppCanvas.cs` and `wwwroot` (`index.html`, `app.js`, `app.css`). Publish it with
  `dotnet publish -c Release` and serve the `wwwroot` folder from any static host.
