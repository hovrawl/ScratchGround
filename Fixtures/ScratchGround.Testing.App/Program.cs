using ScratchGround.Automation;
using ScratchGround.Web.Scenes;

var canvas = new DemoCanvas("app", "a test");
await canvas.MountAsync();
await UiAutomation.AttachAsync(canvas);
