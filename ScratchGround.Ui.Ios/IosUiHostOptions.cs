namespace ScratchGround;

/// <summary>How an <see cref="IosUiView"/> draws and what input it sends.</summary>
public sealed record IosUiHostOptions
{
    /// <summary>The most elements a description may hold; unlimited by default.</summary>
    public LayoutCapacity LayoutCapacity { get; init; } = LayoutCapacity.Unlimited;

    /// <summary>A colour to fill the view with under every frame, or null (the default) to leave it transparent so
    /// whatever is behind the view shows where the scene draws nothing.</summary>
    public DrawColor? ClearColor { get; init; }

    /// <summary>Draws the view's elements' aspects, including the app's own <see cref="IElementPaintAspect"/> data;
    /// null (the default) draws only the built-in ones.</summary>
    public ElementAspectRenderer? AspectRenderer { get; init; }

    /// <summary>Sends every finger as its own pointer, each with its own <see cref="UiInputEvent.PointerId"/>. Off by
    /// default, when only the first finger is followed. With it on, the first finger down on an interactive element
    /// presses it as usual, and the other fingers send pointer events (with the element under them in
    /// <see cref="UiInputEvent.ElementPath"/>) but neither press nor activate anything until that press ends.</summary>
    /// <remarks>The same as the browser host's <c>MultiTouch</c>, so an app's two-finger gestures work on both.
    /// Unlike the browser host, with it off there is no <see cref="UiInputKind.Pinch"/> yet.</remarks>
    public bool MultiTouch { get; init; }
}
