using System.Runtime.InteropServices.JavaScript;
using ScratchGround.Designer.Web;

// The page (wwwroot/index.html) placed <canvas id="designer"> and started the runtime. Load the page's own storage and
// file module, then mount the Designer on the canvas. Main can return: the runtime keeps running and the host keeps
// drawing.
await JSHost.ImportAsync(WebFiles.ModuleName, WebFiles.ModuleUrl);
await JSHost.ImportAsync(WebDialogs.ModuleName, WebDialogs.ModuleUrl);
var canvas = new DesignerCanvas("designer");
await canvas.MountAsync();
await canvas.RestoreWorkingCopyAsync();
#if UI_AUTOMATION
await ScratchGround.Automation.UiAutomation.AttachAsync(canvas);
#endif
