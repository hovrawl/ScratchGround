using CoreAnimation;
using CoreGraphics;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace ScratchGround;

/// <summary>
/// A ScratchGround scene as a <see cref="UIView"/>. Subclass it, describe the UI from app state in
/// <see cref="Describe"/>, and put it in one of the app's own view controllers.
/// </summary>
/// <remarks>
/// <para>
/// The iPhone and iPad counterpart of the Windows host's <c>WindowsUiWindow</c> and the browser host's
/// <c>BrowserUiCanvas</c>, with the same hooks in the same order. It draws once it is on a window, at the view's size.
/// </para>
/// <para>
/// Input arrives as the platform-neutral <see cref="UiInputEvent"/>, with positions in DIPs (points). The view is
/// transparent unless <see cref="IosUiHostOptions.ClearColor"/> says otherwise, so it can lie over a view of the
/// app's own.
/// </para>
/// </remarks>
public abstract class IosUiView : UIView
{
    /// <summary>Makes the view and its host. Nothing is drawn until the view is on a window.</summary>
    /// <param name="options">How to draw and what input to send.</param>
    protected IosUiView(IosUiHostOptions options) : base(CGRect.Empty)
    {
        ArgumentNullException.ThrowIfNull(options);
        Host = new IosUiHost(this, options);
        MultipleTouchEnabled = options.MultiTouch;
        BackgroundColor = UIColor.Clear;
        Opaque = false;
        traits = this.RegisterForTraitChanges<UITraitUserInterfaceStyle, UITraitDisplayScale>((_, _) =>
        {
            Host.SetAppearance(TraitCollection.UserInterfaceStyle);
            SetNeedsLayout();
        });
    }

    private readonly IUITraitChangeRegistration traits;

    /// <summary>The view's layer is a Metal one.</summary>
    [Export("layerClass")]
    public static Class GetLayerClass() => new(typeof(CAMetalLayer));

    /// <summary>The host that draws the view. Use it to redraw and to read the size and clock.</summary>
    protected IosUiHost Host { get; }

    /// <summary>Completes when the view is disposed, or faults with the exception from a hook that stopped it.</summary>
    public Task Stopped => Host.Stopped;

    /// <inheritdoc />
    public override void MovedToWindow()
    {
        base.MovedToWindow();
        if (Window is { } window)
        {
            Host.SetAppearance(TraitCollection.UserInterfaceStyle);
            Host.Attach(window);
        }
        else
        {
            Host.Detach();
        }
    }

    /// <inheritdoc />
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        if (Window is not null)
        {
            Host.Resize(Bounds.Width, Bounds.Height, TraitCollection.DisplayScale > 0 ? TraitCollection.DisplayScale : 1);
        }
    }

    /// <inheritdoc />
    public override void TouchesBegan(NSSet touches, UIEvent? evt) => Send(touches);

    /// <inheritdoc />
    public override void TouchesMoved(NSSet touches, UIEvent? evt) => Send(touches);

    /// <inheritdoc />
    public override void TouchesEnded(NSSet touches, UIEvent? evt) => Send(touches);

    /// <inheritdoc />
    public override void TouchesCancelled(NSSet touches, UIEvent? evt) => Send(touches);

    private void Send(NSSet touches)
    {
        foreach (UITouch touch in touches.ToArray<UITouch>())
        {
            Host.Touch(touch);
        }
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Host.Dispose();
            this.UnregisterForTraitChanges(traits);
            traits.Dispose();
        }

        base.Dispose(disposing);
    }

    internal void InvokeDescribe(UiBuilder ui, ITextLayoutMeasurer layout) => Describe(ui, layout);
    internal void InvokeActivate(ArrangedElement element) => OnActivate(element);
    internal bool InvokeInput(UiInputEvent input) => OnInput(input);
    internal bool InvokeHasActiveAnimations() => HasActiveAnimations();
    internal void InvokeAdvanceAnimations(double elapsed, double delta) => AdvanceAnimations(elapsed, delta);
    internal ElementFrame InvokePresentFrame(ElementFrame arranged) => PresentFrame(arranged);
    internal void InvokeStarted() => OnStarted();

    /// <summary>Runs once after the first frame is drawn. Start loading data here.</summary>
    protected virtual void OnStarted()
    {
    }

    /// <summary>Describes the whole UI for one frame into the host-owned <paramref name="ui"/> builder.</summary>
    /// <param name="ui">The host-owned reusable builder for this frame. Do not keep it outside <see cref="Describe"/>.</param>
    /// <param name="layout">The host's text measurer (it also implements <see cref="ITextEditorLayout"/>).</param>
    /// <remarks>Called for the first frame and on every redraw. Build the description from app state and don't change
    /// state here. A description that breaks a layout rule throws and stops the host.</remarks>
    protected abstract void Describe(UiBuilder ui, ITextLayoutMeasurer layout);

    /// <summary>Called when the user taps an interactive element: a press and release on the same element that has
    /// <see cref="ElementOptions.Interaction"/>. The host redraws afterwards.</summary>
    /// <param name="element">The activated element.</param>
    protected virtual void OnActivate(ArrangedElement element)
    {
    }

    /// <summary>Receives every input event.</summary>
    /// <param name="input">The event.</param>
    /// <returns>True when app state changed and the view must be redrawn.</returns>
    protected virtual bool OnInput(UiInputEvent input) => false;

    /// <summary>Return true while app-owned animation is running, so the host keeps calling
    /// <see cref="AdvanceAnimations"/> and redrawing on every frame.</summary>
    /// <returns>Whether animation frames are needed.</returns>
    protected virtual bool HasActiveAnimations() => false;

    /// <summary>Advances app-owned animation by one frame, before the frame is described and drawn.</summary>
    /// <param name="elapsedSeconds">Seconds since the host was made.</param>
    /// <param name="deltaSeconds">Seconds since the previous animation frame. Time in the background doesn't count.</param>
    protected virtual void AdvanceAnimations(double elapsedSeconds, double deltaSeconds)
    {
    }

    /// <summary>Returns the frame to draw and hit-test in place of the freshly arranged one.</summary>
    /// <param name="arrangedFrame">The frame as laid out from <see cref="Describe"/>.</param>
    /// <returns>The frame to show; by default <paramref name="arrangedFrame"/> unchanged.</returns>
    protected virtual ElementFrame PresentFrame(ElementFrame arrangedFrame) => arrangedFrame;
}
