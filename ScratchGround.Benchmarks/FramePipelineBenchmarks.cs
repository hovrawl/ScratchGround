using BenchmarkDotNet.Attributes;
using ScratchGround.Dock;

namespace ScratchGround.Benchmarks;

/// <summary>
/// The platform-neutral work a host does for every frame and every pointer move: describe, lay out, present, work out
/// what changed, and hit test. These are the steps the frame core shares between hosts, so their speed and
/// allocations must not change when the host code around them moves.
/// </summary>
/// <remarks>
/// Text is measured by a fixed-width stand-in so results don't depend on fonts or a window. Two scenes: the Dock
/// example with six tiles (a real app's description), and a generated list of 400 rows (a large, scrolling scene).
/// </remarks>
[MemoryDiagnoser]
public class FramePipelineBenchmarks
{
    private const float Width = 1120;
    private const float Height = 720;
    private const uint Dpi = 144;
    private const int PixelWidth = (int)(Width * Dpi / 96);
    private const int PixelHeight = (int)(Height * Dpi / 96);

    private readonly FixedWidthText text = new();
    private ClayLayoutAdapter dockLayout = null!;
    private ClayLayoutAdapter listLayout = null!;
    private DockScene dock = null!;
    private ListScene list = null!;
    private ElementFrame dockFrame = null!;
    private ElementFrame listFrame = null!;
    private ElementFrame listHoveredFrame = null!;
    private (int X, int Y)[] pointerPath = [];
    private string? inlinePressedPath;
    private ElementFrame? inlineFrame;
    private FrameCore dockCore = null!;
    private FrameCore listCore = null!;
    private FrameCore dockClickCore = null!;
    private FrameCore listClickCore = null!;

    /// <summary>Selects the scene for the per-scene benchmarks.</summary>
    [Params("Dock", "List400")]
    public string Scene { get; set; } = "Dock";

    [GlobalSetup]
    public void Setup()
    {
        dockLayout = new ClayLayoutAdapter(text);
        listLayout = new ClayLayoutAdapter(text);
        dock = new DockScene();
        while (dock.ItemCount < 6)
        {
            dock.Activate("add");
        }

        list = new ListScene(400);
        dockFrame = dockLayout.Arrange(dock.Describe(), Width, Height);
        listFrame = listLayout.Arrange(list.Describe(hoveredRow: -1), Width, Height);
        listHoveredFrame = listLayout.Arrange(list.Describe(hoveredRow: 3), Width, Height);

        dockCore = new FrameCore();
        dockCore.Arrange(dockLayout, dock.Describe(), PixelWidth, PixelHeight, Dpi, null);
        dockCore.MarkRendered();
        listCore = new FrameCore();
        listCore.Arrange(listLayout, list.Describe(hoveredRow: -1), PixelWidth, PixelHeight, Dpi, null);
        listCore.MarkRendered();
        dockClickCore = new FrameCore();
        dockClickCore.Arrange(dockLayout, dock.Describe(), PixelWidth, PixelHeight, Dpi, null);
        listClickCore = new FrameCore();
        listClickCore.Arrange(listLayout, list.Describe(hoveredRow: -1), PixelWidth, PixelHeight, Dpi, null);

        // A pointer sweeping diagonally across the window, in physical pixels, as WM_MOUSEMOVE delivers it.
        pointerPath = Enumerable.Range(0, 64)
            .Select(i => (PixelWidth * i / 64, PixelHeight * i / 64))
            .ToArray();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        dockLayout.Dispose();
        listLayout.Dispose();
    }

    /// <summary>The app's describe step alone.</summary>
    [Benchmark]
    public int Describe() => Scene == "Dock" ? dock.Describe().Count : list.Describe(hoveredRow: -1).Count;

    /// <summary>Describe and lay out: what every frame pays before drawing.</summary>
    [Benchmark]
    public int DescribeAndArrange() => Scene == "Dock"
        ? dockLayout.Arrange(dock.Describe(), Width, Height).Commands.Count
        : listLayout.Arrange(list.Describe(hoveredRow: -1), Width, Height).Commands.Count;

