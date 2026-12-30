namespace ScratchGround.Testing;

/// <summary>
/// A page with no browser behind it. It keeps the state scratchground.js and the browser keep between them (clock,
/// frame request, caret timer, focus, pointer capture, touches) and sends the host the same events in the same order.
/// It draws nothing and measures text roughly.
/// </summary>
/// <remarks>Keep the pointer, pinch and focus handling in step with <c>mount</c> in
/// ScratchGround.Ui.Browser/wwwroot/scratchground.js.</remarks>
internal sealed class HeadlessPage(HeadlessOptions options) : BrowserPage
{
    private const int Move = 0, Down = 1, Up = 2, Leave = 3, Cancel = 4;

    private readonly double[] eventArguments = new double[BrowserEvents.MaxArguments];
    private readonly Dictionary<int, (float X, float Y)> touches = [];
    private readonly HashSet<int> captured = [];
    private readonly Queue<int> lostCaptures = new();
    private readonly HashSet<int> inside = [];
    private Func<int, string?, bool>? onEvent;
    private Action<double>? onFrame;
    private double caretInterval;
    private double caretDue;
    private double? pinchDistance;
    private bool multiTouch;
    private int emitting;

    internal double Milliseconds { get; private set; }
    internal bool FrameRequested { get; private set; }
    internal int FramesDrawn { get; private set; }
    internal bool Focused { get; private set; }
    internal bool TextInput { get; private set; }
    internal UiCursor Cursor { get; private set; } = UiCursor.Default;
    internal string? Clipboard { get; private set; }
    internal ElementFrame? Arranged { get; private set; }
    internal float Width { get; private set; } = options.Width;
    internal float Height { get; private set; } = options.Height;
    internal float PixelRatio { get; private set; } = options.PixelRatio;
    internal float KeyboardInset { get; private set; }

    internal override Task Load() => Task.CompletedTask;

    internal override Func<ElementFrame, ElementFrame> Watch(Func<ElementFrame, ElementFrame> present) => frame =>
    {
        Arranged = frame;
        return present(frame);
    };

    internal override Task Mount(int hostId, string canvasId, Func<int, string?, bool> onEvent, Action<double> onFrame)
    {
        this.onEvent = onEvent;
        this.onFrame = onFrame;
        SetColorScheme(options.ColorScheme);
        SendResize();
        return Task.CompletedTask;
    }

    internal override void ReadEvent(Span<double> into) => eventArguments.CopyTo(into);

    internal override void Unmount(int hostId)
    {
        onEvent = null;
        onFrame = null;
        FrameRequested = false;
        caretInterval = 0;
    }

    internal override void RequestFrame(int hostId) => FrameRequested = true;
    internal override double Now() => Milliseconds;

    internal override void SetCaretTimer(int hostId, int intervalMilliseconds)
    {
        caretInterval = intervalMilliseconds;
        caretDue = Milliseconds + intervalMilliseconds;
    }

    internal override void SetCursor(int hostId, UiCursor cursor) => Cursor = cursor;

    internal override void SetPointerCapture(int hostId, int pointerId, bool capture)
    {
        if (capture)
        {
            captured.Add(pointerId);
        }
        else if (captured.Remove(pointerId))
        {
            // A browser reports the loss after the event being handled, not from inside this call.
            lostCaptures.Enqueue(pointerId);
        }
    }

    internal override void SetMultiTouch(int hostId, bool on) => multiTouch = on;
    internal override void SetTextInput(int hostId, bool active) => TextInput = active;
    internal override void Focus(int hostId) => GainFocus();

    internal override bool WriteClipboard(string text)
    {
        Clipboard = text;
        return true;
    }

    // 0.55 of the size per character and 1.35 per line: the figures ScratchGround's own tests have always used. Close
    // enough to see what fits, and the same on every machine.
    internal override double MeasureText(TextStyle style, string text) => text.Length * style.Size * 0.55;
    internal override (float Ascent, float Descent) FontMetrics(TextStyle style) => (style.Size * 1.05f, style.Size * 0.3f);

    internal override void UploadImage(int hostId, int imageId, int width, int height, Span<byte> rgbaPixels)
    {
    }

    internal override void ReleaseImage(int hostId, int imageId)
    {
    }

    internal override void Draw(int hostId, Span<double> ops, string[] strings, bool full, double dirtyX, double dirtyY,
        double dirtyWidth, double dirtyHeight, double[]? clearColor) => FramesDrawn++;

    /// <summary>Moves the clock on, blinking the caret if it is due. Frames are the caller's to run.</summary>
    internal void Elapse(double milliseconds)
    {
        Milliseconds += milliseconds;
        while (caretInterval > 0 && Milliseconds >= caretDue)
        {
            caretDue += caretInterval;
            Emit(BrowserEvents.CaretTick, null);
        }
    }

    internal void RunFrame()
    {
        FrameRequested = false;
        onFrame?.Invoke(Milliseconds);
        SendLostCaptures();
    }

    internal void Resize(float width, float height, float pixelRatio, float keyboardInset)
    {
        (Width, Height, PixelRatio, KeyboardInset) = (width, height, pixelRatio, keyboardInset);
        SendResize();
    }

    internal void SetColorScheme(UiColorScheme scheme) => Emit(BrowserEvents.Appearance, null,
        scheme switch { UiColorScheme.Light => 1, UiColorScheme.Dark => 2, _ => 0 });

    internal void GainFocus()
    {
        if (!Focused)
        {
            Focused = true;
            Emit(BrowserEvents.Focus, null, 1);
        }
    }

