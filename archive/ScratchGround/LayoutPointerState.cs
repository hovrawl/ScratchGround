namespace ScratchGround;

/// <summary>What one routed pointer event changed and, on release, which stable target activated.</summary>
public readonly record struct LayoutPointerResult(bool Changed, bool CaptureWanted, string? ActivatedPath);

/// <summary>
/// Routes pointer input among application-owned button models. Native capture belongs to the input
/// window; this state remembers the stable element path that owned the press.
/// </summary>
public sealed class LayoutPointerState
{
    private readonly Dictionary<string, ButtonModel> buttons;
    private string? capturedPath;

    public LayoutPointerState(IReadOnlyDictionary<string, ButtonModel> buttons)
    {
        ArgumentNullException.ThrowIfNull(buttons);
        this.buttons = new Dictionary<string, ButtonModel>(StringComparer.Ordinal);
        foreach ((string path, ButtonModel model) in buttons)
        {
            if (string.IsNullOrEmpty(path))
            {
                throw new ArgumentException("Button paths must not be empty.", nameof(buttons));
            }
            ArgumentNullException.ThrowIfNull(model);
            this.buttons.Add(path, model);
        }
    }

    public LayoutPointerResult PointerMoved(ElementFrame frame, int x, int y, uint dpi)
    {
        return UpdateHover(HitPath(frame, x, y, dpi));
    }

    public LayoutPointerResult PointerLeft()
    {
        bool changed = false;
        foreach (ButtonModel model in buttons.Values)
        {
            changed |= model.PointerLeft().Changed;
        }
        return new LayoutPointerResult(changed, false, null);
    }

    public LayoutPointerResult ButtonDown(ElementFrame frame, int x, int y, uint dpi)
    {
        if (capturedPath is not null)
        {
            return default;
        }

        string? path = HitPath(frame, x, y, dpi);
        LayoutPointerResult hover = UpdateHover(path);
        if (path is null)
        {
            return hover;
        }

        ButtonResult down = buttons[path].ButtonDown(true);
        if (down.CaptureWanted)
        {
            capturedPath = path;
        }
        return new LayoutPointerResult(hover.Changed || down.Changed, down.CaptureWanted, null);
    }

    public LayoutPointerResult ButtonUp(ElementFrame frame, int x, int y, uint dpi)
    {
        string? path = HitPath(frame, x, y, dpi);
        if (capturedPath is not string ownerPath)
        {
            return UpdateHover(path);
        }

        capturedPath = null;
        bool changed = false;
        string? activatedPath = null;
        foreach ((string buttonPath, ButtonModel model) in buttons)
        {
            ButtonResult result = buttonPath == ownerPath
                ? model.ButtonUp(path == ownerPath)
                : model.PointerMoved(path == buttonPath);
            changed |= result.Changed;
            if (result.Activated)
            {
                activatedPath = buttonPath;
            }
        }

        return new LayoutPointerResult(changed, false, activatedPath);
    }

    public LayoutPointerResult CaptureLost()
    {
        if (capturedPath is not string ownerPath)
        {
            return default;
        }

        capturedPath = null;
        ButtonResult lost = buttons[ownerPath].CaptureLost();
        return new LayoutPointerResult(lost.Changed, false, null);
    }

    public LayoutPointerResult Reset()
    {
        capturedPath = null;
        bool changed = false;
        foreach (ButtonModel model in buttons.Values)
        {
            changed |= model.Visual != ButtonVisual.Normal;
            model.Reset();
        }
        return new LayoutPointerResult(changed, false, null);
    }

    private LayoutPointerResult UpdateHover(string? hotPath)
    {
        bool changed = false;
        foreach ((string path, ButtonModel model) in buttons)
        {
            changed |= model.PointerMoved(path == hotPath).Changed;
        }
        return new LayoutPointerResult(changed, false, null);
    }

    private string? HitPath(ElementFrame frame, int x, int y, uint dpi)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArrangedElement? target = frame.HitTestPixels(x, y, dpi);
        return target is not null && buttons.ContainsKey(target.Path) ? target.Path : null;
    }
}
