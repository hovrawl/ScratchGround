// The app's own entry script: it starts the .NET runtime and runs the client's Main, which mounts ScratchGround on
// the page's canvas. Loading, errors and everything around the canvas are the page's to decide.
import { dotnet } from "./_framework/dotnet.js";

const status = document.getElementById("status");
try {
    const runtime = await dotnet.create();
    await runtime.runMain();
    status.remove();
} catch (error) {
    status.textContent = `Couldn't start: ${error.message ?? error}`;
    throw error;
}
