using ScratchGround;

namespace IpadCompile;

/// <summary>
/// An app the iPad can show: the same hooks as WindowsUiWindow, BrowserUiCanvas and IosUiView, on a plain class. The
/// previewing app is the host and forwards to it. A project has one class that derives from this.
/// </summary>
public abstract class PreviewApp
{
    /// <summary>Asks the host for another frame. Set by the host before the first one.</summary>
    public Action Invalidate { get; set; } = () => { };

    public abstract void Describe(UiBuilder ui, ITextLayoutMeasurer layout);
    public virtual ElementFrame PresentFrame(ElementFrame arranged) => arranged;
    public virtual void OnActivate(ArrangedElement element) { }
    public virtual bool OnInput(UiInputEvent input) => false;
    public virtual bool HasActiveAnimations() => false;
    public virtual void AdvanceAnimations(double elapsedSeconds, double deltaSeconds) { }

    /// <summary>What to carry over when a newer build of the app replaces this one. Plain text, so it doesn't matter
    /// that the two builds' types differ.</summary>
    public virtual string? SaveState() => null;
    public virtual void RestoreState(string state) { }
}
