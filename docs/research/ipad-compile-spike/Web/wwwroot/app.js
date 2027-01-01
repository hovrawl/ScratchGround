// The page: shows the app that the worker compiles. ?bench only measures. Otherwise it follows a branch:
// ?repo=owner/name&branch=name&folders=a,b&project=path/to.csproj
// The page only needs a runtime to show the app with. ?page=folder names a lighter one than the compiler's, which is
// 60 MB of code for Safari to prepare; preparing it twice at once took longer than it had.
const query = new URLSearchParams(location.search);
const told = document.getElementById("told");

function say(line) {
    told.textContent += line + "\n";
    told.scrollTop = told.scrollHeight;
    navigator.sendBeacon?.("log", line); // the test server prints it
}

addEventListener("error", event => say(`PAGE ERROR ${event.message}`));
addEventListener("unhandledrejection", event => say(`PAGE ERROR ${event.reason}`));

const worker = new Worker("worker.js", { type: "module" });
const waiting = new Map();
let calls = 0;
worker.onmessage = ({ data }) => {
    if (data.say) {
        say(data.say);
        return;
    }

    const { resolve, reject } = waiting.get(data.id);
    waiting.delete(data.id);
    data.error ? reject(new Error(data.error)) : resolve(data.answer);
};
const ask = (what, ...parts) => new Promise((resolve, reject) => {
    waiting.set(++calls, { resolve, reject });
    worker.postMessage({ id: calls, what, parts });
});

if (query.has("bench")) {
    say(navigator.userAgent);
    await ask("bench", query.getAll("extra"));
    say("DONE");
} else {
    const started = performance.now();
    const { dotnet } = await import(`./${query.get("page") ?? "_framework"}/dotnet.js`);
    const runtime = await dotnet.withApplicationArguments("page").create();
    const main = runtime.getConfig().mainAssemblyName;
    await runtime.runMain();
    const page = (await runtime.getAssemblyExports(main)).PageSide;
    say(`page ready in ${Math.round(performance.now() - started)} ms`);
    await ask("follow", query.get("api") ?? "https://api.github.com", query.get("repo"), query.get("branch"), query.get("folders"));
    say(`following ${query.get("branch")}`);
    for (let first = true; ; first = false) {
        const pulling = performance.now();
        const changed = await ask("pull");
        if (changed < 0) {
            await new Promise(next => setTimeout(next, 3000));
            continue;
        }

        const pulled = Math.round(performance.now() - pulling);
        const build = await ask("build", query.get("project"));
        say(`${build.commit.slice(0, 7)}: ${changed} files in ${pulled} ms, ${build.Succeeded ? "built" : "failed"} in ${Math.round(build.Milliseconds)} ms, ${build.Memory}`);
        for (const problem of build.Problems) {
            say(`  ${problem.File}(${problem.Line},${problem.Column}): ${problem.Severity} ${problem.Id}: ${problem.Message}`);
        }

        let threw = null;
        if (build.Succeeded) {
            const at = performance.now();
            try {
                build.Assemblies.forEach((name, i) => page.Take(name, build.bytes[i], new Uint8Array()));
                const kept = page.Show();
                say(`  on screen ${Math.round(performance.now() - at)} ms later ${kept}`);
            } catch (error) {
                threw = String(error);
                say(`  threw ${threw}`);
            }
        }

        // Back to the agent: here the test server takes it.
        const report = { commit: build.commit, device: navigator.userAgent, succeeded: build.Succeeded, problems: build.Problems, threw };
        fetch("report", { method: "POST", body: JSON.stringify(report) }).catch(() => { });
    }
}
