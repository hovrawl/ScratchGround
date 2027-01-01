// A static server for the published page that prints what the page says: node serve.mjs <wwwroot> <port> [log file]
// With GITHUB_TOKEN set, /github/... answers as api.github.com would, so a shared address's hourly limit isn't spent.
import http from "node:http";
import fs from "node:fs";
import path from "node:path";

const [root, port, log] = process.argv.slice(2);
const types = { ".html": "text/html", ".js": "text/javascript", ".wasm": "application/wasm", ".json": "application/json", ".css": "text/css" };
const tell = line => {
    console.log(line);
    if (log) fs.appendFileSync(log, line + "\n");
};

http.createServer(async (request, response) => {
    const url = new URL(request.url, "http://localhost");
    if (request.method === "POST") {
        let body = "";
        for await (const part of request) body += part;
        tell(`${url.pathname.slice(1).toUpperCase()} ${body}`);
        response.writeHead(204).end();
        return;
    }

    if (url.pathname.startsWith("/github/")) {
        const headers = { accept: request.headers.accept, "user-agent": "ipad-compile-spike" };
        if (process.env.GITHUB_TOKEN) headers.authorization = `Bearer ${process.env.GITHUB_TOKEN}`;
        if (request.headers["if-none-match"]) headers["if-none-match"] = request.headers["if-none-match"];
        const answer = await fetch("https://api.github.com/" + url.pathname.slice(8) + url.search, { headers });
        const back = { "content-type": answer.headers.get("content-type") ?? "text/plain", "cache-control": "no-store" };
        if (answer.headers.get("etag")) back.etag = answer.headers.get("etag");
        response.writeHead(answer.status, back);
        response.end(answer.status === 304 ? undefined : Buffer.from(await answer.arrayBuffer()));
        return;
    }

    const file = path.join(root, url.pathname === "/" ? "index.html" : path.normalize(url.pathname));
    if (!file.startsWith(path.resolve(root)) && !file.startsWith(root) || !fs.existsSync(file)) {
        response.writeHead(404).end();
        return;
    }

    response.writeHead(200, { "content-type": types[path.extname(file)] ?? "application/octet-stream" });
    fs.createReadStream(file).pipe(response);
}).listen(Number(port), () => console.log(`serving ${root} on ${port}`));
