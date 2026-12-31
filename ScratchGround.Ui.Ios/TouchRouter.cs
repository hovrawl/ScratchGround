namespace ScratchGround;

/// <summary>
/// Turns the view's touches into <see cref="UiInputEvent"/>s and presses, the way the browser host does with
/// pointers. It has no UIKit in it, so the tests run it on any machine.
/// </summary>
internal sealed class TouchRouter(
    FrameCore core,
    bool multiTouch,
    Func<UiInputEvent, bool> dispatch,
    Action<ArrangedElement> activate,
    Func<double> now)
{
    // The finger holding the current press. With multiTouch, others neither press nor feed the press.
    private int? pressId;

    internal void Down(int id, float x, float y, UiPointerKind kind)
    {
        ArrangedElement? target;
        if (IsBystander(id, kind))
        {
            target = core.HitTestDips(x, y);
        }
        else
        {
            target = core.PressDips(x, y);
            pressId = core.HasPress ? id : null;
        }

        Send(UiInputKind.PointerDown, id, x, y, target?.Path, kind);
    }

    internal void Moved(int id, float x, float y, UiPointerKind kind)
    {
        if (!IsBystander(id, kind))
        {
            core.MovedDips(x, y, kind);
        }

        Send(UiInputKind.PointerMoved, id, x, y, core.HitTestDips(x, y)?.Path, kind);
    }

    internal void Up(int id, float x, float y, UiPointerKind kind)
    {
        if (IsBystander(id, kind))
        {
            Send(UiInputKind.PointerUp, id, x, y, core.HitTestDips(x, y)?.Path, kind);
            return;
        }

        PointerRelease release = core.ReleaseDips(x, y);
        pressId = null;
        Send(UiInputKind.PointerUp, id, x, y, release.Released?.Path, kind);
        if (release.Activated is { } activated)
        {
            activate(activated);
        }

        // A lifted finger is nowhere. With several, an app that hovers by position would lose the ones still down.
        if (!multiTouch)
        {
            Send(UiInputKind.PointerLeft, id, -1, -1, null, kind);
        }
    }

    /// <summary>The system took the touch away (a call, a system gesture, the app leaving the screen).</summary>
    internal void Cancelled(int id, UiPointerKind kind)
    {
        if (!IsBystander(id, kind))
        {
            core.CancelPress();
            pressId = null;
        }

        Send(UiInputKind.PointerCaptureLost, id, -1, -1, null, kind);
    }

    private bool IsBystander(int id, UiPointerKind kind) =>
        multiTouch && kind == UiPointerKind.Touch && core.HasPress && id != pressId;

    private void Send(UiInputKind kind, int id, float x, float y, string? path, UiPointerKind pointer) =>
        dispatch(new UiInputEvent(kind, core.Frame, path, null, x, y, now()) with { PointerKind = pointer, PointerId = id });
}
