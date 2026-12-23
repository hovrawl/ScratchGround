using System.Runtime.CompilerServices;

namespace ScratchGround;

/// <summary>
/// The platform-neutral frame logic a host runs around its own window, input and drawing: lay out (build the layout
/// tree, run the layout pass, paint the frame's commands), present the app's description and drop the commands that
/// can't show, work out what changed since the last drawn frame, hit test pointer input against the presented
/// frame, track the pressed element so a press and release on the same interactive element activate it, and resolve
/// the cursor.
/// </summary>
/// <remarks>
/// It has no loop, clock, thread or platform calls: the host calls it from its own message loop or frame callback,
/// on its UI thread. Positions are in the host's physical pixels with the DPI they were measured at, as
/// <see cref="ElementFrame.HitTestPixels"/> takes them.
/// </remarks>
internal sealed class FrameCore
{
    private RenderCommandBuffer currentCommandBuffer = new();
    private RenderCommandBuffer previousCommandBuffer = new();
    private bool currentEncoded;
    private bool hasRenderedSurface;
    private string? pressedPath;
    private ElementFrame? frame;

    private UiLayout? layout;
    private readonly FrameCuller culler = new();

    /// <summary>Creates a frame core with no layout yet; the host sets one up with <see cref="SetUpLayout"/> once it has
    /// its text service.</summary>
    internal FrameCore()
    {
    }

    /// <summary>Creates a frame core that lays out with <paramref name="text"/>.</summary>
    internal FrameCore(ITextMeasurer text, LayoutCapacity capacity = LayoutCapacity.Unlimited) =>
        SetUpLayout(text, capacity);

    /// <summary>The presented frame from the last <c>Arrange</c>, or null before the first one.</summary>
    internal ElementFrame? Frame => frame;

    /// <summary>True while a primary press on an interactive element is waiting for its release.</summary>
    internal bool HasPress => pressedPath is not null;

    /// <summary>The flat encoded render commands for the current frame, populated on demand by <see cref="DirtyRegion"/> or <see cref="EnsureEncoded"/>.</summary>
    internal ReadOnlySpan<RenderCommand> EncodedCommands
    {
        get
        {
            EnsureEncoded();
            return currentCommandBuffer.Commands;
        }
    }

    /// <summary>Converts physical pixels at a DPI to logical units (DIPs).</summary>
    internal static float ToDips(int pixels, uint dpi) => pixels * 96f / dpi;

    /// <summary>
    /// Sets up the frame's layout stages: the layout tree, the layout pass and the frame painter, measuring text with
    /// <paramref name="text"/>. Call it once, on the UI thread, before the first <c>Arrange</c>.
    /// </summary>
    internal void SetUpLayout(ITextMeasurer text, LayoutCapacity capacity = LayoutCapacity.Unlimited,
        ElementAspectRenderer? aspectRenderer = null)
    {
        if (layout is not null)
        {
            throw new InvalidOperationException("The frame's layout is already set up.");
        }

        layout = new UiLayout(text, aspectRenderer, capacity: capacity);
    }

    /// <summary>Drops the layout's cached element paths and clip lists.</summary>
    internal void TrimLayoutCaches() => layout?.TrimCaches();

    /// <summary>Releases the layout; a later <c>Arrange</c> throws.</summary>
    internal void ReleaseLayout()
    {
        layout?.Dispose();
    }

    /// <summary>
    /// Lays out the description at the surface's size, lets the app present it, and keeps the presented frame for
    /// drawing and hit testing.
    /// </summary>
    internal ElementFrame Arrange(IReadOnlyList<ElementDescription> descriptions,
        int pixelWidth, int pixelHeight, uint dpi, Func<ElementFrame, ElementFrame>? present)
    {
        ElementFrame arranged = Layout.Arrange(descriptions, ToDips(pixelWidth, dpi), ToDips(pixelHeight, dpi));
        return Present(arranged, present);
    }

    /// <summary>
    /// Lays out a <see cref="UiBuilder"/> pass directly at the surface's size without materializing an intermediate
    /// <see cref="ElementDescription"/> snapshot, lets the app present it, and keeps the presented frame for drawing
    /// and hit testing.
    /// </summary>
    internal ElementFrame Arrange(UiBuilder builder, int pixelWidth, int pixelHeight, uint dpi,
        Func<ElementFrame, ElementFrame>? present)
    {
        ElementFrame arranged = Layout.Arrange(builder, ToDips(pixelWidth, dpi), ToDips(pixelHeight, dpi));
        return Present(arranged, present);
    }

    private UiLayout Layout =>
        layout ?? throw new InvalidOperationException("The frame's layout has not been set up.");

    private ElementFrame Present(ElementFrame arranged, Func<ElementFrame, ElementFrame>? present)
    {
        // Commands that can't show are dropped from the presented frame, so an element moving into view is drawn.
        ElementFrame presented = culler.Cull(present?.Invoke(arranged) ?? arranged);
        frame = presented;
        currentEncoded = false;
        return presented;
    }

    /// <summary>Ensures the current frame's commands are encoded into the active flat command buffer.</summary>
    internal void EnsureEncoded()
    {
        if (!currentEncoded)
        {
            currentCommandBuffer.Encode(CurrentFrame.Commands);
            currentEncoded = true;
        }
    }

