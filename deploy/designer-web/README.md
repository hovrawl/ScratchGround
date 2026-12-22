# Deploying the web Designer

The browser Designer ([ScratchGround.Designer.Web](../../ScratchGround.Designer.Web/)) is a folder of static files. It
is deployed to Cloudflare as a Worker with static assets only, by the GitHub Actions workflow
[deploy-designer-web.yml](../../.github/workflows/deploy-designer-web.yml):

- on every push to `main` that changes the Designer, the UI libraries it uses, this folder or the workflow;
- and by hand, from the Actions tab (Run workflow).

The workflow publishes the client (`-p:CompressionEnabled=false`, since Cloudflare compresses), copies `_headers` into
the output, and runs `wrangler deploy` here.

| File | What it does |
| --- | --- |
| `wrangler.jsonc` | The Worker: its name (`scratchground-designer`), the published folder as its assets, the workers.dev address on. |
| `_headers` | The content security policy and other headers. The page may connect to api.github.com, the agent on `ws://127.0.0.1` or `ws://localhost`, and quick tunnels (`wss://*.trycloudflare.com`); add a named tunnel's host here. |

## What the repository needs

Two Actions secrets: `CLOUDFLARE_API_TOKEN`, a Cloudflare API token that can edit Workers scripts (the "Edit
Cloudflare Workers" template), and `CLOUDFLARE_ACCOUNT_ID`, the account's ID (on the account's home page in the
Cloudflare dashboard, or under Workers & Pages).

The address is `https://scratchground-designer.<your workers.dev subdomain>.workers.dev`. The subdomain is set once per
account, the first time you open Workers & Pages in the dashboard.

## Later

- A domain: add it to the Worker as a custom domain in the dashboard (Settings, Domains & Routes).
- Private: turn on Cloudflare Access for the workers.dev address (Settings, Domains & Routes, workers.dev) and allow
  only your email.
- Previews for pull requests: `wrangler versions upload` gives a preview address without changing the live site.
