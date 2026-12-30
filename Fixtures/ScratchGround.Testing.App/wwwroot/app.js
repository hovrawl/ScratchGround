// The page's entry script: start the .NET runtime and run the app's Main, which mounts it on the canvas.
import { dotnet } from "./_framework/dotnet.js";

const status = document.getElementById("status");
try {
    const runtime = await dotnet.create();
    await runtime.runMain();
    status.remove();
} catch (error) {
    status.textContent = `The app couldn't start: ${error.message ?? error}`;
    throw error;
}