    /// <summary>
    /// What to redraw for the current frame: the whole surface when nothing has been drawn yet or the host asks for
    /// it, otherwise the area whose commands differ from the last drawn frame's.
    /// </summary>
    /// <param name="redrawAll">True when something the commands don't show changed, such as the host's chrome.</param>
    /// <param name="pixelWidth">The surface width in physical pixels.</param>
    /// <param name="pixelHeight">The surface height in physical pixels.</param>
    /// <param name="dpi">The DPI the surface is drawn at.</param>
    internal DirtyRegionResult DirtyRegion(bool redrawAll, int pixelWidth, int pixelHeight, uint dpi)
    {
        if (frame is null)
        {
            return DirtyRegionResult.FullSurface;
        }

        EnsureEncoded();
        return hasRenderedSurface && !redrawAll
            ? FrameDirtyRegion.Compute(
                previousCommandBuffer.Commands,
                currentCommandBuffer.Commands,
                hasPrevious: true,
                pixelWidth,
                pixelHeight,
                dpi)
            : DirtyRegionResult.FullSurface;
    }

    /// <summary>Records that the current frame is now on the surface, swapping the double-buffered command storage.</summary>
    internal void MarkRendered()
    {
        EnsureEncoded();
        (previousCommandBuffer, currentCommandBuffer) = (currentCommandBuffer, previousCommandBuffer);
        hasRenderedSurface = true;
        currentEncoded = false;
    }

    /// <summary>Forgets what is on the surface (a new or lost surface), so the next frame redraws all of it.</summary>
    internal void ForgetRendered()
    {
        hasRenderedSurface = false;
        currentEncoded = false;
        currentCommandBuffer.Clear();
        previousCommandBuffer.Clear();
    }

    /// <summary>The element under a point of the presented frame, or null.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ArrangedElement? HitTest(int x, int y, uint dpi) => frame?.HitTestPixels(x, y, dpi);

    /// <summary>
    /// A primary press: hit tests it and remembers the element when it is interactive, so a release on the same
    /// element activates it.
    /// </summary>
    /// <returns>The element under the press, interactive or not, or null.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ArrangedElement? Press(int x, int y, uint dpi)
    {
        ArrangedElement? target = HitTest(x, y, dpi);
        pressedPath = target?.Options.Interaction is null ? null : target.Path;
        return target;
    }

    /// <summary>
    /// A primary release: hit tests it and ends the press. The release activates the pressed element only when it
    /// lands on that same interactive element.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal PointerRelease Release(int x, int y, uint dpi)
    {
        string? pressed = pressedPath;
        pressedPath = null;
        ArrangedElement? released = HitTest(x, y, dpi);
        ArrangedElement? activated = pressed is not null && released?.Path == pressed &&
                                     released.Options.Interaction is not null
            ? released
            : null;
        return new PointerRelease(released, activated);
    }

    /// <summary>The element under a point of the presented frame in DIPs, or null. For hosts that report pointer
    /// positions in logical units (the browser).</summary>
    internal ArrangedElement? HitTestDips(float x, float y) => frame?.HitTest(x, y);

    /// <summary>A primary press at a point in DIPs; see <see cref="Press(int, int, uint)"/>.</summary>
    internal ArrangedElement? PressDips(float x, float y)
    {
        ArrangedElement? target = HitTestDips(x, y);
        pressedPath = target?.Options.Interaction is null ? null : target.Path;
        pressX = x;
        pressY = y;
        return target;
    }

    /// <summary>
    /// A pointer move in DIPs while a press may be held: a finger or pen that moves further than
    /// <see cref="ScrollArea.TouchSlop"/> from where it pressed is dragging, not tapping, so the press is dropped and
    /// letting go activates nothing. A mouse keeps its press, as it always has.
    /// </summary>
    internal void MovedDips(float x, float y, UiPointerKind kind)
    {
        if (pressedPath is null || kind == UiPointerKind.Mouse)
        {
            return;
        }

        float dx = x - pressX;
        float dy = y - pressY;
        if (dx * dx + dy * dy > ScrollArea.TouchSlop * ScrollArea.TouchSlop)
        {
            pressedPath = null;
        }
    }

    /// <summary>A primary release at a point in DIPs; see <see cref="Release(int, int, uint)"/>.</summary>
    internal PointerRelease ReleaseDips(float x, float y)
    {
        string? pressed = pressedPath;
        pressedPath = null;
        ArrangedElement? released = HitTestDips(x, y);
        ArrangedElement? activated = pressed is not null && released?.Path == pressed &&
                                     released.Options.Interaction is not null
            ? released
            : null;
        return new PointerRelease(released, activated);
    }

    /// <summary>The cursor the presented frame asks for at a point in DIPs, or the default outside the surface.</summary>
    internal UiCursor ResolveCursorDips(bool pointerInside, float x, float y) =>
        pointerInside && frame is not null ? frame.ResolveCursor(x, y) : UiCursor.Default;

    /// <summary>Ends a press without activating anything (capture or focus was lost).</summary>
    internal void CancelPress() => pressedPath = null;

    private float pressX;
    private float pressY;

    /// <summary>The cursor the presented frame asks for at a point, or the default outside the surface.</summary>
    internal UiCursor ResolveCursor(bool pointerInside, int x, int y, uint dpi) =>
        pointerInside && frame is not null ? frame.ResolveCursorPixels(x, y, dpi) : UiCursor.Default;

    private ElementFrame CurrentFrame =>
        frame ?? throw new InvalidOperationException("No frame has been arranged yet.");
}

/// <summary>The result of a primary release: the element under it, and the element it activates, if any.</summary>
internal readonly record struct PointerRelease(ArrangedElement? Released, ArrangedElement? Activated);
