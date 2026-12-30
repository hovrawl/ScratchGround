# ScratchGround.Designer.Web

The Designer in a browser: the shared engine ([ScratchGround.Designer.Core](../ScratchGround.Designer.Core/)) drawn on
a canvas by the browser host ([ScratchGround.Ui.Browser](../ScratchGround.Ui.Browser/)), on .NET's WebAssembly runtime.
The page and everything around the canvas are this project's own, in `wwwroot/`.

## Run it locally

Publish it, then serve the output folder as static files:

```
dotnet publish ScratchGround.Designer.Web -c Release -o artifacts/designer-web -p:CompressionEnabled=false
```

ScratchGround.Web.AppHost in [ScratchGround.Apps](https://github.com/hovrawl/ScratchGround.Apps) does this for you and serves it at
`/designer/` on the example server, next to the browser demos (the dashboard links it as "Designer").

## What it does

The whole editor works as on the desktop: New Blank Scene, the starter sample, the hierarchy and inspector, Preview,
the Animation Studio, Shape Studio, Sizes and the code view, and projects opened from GitHub (below).

| Action | In the browser |
| --- | --- |
| Open | A file picker. In Chrome and Edge it remembers the file, so Save writes back to it. |
| Save | Back to the opened file where the browser allows it (Chrome, Edge); otherwise a save picker or a download. |
| Save As | Always asks for a new file (a download where there is no save picker). |
| Export C# | Downloads the generated `.cs` file (and its companion with the partial split). |
| Unsaved work | Kept in the browser (IndexedDB) a moment after each change, and reopened when the page loads again. |
| Theme | `System` (the default) follows the browser; the choice is kept in this browser and also colours the page and its dialogs (`wwwroot/theme.js`). |
| Shortcuts | As on the desktop; on a Mac or iPad, Command works where the desktop uses Ctrl. |

The engine reads and writes files with `System.IO`; in the browser those land in .NET's in-memory file system under
`/work`, and `DesignerCanvas` copies picked files in and saved files out. No window buttons are shown, since the page
owns the browser window.

## Projects from GitHub

The welcome screen's Open from GitHub (or Open… in the project panel, then From GitHub) asks for a GitHub token the first time, then a repository, a branch (when there is more than one) and a
project (`.csproj`, when there is more than one). The project's folder is copied in: its `.cs`, `.csproj`, `.json`,
`.props` and `.targets` files up to 1 MB, skipping `bin`, `obj`, `.git`, `.vs` and `node_modules`. Everything the
desktop Designer does with a project works from there, except live preview from a built DLL (nothing is built).

- **Save** writes the scene into the project's files here (as Save in the Project panel does). Nothing goes to GitHub.
- **Commit…** lists every file that differs from GitHub (added, modified, deleted) with a diff, and asks for a message
  and a branch. Committing to the same branch first checks that GitHub hasn't changed those files since you opened
  the project; if it has, nothing is sent, and you can commit to a new branch instead. A new branch name starts a
  branch from the commit you opened.
- **Reloading** reopens the project with your uncommitted changes, when the token is remembered.

The token is a fine-grained personal access token: on GitHub, Settings, Developer settings, Personal access tokens,
Fine-grained tokens, Generate new token; pick the repositories, and set Repository permissions, Contents to Read and
write. It is sent only to api.github.com (the page's content security policy allows no other address), and kept in
this browser's storage only if you tick Remember on this device.

## Projects through the agent

Open from the Designer agent (on the welcome screen, or Open… in the project panel) connects to [ScratchGround.Designer.Agent](../ScratchGround.Designer.Agent/)
running next to a project. The project's Designer files are copied in, Save writes the changed ones straight back
(refusing any that also changed over there, and asking which version to keep), and files changed over there come in
as they change. The connection pings every 25 seconds and reconnects by itself, catching up on what changed. Commit
isn't used here: commit on that machine with git.

## Editing code

The Source panel opens a project's C# files in a code editor with a syntax check as you type (see
[Edit code](../docs/designer.md#edit-code)). In a GitHub project a saved file joins the changes Commit lists; through
the agent it is written on the agent's machine straight away, refused like a scene if it also changed over there.

## Size

No compiler is loaded, so the publish is trimmed, with the engine and Roslyn's syntax assemblies kept whole (the
engine's scene files use reflection-based JSON, and the importers use Roslyn). About 26 MB on disk and 8.3 MB with
Brotli, most of it Roslyn (3.3 MB) and the runtime (1.1 MB).

## Files

| File | What it holds |
| --- | --- |
| `Program.cs` | Loads `designer-web.js`, mounts the Designer and restores unsaved work. |
| `DesignerCanvas.cs` | The browser shell: file actions, unsaved-work storage, input tweaks. |
| `WebFiles.cs` | The calls into `designer-web.js`. |
| `WebDialogs.cs`, `wwwroot/dialogs.js` | The page's own dialogs: the GitHub token, pickers and the commit review. |
| `GitHub/GitHubApi.cs` | The GitHub REST calls (repositories, branches, trees, blobs, and the Git data calls for a commit). |
| `GitHub/GitHubSource.cs` | Opening a project from a branch, remembering changes, and committing. |
| `Agent/AgentSource.cs` | Opening a project through the agent, saving through it, taking its changes, reconnecting. |
| `wwwroot/index.html`, `app.js`, `app.css` | The page and its entry script. |
| `wwwroot/designer-web.js` | File pickers, downloads and IndexedDB storage. |
