using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.DirectComposition;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ScratchGround;

/// <summary>A floating panel's look, in logical units: its corner radius and its shadow.</summary>
internal readonly record struct PanelStyle(float CornerRadius, float ShadowOffsetY, ShadowStyle Shadow);

/// <summary>
/// A small independent visual above a panel, for something that changes often and must not disturb the
/// panel's own surface, such as a blinking caret. Moving or hiding it changes visual properties only, so
/// no surface is redrawn. It lives in the panel's tree, so it moves and scales with the panel; it is not
/// covered by the panel's fade, so hide it before the panel fades. Valid until the panel is disposed.
/// </summary>
internal sealed class PanelOverlay
{
    private readonly GraphicsDevices devices;
    private readonly IDCompositionVisual visual;
    private readonly IDCompositionEffectGroup effect;
    private readonly int originX;
    private readonly int originY;
    private int x = int.MinValue;
    private int y = int.MinValue;
    private bool visible;

    public PanelOverlay(
        GraphicsDevices devices,
        IDCompositionVisual visual,
        IDCompositionEffectGroup effect,
        int originX,
        int originY)
    {
        this.devices = devices;
        this.visual = visual;
        this.effect = effect;
        this.originX = originX;
        this.originY = originY;
    }

    /// <summary>Positions the overlay (in the panel's pixels) and shows or hides it, committing only if something changed.</summary>
    public void Set(int panelX, int panelY, bool show)
    {
        if (panelX == x && panelY == y && show == visible)
        {
            return;
        }

        if (panelX != x || panelY != y)
        {
            visual.SetOffsetX(originX + panelX);
            visual.SetOffsetY(originY + panelY);
            x = panelX;
            y = panelY;
        }

        if (show != visible)
        {
            effect.SetOpacity(show ? 1 : 0);
            visible = show;
        }

        devices.Composition.Commit();
    }
}

internal enum PanelAnimation
{
    Summon,
    Dismiss,
    Recover
}

/// <summary>
/// A floating rounded panel with a shadow, as composition visuals in its own click-through window, plus
/// (at rest) an invisible input window shaped to the panel. The tree is a group visual that carries the
/// animated offset and scale about the panel's center, holding a shadow visual behind a panel visual that
/// each carry their own opacity (an effect on a parent applying to its children was not verified, so it
/// is not relied on). The panel's content is a draw callback in logical units.
/// </summary>
internal sealed unsafe class FloatingPanel : IDisposable
{
    private readonly GraphicsDevices devices;
    private readonly BarLayout layout;
    private readonly uint dpi;
    private readonly PanelStyle style;
    private readonly Action<float, float> draw;
    private readonly ComOwner owner = new();

    private HWND visualWindow;
    private HWND inputWindow;
    private PixelRect? nativeCaret;
    private bool nativeCaretUnavailable;

    private IDCompositionVisual? group;
    private IDCompositionScaleTransform? scale;
    private IDCompositionEffectGroup? panelEffect;
    private IDCompositionEffectGroup? shadowEffect;
    private IDCompositionSurface? panelSurface;

