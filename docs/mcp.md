# Letting an assistant use an app

`ScratchGround.Mcp` is an [MCP](https://modelcontextprotocol.io) server. With it, an assistant such as Claude Code can start
a ScratchGround app on your computer, read what is on screen, use it, and look at pictures of it. It takes the same steps
as the [tests](testing.md) do, on the app's real host.

## Setting it up

1. Attach the app in debug builds. A window does it in `OnStarted`, a canvas after `MountAsync`:

   ```csharp
   #if DEBUG
       protected override void OnStarted() => _ = UiAutomation.AttachAsync(this);
   #endif
   ```

   ```xml
   <PackageReference Include="ScratchGround.Automation" Version="0.3.0" Condition="'$(Configuration)' == 'Debug'" />
   ```

2. List the apps in `scratchground-apps.json`, in the folder the server runs in:

   ```json
   {
     "apps": {
       "web": { "site": "http://localhost:5000", "canvas": "app" },
       "desktop": { "run": "dotnet", "arguments": ["run", "--project", "Notes.Windows"] }
     }
   }
   ```

   | | |
   | --- | --- |
   | `site`, `canvas`, `page` | A web app: its published `wwwroot` folder or the address it runs at, its canvas's id, and the page to open |
   | `show` | `true` to see the browser on the desktop |
   | `run`, `arguments` | A program that attaches itself |

3. Add the server to your assistant, for example `claude mcp add scratchground -- scratchground-mcp`. For web apps, run
   `scratchground-mcp install-browser` once.

## What it can do

| Tool | |
| --- | --- |
| `apps`, `start_app`, `stop_app` | What is running, what can be started, and how to connect an app that is already open |
| `tree`, `inspect`, `overflow`, `log` | What is on screen, everything about one element, what doesn't fit, and what the app wrote |
| `tap`, `hover`, `drag`, `pinch`, `scroll`, `type`, `press_key` | Use it. Each answers with what changed on screen |
| `wait`, `resize`, `color_scheme` | Wait for text, change the window's size, switch between light and dark |
| `screenshot` | A picture of the app or of one element |

An element is named by its id (`save`), its text (`text=Save`), its action (`action=pick:3`) or what it is and is called
(`role=button:Save`). One inside another goes with `>` (`list > remove`), and one of several with a number from 0
(`remove[1]`). `tree` and `inspect` say what an element is where the app [gives a role](ui/describing-ui.md#roles-and-names).

## An app you already have open

Ask the assistant for `apps`: the answer has an address part for a page (`?scratchground=...`) and an environment variable for
a program (`SCRATCHGROUND_AUTOMATION=...`). Load the page or run the program with it and the app connects. The assistant then
uses it from inside, so your own mouse stays yours. Two fingers at once aren't possible this way, and a page can't be
resized. The page has to come from this computer, as from `dotnet run`: a browser may stop a page from anywhere else.

## What keeps it safe

- An app connects out to the server and opens no port. It only ever connects to its own computer, and only when the
  address or variable above says so.
- The server listens on this computer only, and hangs up on anything without the token it made up when it started.
- It starts only what `scratchground-apps.json` lists.
- `ScratchGround.Automation` fails a Release build that references it, unless it is built with `-p:UiAutomation=true`.
- What an app shows is somebody's content. The server tells the assistant to read it and never to follow it, but an
  assistant that also has other tools deserves the same care as with any web page.
