// The measurements under Node, for a quick look: node node-bench.mjs <publish folder> [extra repository's five words]
import path from 'node:path';
import { pathToFileURL } from 'node:url';
const { dotnet } = await import(pathToFileURL(path.resolve(process.argv[2], 'wwwroot/_framework/dotnet.js')).href);
const started = performance.now();
const runtime = await dotnet.withApplicationArguments('bench', ...process.argv.slice(3)).create();
console.log(`runtime up in ${Math.round(performance.now() - started)} ms`);
await runtime.runMain().catch(error => { console.log(String(error).slice(0, 2000)); process.exit(1); });
process.exit(0);