    internal void LoseFocus()
    {
        if (Focused)
        {
            Focused = false;
            Emit(BrowserEvents.Focus, null, 0);
        }
    }

    internal void PointerDown(float x, float y, UiPointerKind kind, int id, UiPointerButton button,
        HeadlessModifiers modifiers)
    {
        inside.Add(id);
        if (kind == UiPointerKind.Touch)
        {
            // Browsers capture a finger to the element it lands on until it lifts.
            captured.Add(id);
            if (!multiTouch)
            {
                if (pinchDistance is not null || touches.Count >= 2)
                {
                    return;
                }

                touches[id] = (x, y);
                if (touches.Count == 2)
                {
                    Pointer(Cancel, -1, -1, 0, kind, id, modifiers);
                    (float midX, float midY, double distance) = PinchState();
                    pinchDistance = distance;
                    Emit(BrowserEvents.Pinch, null, 0, midX, midY, 1, (int)modifiers);
                    return;
                }
            }
        }

        GainFocus();
        Pointer(Down, x, y, DomButton(button), kind, id, modifiers);
    }

    internal void PointerMove(float x, float y, UiPointerKind kind, int id, HeadlessModifiers modifiers)
    {
        if (touches.ContainsKey(id))
        {
            touches[id] = (x, y);
            if (pinchDistance is { } before)
            {
                if (touches.Count == 2)
                {
                    (float midX, float midY, double distance) = PinchState();
                    pinchDistance = distance;
                    Emit(BrowserEvents.Pinch, null, 1, midX, midY, distance / before, (int)modifiers);
                }

                return;
            }
        }

        if (!captured.Contains(id) && !(x >= 0 && y >= 0 && x < Width && y < Height))
        {
            if (inside.Remove(id))
            {
                Pointer(Leave, -1, -1, -1, kind, id, modifiers);
            }

            return;
        }

        inside.Add(id);
        Pointer(Move, x, y, -1, kind, id, modifiers);
    }

    internal void PointerUp(float x, float y, UiPointerKind kind, int id, UiPointerButton button,
        HeadlessModifiers modifiers)
    {
        if (!EndTouch(kind, id))
        {
            Pointer(Up, x, y, DomButton(button), kind, id, modifiers);
        }

        // The browser ends capture after the release; a finger then leaves the canvas, a mouse stays where it is.
        if (captured.Remove(id))
        {
            Emit(BrowserEvents.LostPointerCapture, null, id);
        }

        if (kind == UiPointerKind.Touch)
        {
            inside.Remove(id);
            if (!multiTouch)
            {
                Pointer(Leave, -1, -1, -1, kind, id, modifiers);
            }
        }
    }

    internal void PointerCancel(UiPointerKind kind, int id)
    {
        if (!EndTouch(kind, id))
        {
            Pointer(Cancel, -1, -1, 0, kind, id, HeadlessModifiers.None);
        }

        if (captured.Remove(id))
        {
            Emit(BrowserEvents.LostPointerCapture, null, id);
        }

        inside.Remove(id);
    }

    /// <summary>A wheel turn in ScratchGround's units (120 a notch, positive up or right), sent as the pixels a browser
    /// reports for it.</summary>
    internal void Wheel(float x, float y, int vertical, int horizontal, HeadlessModifiers modifiers) =>
        Emit(BrowserEvents.Wheel, null, x, y, horizontal / 1.2, -vertical / 1.2, 0, (int)modifiers);

    internal void Key(UiKey key, bool down, bool repeat, HeadlessModifiers modifiers) =>
        Emit(BrowserEvents.Key, BrowserKeys.ToCode(key), down ? 1 : 0, repeat ? 1 : 0, (int)modifiers);

    internal void Text(string text) => Emit(BrowserEvents.Text, text);

    private bool EndTouch(UiPointerKind kind, int id)
    {
        bool pinched = pinchDistance is not null && kind == UiPointerKind.Touch;
        touches.Remove(id);
        if (touches.Count == 0)
        {
            pinchDistance = null;
        }

        return pinched;
    }

    private (float X, float Y, double Distance) PinchState()
    {
        (float X, float Y)[] points = [.. touches.Values];
        (float X, float Y) a = points[0], b = points[1];
        return ((a.X + b.X) / 2, (a.Y + b.Y) / 2, Math.Max(1, Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y))));
    }

    private void Pointer(int action, float x, float y, int button, UiPointerKind kind, int id,
        HeadlessModifiers modifiers) => Emit(BrowserEvents.Pointer, null, action, x, y, button, (int)kind, id, (int)modifiers);

    private static int DomButton(UiPointerButton button) =>
        button switch { UiPointerButton.Middle => 1, UiPointerButton.Secondary => 2, _ => 0 };

    private void SendResize() => Emit(BrowserEvents.Resize, null, Width, Height, PixelRatio, KeyboardInset);

    private void Emit(int kind, string? text, params ReadOnlySpan<double> numbers)
    {
        if (onEvent is not { } send)
        {
            return;
        }

        Array.Clear(eventArguments);
        numbers.CopyTo(eventArguments);
        emitting++;
        try
        {
            send(kind, text);
        }
        finally
        {
            emitting--;
        }

        SendLostCaptures();
    }

    private void SendLostCaptures()
    {
        while (emitting == 0 && lostCaptures.TryDequeue(out int id))
        {
            Emit(BrowserEvents.LostPointerCapture, null, id);
        }
    }
}
