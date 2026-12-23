using ScratchGroundApp;

// The page (wwwroot/index.html) placed <canvas id="app"> and started the runtime. Mount the app on it; Main can
// return, and the runtime keeps running and the host keeps drawing.
var canvas = new AppCanvas("app");
await canvas.MountAsync();
