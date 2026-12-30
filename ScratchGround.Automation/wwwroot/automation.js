// Puts a running app within reach of the page's own scripts, for browser tests:
//   scratchground.automation.apps.<canvas id>.ask('{"op":"frame"}')
// UiAutomation in ScratchGround.Automation imports this. Nothing here runs unless the app attaches.

export function attach(name, ask) {
    const root = (globalThis.scratchground ??= {});
    const automation = (root.automation ??= { apps: {} });
    automation.apps[name] = { ask };
}
