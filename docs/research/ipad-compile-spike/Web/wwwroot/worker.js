// The compiler, in a worker so a build never stops the page from drawing.
import { dotnet } from "./_framework/dotnet.js";

const say = line => postMessage({ say: line });
let side;

async function start(...words) {
    const started = performance.now();
    const runtime = await dotnet.withApplicationArguments(...words).withModuleConfig({ out: say, print: say, printErr: say }).create();
    const main = runtime.getConfig().mainAssemblyName;
    say(`compiler's runtime up in ${Math.round(performance.now() - started)} ms`);
    await runtime.runMain();
    side = (await runtime.getAssemblyExports(main)).WorkerSide;
}

const does = {
    bench: extra => {
        console.log = console.info = say;
        return start("bench", ...extra);
    },
    follow: async (...parts) => {
        await start("worker");
        side.Follow(...parts);
    },
    pull: () => side.Pull(),
    build: async project => {
        const answer = JSON.parse(await side.Build(project));
        answer.commit = side.Commit();
        answer.bytes = answer.Assemblies.map((_, i) => side.Assembly(i));
        return answer;
    },
};

let last = Promise.resolve();
onmessage = ({ data: { id, what, parts } }) => {
    last = last.then(() => does[what](...parts)).then(
        answer => postMessage({ id, answer }),
        error => postMessage({ id, error: String(error?.stack ?? error).slice(0, 4000) }));
};
