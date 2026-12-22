// Runs the published spike under Node, which uses the same .NET WebAssembly runtime as a browser (on V8).
// dotnet publish -c Release -o out, then: node run.mjs out
import path from 'node:path';
import { pathToFileURL } from 'node:url';
const out = process.argv[2] ?? 'out';
const { dotnet } = await import(pathToFileURL(path.resolve(out, 'wwwroot/_framework/dotnet.js')).href);
const started = performance.now();
const code = await dotnet.run();
console.log(`exit ${code}, total ${Math.round(performance.now() - started)} ms`);
