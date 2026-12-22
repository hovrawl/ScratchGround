# ScratchGround.Designer.Agent

Lets the browser Designer open and save a project that lives on this machine. Run it next to the project, connect
from the web Designer (Open Project, From the Designer agent), and Save writes straight into the project's files.
Files you change here (in your editor, or by a `git pull`) show up in the Designer a moment later.

```
dotnet run --project ScratchGround.Designer.Agent -- path/to/YourApp.csproj
```

It prints the address and a token:

```
  ScratchGround Designer agent for YourApp (C:\src\YourApp\YourApp.csproj)
  Address:  ws://127.0.0.1:47120/designer (this machine only)
  Token:    3m1x…
```

In the web Designer, choose Open Project, then From the Designer agent, keep the address, paste the token, and tick
Remember on this device. The next visit reconnects by itself while the agent is running.

| Option | What it does |
| --- | --- |
| `--port 47120` | The port to listen on (127.0.0.1 only). |
| `--origin https://…` | Another web page allowed to connect, besides the deployed Designer and `http://localhost`/`127.0.0.1` on any port. |

## Safety

- It listens on 127.0.0.1 only, so nothing else on the network can reach it. Another device reaches it only through a
  tunnel you run (see [Reach it from another device](#reach-it-from-another-device)).
- Every connection needs the token. It is made on first start and kept in
  `%LOCALAPPDATA%\ScratchGround.Designer.Agent\token.txt` (`~/.local/share/…` elsewhere). Delete that file to make a
  new one.
- Only pages from the deployed Designer and `localhost` may connect (a browser always says which page opened the
  socket).
- It serves only the project's folder, and in it only the files the Designer uses (`.cs`, `.csproj`, `.json`,
  `.props`, `.targets`), never `bin`, `obj`, `.git`, `.vs` or `node_modules`, and never through a link.
- A save is refused if the file changed on this machine since the Designer read it; the Designer then asks whether to
  keep this machine's version or overwrite it.
- It runs nothing: no builds, no scripts.

## Browsers

From the deployed page (`https://…workers.dev`), Chrome and Edge can connect to `ws://127.0.0.1` on the same computer;
Chrome may first ask to allow the page to reach devices on your local network. Safari may refuse that connection from an
`https` page (not checked yet); if it does, use Chrome on the Mac, or a tunnel.

## Reach it from another device

Comes with the next checkpoint (a Cloudflare Tunnel with Access in front).
