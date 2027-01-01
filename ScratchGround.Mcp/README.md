# ScratchGround.Mcp

An [MCP](https://modelcontextprotocol.io) server that lets an assistant such as Claude Code use ScratchGround apps on your
computer: start them, read what is on screen, tap, type, drag, scroll and take pictures.

```
dotnet tool install --global ScratchGround.Mcp
scratchground-mcp install-browser        # once, for web apps: downloads Chromium
claude mcp add scratchground -- scratchground-mcp
```

List what it may start in `scratchground-apps.json`, in the folder it runs in:

```json
{
  "apps": {
    "web": { "site": "artifacts/app/wwwroot", "canvas": "app" },
    "desktop": { "run": "dotnet", "arguments": ["run", "--project", "Notes.Windows"] }
  }
}
```

The app attaches itself in debug builds with one line; see
[docs/mcp.md](https://github.com/hovrawl/ScratchGround/blob/main/docs/mcp.md), which also covers connecting an app you
already have open.
