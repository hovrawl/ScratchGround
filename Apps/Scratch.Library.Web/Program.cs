using System.Runtime.InteropServices.JavaScript;
using Scratch.Library.Web;

// The page (wwwroot/index.html) placed <canvas id="library"> and started the runtime. Load the page's own module
// (file picker, image decoding, browser storage), bring back the library's files, then mount the scene. Main can
// return: the runtime keeps running and the host keeps drawing.
await JSHost.ImportAsync(WebLibraryPlatform.ModuleName, WebLibraryPlatform.ModuleUrl);
await WebLibraryPlatform.RestoreFilesAsync();
var canvas = new LibraryCanvas("library");
await canvas.MountAsync();
