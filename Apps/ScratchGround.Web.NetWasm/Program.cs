using System.Runtime.InteropServices.JavaScript;
using ScratchGround.Web.Scenes;

namespace ScratchGround.Web.NetWasm;

/// <summary>The module's one export: the page calls it once to mount the demo scene on its canvas.</summary>
public static partial class DemoExports
{
    private static DemoCanvas? canvas;

    /// <summary>Mounts the demo scene on the canvas with id <c>scratchground</c>. A second call does nothing.</summary>
    [JSExport("scratchGroundDemoMount")]
    public static async Task Mount()
    {
        if (canvas is not null)
            return;

        canvas = new DemoCanvas("scratchground", "NetWasm");
        await canvas.MountAsync();
    }
}
