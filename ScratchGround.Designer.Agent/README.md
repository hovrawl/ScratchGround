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
| `--tunnel` | Also start a Cloudflare quick tunnel, so another device can reach the agent (below). |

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

The agent only listens on this machine. To design from an iPad or another computer, put a Cloudflare Tunnel in front
of it: `cloudflared` on this machine makes an outbound connection to Cloudflare, and Cloudflare forwards the web
Designer's socket back through it. Nothing on this machine is opened to the internet.

Install `cloudflared` once:

```
winget install Cloudflare.cloudflared
```

(`brew install cloudflared` on a Mac; see Cloudflare's downloads for Linux.)

### Without a domain: a quick tunnel

```
dotnet run --project ScratchGround.Designer.Agent -- path/to/YourApp.csproj --tunnel
```

The agent starts `cloudflared` for you and prints the address:

```
  Tunnel:   wss://quiet-river-bend-1234.trycloudflare.com/designer (any device; new address each start; guarded by the token only)
```

On the other device, open the web Designer, choose Open Project, From the Designer agent, and paste that address and
the token. Things to know:

- The address changes every time the agent starts, so it has to be typed again.
- Anyone who learns the address reaches the agent's front door, and only the token keeps them out. Keep the token to
  yourself, and stop the agent (Ctrl+C) when you're done; the tunnel stops with it.
- Cloudflare offers quick tunnels for trying things out, without an uptime promise.

### With a domain: a named tunnel behind Cloudflare Access

A domain on your Cloudflare account gives a fixed address (say `agent.example.com`) with a Cloudflare sign-in in
front of it, so only you get as far as the token.

1. Log in and create the tunnel once:
   ```
   cloudflared tunnel login
   cloudflared tunnel create scratchground-agent
   cloudflared tunnel route dns scratchground-agent agent.example.com
   ```
2. Run it whenever the agent runs (or install it as a service):
   ```
   cloudflared tunnel run --url http://127.0.0.1:47120 scratchground-agent
   ```
3. In Cloudflare Zero Trust, add a self-hosted Access application for `agent.example.com` with a policy that allows
   only your email. In the application's cookie settings, set SameSite to None, because the web Designer is on another
   site and the browser otherwise leaves the sign-in cookie off the socket.
4. Sign in once by opening `https://agent.example.com` in the browser you design in, then connect the web Designer to
   `wss://agent.example.com/designer`.
5. Add `wss://agent.example.com` to `connect-src` in [deploy/designer-web/_headers](../deploy/designer-web/_headers),
   so the deployed page may connect to it.

Not tried yet: Access in front of the socket from the workers.dev page (step 3's cookie setting is the part to check).
