// Puts a running app within reach of the page's own scripts, for browser tests:
//   scratchground.automation.apps.<canvas id>.ask('{"op":"frame"}')
// UiAutomation in ScratchGround.Automation imports this. Nothing here runs unless the app attaches.

export function attach(name, ask) {
    const root = (globalThis.scratchground ??= {});
    const automation = (root.automation ??= { apps: {} });
    automation.apps[name] = { ask };
}

// Which tool on this computer to connect to, when the page's address says so.
export function connection() {
    return new URLSearchParams(globalThis.location?.search ?? "").get("scratchground");
}

// The canvas as it is, as a base64 PNG.
export function picture(canvasId) {
    return document.getElementById(canvasId)?.toDataURL("image/png").split(",")[1] ?? null;
}