    /// <summary>
    /// The whole neutral part of a frame as <c>WindowsUiHost.RenderFrame</c> runs it: lay out at the window's size in
    /// DIPs, present (unchanged), and compare the commands with the previous frame's to find the dirty area.
    /// </summary>
    [Benchmark]
    public int FrameBuild()
    {
        if (Scene == "Dock")
        {
            ElementFrame arranged = dockLayout.Arrange(dock.Describe(), PixelWidth * 96f / Dpi, PixelHeight * 96f / Dpi);
            DirtyRegionResult dirty = FrameDirtyRegion.Compute(dockFrame.Commands, arranged.Commands, PixelWidth,
                PixelHeight, Dpi);
            return (int)dirty.Kind + arranged.Commands.Count;
        }

        ElementFrame next = listLayout.Arrange(list.Describe(hoveredRow: 3), PixelWidth * 96f / Dpi,
            PixelHeight * 96f / Dpi);
        DirtyRegionResult listDirty = FrameDirtyRegion.Compute(listFrame.Commands, next.Commands, PixelWidth,
            PixelHeight, Dpi);
        return (int)listDirty.Kind + next.Commands.Count;
    }

    private readonly UiBuilder hostBuilder = new();

    /// <summary>
    /// The same work as <see cref="FrameBuild"/>, through <c>FrameCore</c> and a host-reused <see cref="UiBuilder"/>
    /// as the Windows and browser hosts now run it: describe into the reusable builder, arrange and present, then
    /// compute the dirty area against the encoded command buffer from setup.
    /// </summary>
    [Benchmark]
    public int CoreFrameBuild()
    {
        FrameCore core = Scene == "Dock" ? dockCore : listCore;
        ClayLayoutAdapter layout = Scene == "Dock" ? dockLayout : listLayout;
        hostBuilder.Reset();
        if (Scene == "Dock")
        {
            dock.Describe(hostBuilder);
        }
        else
        {
            list.Describe(hostBuilder, hoveredRow: 3);
        }

        ElementFrame frame = core.Arrange(layout, hostBuilder, PixelWidth, PixelHeight, Dpi, null);
        DirtyRegionResult dirty = core.DirtyRegion(false, PixelWidth, PixelHeight, Dpi);
        return (int)dirty.Kind + frame.Commands.Count;
    }

    /// <summary>
    /// 32 clicks (press then release) along the pointer path, written the way the host did before the move: hit test,
    /// remember the pressed path, hit test the release and compare paths, reading the frame and the pressed
    /// path from fields as the host did.
    /// </summary>
    [Benchmark]
    public int ClicksInline()
    {
        inlineFrame = Scene == "Dock" ? dockFrame : listFrame;
        int activations = 0;
        for (int i = 0; i + 1 < pointerPath.Length; i += 2)
        {
            (int downX, int downY) = pointerPath[i];
            ArrangedElement? target = inlineFrame?.HitTestPixels(downX, downY, Dpi);
            inlinePressedPath = target?.Options.Interaction is null ? null : target.Path;
            string? pressed = inlinePressedPath;
            inlinePressedPath = null;
            ArrangedElement? released = inlineFrame?.HitTestPixels(downX + 1, downY + 1, Dpi);
            if (pressed is not null && released?.Path == pressed && released.Options.Interaction is not null)
            {
                activations++;
            }
        }

        return activations;
    }

    /// <summary>The same 32 clicks through <c>FrameCore.Press</c> and <c>FrameCore.Release</c>.</summary>
    [Benchmark]
    public int ClicksCore()
    {
        FrameCore core = Scene == "Dock" ? dockClickCore : listClickCore;
        int activations = 0;
        for (int i = 0; i + 1 < pointerPath.Length; i += 2)
        {
            (int downX, int downY) = pointerPath[i];
            core.Press(downX, downY, Dpi);
            if (core.Release(downX + 1, downY + 1, Dpi).Activated is not null)
            {
                activations++;
            }
        }

        return activations;
    }

    /// <summary>The dirty-area comparison alone, between a frame and the same frame with one row hovered.</summary>
    [Benchmark]
    public int DirtyRegion()
    {
        DirtyRegionResult dirty = Scene == "Dock"
            ? FrameDirtyRegion.Compute(dockFrame.Commands, dockFrame.Commands, PixelWidth, PixelHeight, Dpi)
            : FrameDirtyRegion.Compute(listFrame.Commands, listHoveredFrame.Commands, PixelWidth, PixelHeight, Dpi);
        return (int)dirty.Kind;
    }

    /// <summary>64 pointer moves hit tested against the presented frame, as the host does for each mouse message.</summary>
    [Benchmark]
    public int HitTestSweep()
    {
        ElementFrame frame = Scene == "Dock" ? dockFrame : listFrame;
        int hits = 0;
        foreach ((int x, int y) in pointerPath)
        {
            if (frame.HitTestPixels(x, y, Dpi) is not null)
            {
                hits++;
            }
        }

        return hits;
    }
}
