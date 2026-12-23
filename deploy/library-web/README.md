# Deploying the web library

The library app in a browser ([Scratch.Library.Web](../../Apps/Scratch.Library.Web/)) is a folder of static files,
deployed to Cloudflare as a Worker with static assets only by the GitHub Actions workflow
[deploy-library-web.yml](../../.github/workflows/deploy-library-web.yml): on every push to `main` that changes the
library app, the UI libraries it uses, this folder or the workflow, and by hand from the Actions tab.

It uses the same two Actions secrets as the web Designer (`CLOUDFLARE_API_TOKEN`, `CLOUDFLARE_ACCOUNT_ID`). The address
is `https://scratch-library.<your workers.dev subdomain>.workers.dev`.

| File | What it does |
| --- | --- |
| `wrangler.jsonc` | The Worker: its name (`scratch-library`), the published folder as its assets, the workers.dev address on. |
| `_headers` | The content security policy and other headers. Any https address may be fetched, for downloads and lookups. |

## Unlocking, and the login it needs

Unlocking a book (decrypting it and saving a plain EPUB) removes its protection, so the public build leaves it out. It
is built in only when the repository variable `LIBRARY_UNLOCK` is `true`. Set it only once the site is behind a login:

1. In the Cloudflare dashboard, open Workers & Pages, the `scratch-library` Worker, Settings, Domains & Routes.
2. Turn on Cloudflare Access for the workers.dev address, and allow only your own email.
3. Check that the address now asks you to sign in.
4. In the repository's Settings, Secrets and variables, Actions, Variables, add `LIBRARY_UNLOCK` with the value
   `true`, then run the workflow again from the Actions tab.
