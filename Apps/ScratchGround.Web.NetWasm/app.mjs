// The app's own entry script: it opens the NetWasm module and calls its one export, which mounts ScratchGround on
// the page's canvas. scratchground.js is bundled into the module at build time from ScratchGround.Ui.Browser's
// static web assets, so the page loads no other script. Loading, errors and everything around the canvas are the
// page's to decide.
import { open } from "./browser/ScratchGround.Web.NetWasm.mjs";

const status = document.getElementById("status");
try {
    const app = await open();
    app.failure.then(error => {
        console.error(error);
        document.body.append(Object.assign(document.createElement("p"), {
            id: "status",
            textContent: `Stopped: ${error.message ?? error}`
        }));
    });
    await app.scratchGroundDemoMount();
    status.remove();
} catch (error) {
    status.textContent = `Couldn't start: ${error.message ?? error}`;
    throw error;
}