    public FloatingPanel(
        GraphicsDevices devices,
        BarLayout layout,
        uint dpi,
        PanelStyle style,
        Action<float, float> draw,
        string title)
    {
        this.devices = devices;
        this.layout = layout;
        this.dpi = dpi;
        this.style = style;
        this.draw = draw;

        try
        {
            visualWindow = FloatingWindows.CreateVisualWindow(layout.Window, title);
            BuildVisuals();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Shows the window without activating it, then makes it click-through (that order, see CreateVisualWindow).</summary>
    public void Show()
    {
        PInvoke.ShowWindow(visualWindow, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);
        FloatingWindows.MakeClickThrough(visualWindow);
    }

    /// <summary>Hides the retained visual window without disposing its composition tree or panel surface.</summary>
    public void Hide()
    {
        PInvoke.ShowWindow(visualWindow, SHOW_WINDOW_CMD.SW_HIDE);
    }

    /// <summary>Creates the input window over the panel's rounded shape: clicks on the panel are captured.</summary>
    public void CreateInput(string title, Action? entered = null, Action? left = null, Action? clicked = null)
    {
        CreateInput(title, new InputRegion { Entered = entered, Left = left, Clicked = clicked });
    }

    /// <summary>
    /// Creates the input window with full pointer handling. Its client coordinates are the panel's own
    /// pixels (the window is exactly the panel's rectangle).
    /// </summary>
    public void CreateInput(string title, InputRegion region, bool activating = false)
    {
        int diameter = 2 * Placement.ToPhysical(style.CornerRadius, dpi);
        inputWindow = FloatingWindows.CreateInputWindow(title, layout.Visual, region, diameter, activating);
    }

    /// <summary>Gives the (activating) input window the keyboard. Returns whether Windows allowed it.</summary>
    public bool Activate()
    {
        return !inputWindow.IsNull && FloatingWindows.TryActivate(inputWindow);
    }

    /// <summary>
    /// Publishes an insertion rectangle in input-window client pixels for Windows text-input UI.
    /// CreateCaret starts hidden; never call ShowCaret, because our composition visual draws it.
    /// This must run on the owning UI thread, like all other window operations.
    /// </summary>
    public void SetNativeCaret(PixelRect? rectangle)
    {
        if (rectangle is not { } requested || inputWindow.IsNull || PInvoke.GetFocus() != inputWindow)
        {
            ClearNativeCaret();
            nativeCaretUnavailable = false;
            return;
        }

        if (nativeCaretUnavailable || nativeCaret == requested)
        {
            return;
        }

        if (nativeCaret is not { } previous || previous.Width != requested.Width || previous.Height != requested.Height)
        {
            ClearNativeCaret();
            if (!PInvoke.CreateCaret(inputWindow, default, Math.Max(1, requested.Width), Math.Max(1, requested.Height)))
            {
                Console.Error.WriteLine(Native.LastError("Creating the hidden Windows caret failed."));
                nativeCaretUnavailable = true;
                return;
            }
            nativeCaret = requested;
        }

        if (!PInvoke.SetCaretPos(requested.X, requested.Y))
        {
            Console.Error.WriteLine(Native.LastError("Positioning the hidden Windows caret failed."));
            ClearNativeCaret();
            nativeCaretUnavailable = true;
            return;
        }

        nativeCaret = requested;
    }

    private void ClearNativeCaret()
    {
        if (nativeCaret is null)
        {
            return;
        }

        if (!PInvoke.DestroyCaret())
        {
            Console.Error.WriteLine(Native.LastError("Destroying the hidden Windows caret failed."));
        }
        nativeCaret = null;
    }

    private const uint InputTimerId = 1;

    /// <summary>Starts a repeating timer that calls the input region's Timer callback. It dies with the window.</summary>
    public void StartInputTimer(uint intervalMilliseconds)
    {
        if (!inputWindow.IsNull)
        {
            PInvoke.SetTimer(inputWindow, InputTimerId, intervalMilliseconds, null);
        }
    }

    public void StopInputTimer()
    {
        if (!inputWindow.IsNull)
        {
            PInvoke.KillTimer(inputWindow, InputTimerId);
        }
    }

    /// <summary>
    /// Adds a small overlay visual above the panel and its shadow, drawn once by <paramref name="draw"/> (in
    /// logical units) into its own surface of the given pixel size. It starts hidden.
    /// </summary>
    public PanelOverlay CreateOverlay(int widthPixels, int heightPixels, Action<float, float> draw)
    {
        IDCompositionDevice composition = devices.Composition;

        IDCompositionSurface surface = owner.Add(devices.CreateSurface(widthPixels, heightPixels));
        devices.DrawIntoSurface(surface, widthPixels, heightPixels, dpi, null, draw);

        composition.CreateVisual(out IDCompositionVisual overlayVisual);
        owner.Add(overlayVisual);
        overlayVisual.SetContent(surface);

        composition.CreateEffectGroup(out IDCompositionEffectGroup overlayEffect);
        owner.Add(overlayEffect);
        overlayEffect.SetOpacity(0);
        overlayVisual.SetEffect(overlayEffect);

        // With no reference visual, FALSE means above every sibling (below no sibling).
        // TRUE would put the caret behind the panel and shadow, making it invisible.
        group!.AddVisual(overlayVisual, false, null);
        composition.Commit();

        PixelRect origin = layout.VisualInWindow;
        return new PanelOverlay(devices, overlayVisual, overlayEffect, origin.X, origin.Y);
    }

    /// <summary>
    /// Redraws only a rectangle of the panel (in the panel's pixels), replaying the draw callback clipped
    /// to it, and commits. Call when state changes, never per frame.
    /// </summary>
    public void Redraw(PixelRect dirty)
    {
        PixelRect panel = layout.VisualInWindow;
        int left = Math.Max(0, dirty.X);
        int top = Math.Max(0, dirty.Y);
        int right = Math.Min(panel.Width, dirty.Right);
        int bottom = Math.Min(panel.Height, dirty.Bottom);

        if (right <= left || bottom <= top || panelSurface is null)
        {
            return;
        }

        devices.DrawIntoSurface(
            panelSurface,
            panel.Width,
            panel.Height,
            dpi,
            new RECT { left = left, top = top, right = right, bottom = bottom },
            draw);
        devices.Composition.Commit();
    }

    public void DestroyInput()
    {
        ClearNativeCaret();
        nativeCaretUnavailable = false;
        FloatingWindows.DestroyInputWindow(ref inputWindow);
    }

    /// <summary>Applies one animation frame. Offsets are logical units; the caller commits.</summary>
    public void SetPresentation(Presentation presentation)
    {
        float pixelsPerLogical = (float)dpi / Placement.BaseDpi;

        group!.SetOffsetX(presentation.OffsetX * pixelsPerLogical);
        group.SetOffsetY(presentation.OffsetY * pixelsPerLogical);
        scale!.SetScaleX(presentation.ScaleX);
        scale.SetScaleY(presentation.ScaleY);
        panelEffect!.SetOpacity(presentation.Opacity);
        shadowEffect!.SetOpacity(presentation.Opacity);
    }

    public void Dispose()
    {
        DestroyInput();

        if (!visualWindow.IsNull)
        {
            PInvoke.DestroyWindow(visualWindow);
            visualWindow = default;
        }

        owner.Dispose();
    }

    private void BuildVisuals()
    {
        IDCompositionDevice composition = devices.Composition;

        composition.CreateTargetForHwnd(visualWindow, true, out IDCompositionTarget target);
        owner.Add(target);

        composition.CreateVisual(out IDCompositionVisual root);
        owner.Add(root);

        composition.CreateVisual(out IDCompositionVisual groupVisual);
        group = owner.Add(groupVisual);

        PixelRect panel = layout.VisualInWindow;
        int shadowMargin = style.Shadow.MarginPixels(dpi);
        int shadowOffsetY = Placement.ToPhysical(style.ShadowOffsetY, dpi);

        // Scale about the panel's center, in the group's (window) coordinates.
        composition.CreateScaleTransform(out IDCompositionScaleTransform scaleTransform);
        scale = owner.Add(scaleTransform);
        scaleTransform.SetCenterX(panel.X + panel.Width / 2f);
        scaleTransform.SetCenterY(panel.Y + panel.Height / 2f);
        scaleTransform.SetScaleX(1);
        scaleTransform.SetScaleY(1);
        groupVisual.SetTransform(scaleTransform);

        // Shadow: the panel plus the shadow margin on every side, drawn once by stretching the tile.
        int shadowWidth = panel.Width + 2 * shadowMargin;
        int shadowHeight = panel.Height + 2 * shadowMargin;
        IDCompositionSurface shadowSurface = owner.Add(devices.CreateSurface(shadowWidth, shadowHeight));
        devices.DrawShadow(shadowSurface, shadowWidth, shadowHeight, dpi, style.Shadow);

        composition.CreateVisual(out IDCompositionVisual shadowVisual);
        owner.Add(shadowVisual);
        shadowVisual.SetContent(shadowSurface);
        shadowVisual.SetOffsetX(panel.X - shadowMargin);
        shadowVisual.SetOffsetY(panel.Y - shadowMargin + shadowOffsetY);
        composition.CreateEffectGroup(out IDCompositionEffectGroup shadowOpacity);
        shadowEffect = owner.Add(shadowOpacity);
        shadowVisual.SetEffect(shadowOpacity);

        // The panel itself, drawn by the caller's callback.
        panelSurface = owner.Add(devices.CreateSurface(panel.Width, panel.Height));
        devices.DrawIntoSurface(panelSurface, panel.Width, panel.Height, dpi, null, draw);

        composition.CreateVisual(out IDCompositionVisual panelVisual);
        owner.Add(panelVisual);
        panelVisual.SetContent(panelSurface);
        panelVisual.SetOffsetX(panel.X);
        panelVisual.SetOffsetY(panel.Y);
        composition.CreateEffectGroup(out IDCompositionEffectGroup panelOpacity);
        panelEffect = owner.Add(panelOpacity);
        panelVisual.SetEffect(panelOpacity);

        // Sibling order is explicit: the panel is inserted above the shadow.
        groupVisual.AddVisual(shadowVisual, true, null);
        groupVisual.AddVisual(panelVisual, true, shadowVisual);
        root.AddVisual(groupVisual, true, null);

        target.SetRoot(root);
        composition.Commit();
    }
}

/// <summary>
/// Runs summon, dismiss, and recover animations on a panel from elapsed time. A recovery glides from
/// the last frame shown back to rest, so an interrupted dismissal never jumps. The travel is in logical
/// units; a negative travel enters from below instead of from above.
/// </summary>
internal sealed class PanelAnimator(GraphicsDevices devices, float travel)
{
    private long start;
    private Presentation recoverFrom = Presentation.Rest;

    public bool Running { get; private set; }

    public PanelAnimation Kind { get; private set; }

    /// <summary>The last frame applied.</summary>
    public Presentation Last { get; private set; } = Presentation.Rest;

    /// <summary>
    /// Applies the invisible first frame of a summon and commits it before the window is shown: property
    /// changes only take effect on Commit, so without this the panel would be visible at rest until the
    /// first tick.
    /// </summary>
    public void PrepareSummon(FloatingPanel panel)
    {
        Last = Transitions.Summon(0, travel);
        panel.SetPresentation(Last);
        devices.Composition.Commit();
    }

    public void Start(PanelAnimation kind)
    {
        if (kind == PanelAnimation.Recover)
        {
            recoverFrom = Last;
        }

        Kind = kind;
        Running = true;
        start = Stopwatch.GetTimestamp();
    }

    public void Cancel()
    {
        Running = false;
    }

    /// <summary>Applies one frame from elapsed time and commits it. Returns true when the animation finished.</summary>
    public bool Advance(FloatingPanel panel)
    {
        double elapsed = Stopwatch.GetElapsedTime(start).TotalSeconds;

        Last = Kind switch
        {
            PanelAnimation.Summon => Transitions.Summon(elapsed, travel),
            PanelAnimation.Dismiss => Transitions.Dismiss(elapsed, travel),
            _ => Transitions.Recover(recoverFrom, elapsed)
        };
        panel.SetPresentation(Last);
        devices.Composition.Commit();

        double duration = Kind switch
        {
            PanelAnimation.Summon => Transitions.SummonSeconds,
            PanelAnimation.Dismiss => Transitions.DismissSeconds,
            _ => Transitions.RecoverSeconds
        };

        if (elapsed < duration)
        {
            return false;
        }

        Running = false;
        return true;
    }
}
