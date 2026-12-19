using ScratchGround.Web.Scenes;

// The page (served by ScratchGround.Web.Server) placed <canvas id="scratchground"> and started the runtime; this
// mounts the scene on that canvas. Main can return: the runtime keeps running and the host keeps drawing.
var canvas = new DemoCanvas("scratchground", ".NET's WebAssembly runtime");
await canvas.MountAsync();
