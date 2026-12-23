using System.Text;
using Scratch.Library.Models;
using ScratchGround;

namespace Scratch.Library;

// Pointer feedback, scrolling, the window drag, notices, the loader and the two dialogs.
public sealed partial class LibraryScene
{
    private const double PressFlashSeconds = 0.12;
    private const double NoticeSeconds = 4.0;
    private const double ErrorNoticeSeconds = 8.0;
    private const double NoticeFadeSeconds = 0.3;
    private const int MaxNotices = 3;
    private const string NoticeDismissAction = "notice-dismiss:";

    // The three areas that scroll. Their ids are the same in both layouts, so offsets carry over a rotation.
    private readonly ScrollArea content = new(ElementAddress.Root("root").Child("body").Child("content"));
    private readonly ScrollArea sidebar = new(ElementAddress.Root("root").Child("body").Child("sidebar").Child("groups"));
    private readonly ScrollArea chips = new(ElementAddress.Root("root").Child("body").Child("chips"), ScrollAxis.Horizontal);

    private readonly List<Notice> notices = [];
    private readonly StringBuilder field = new();
    private readonly FramePresentation paint = new();
    private int nextNoticeId;
    private string? busyMessage;
    private bool touchSizes;
    private bool caretOn = true;

    private string? hoveredPath;
    private string? pressedPath;
    private string? flashPath;
    private double flashUntil;

    private bool draggingWindow;
    private float lastDragX;
    private float lastDragY;

    private DialogKind dialog;
    private string? dialogBookKey;

    private enum DialogKind
    {
        None,
        Group,
        Passphrase,
        Remove
    }

    private sealed class Notice(int id, string text, bool isError)
    {
        public int Id { get; } = id;
        public string Text { get; } = text;
        public bool IsError { get; } = isError;
        public double ShownAt { get; set; } = double.NaN;
        public double Lifetime => IsError ? ErrorNoticeSeconds : NoticeSeconds;
    }

    /// <summary>True while blocking work runs: the loader is up and the rest of the scene waits.</summary>
    internal bool IsBusy => busyMessage is not null;

    /// <summary>The notices showing now, oldest first, for tests.</summary>
    internal IReadOnlyList<string> NoticeTexts => notices.Select(notice => notice.Text).ToArray();

    private bool IsFlinging => content.IsFlinging || sidebar.IsFlinging || chips.IsFlinging;

    private void ShowBusy(string message)
    {
        busyMessage = message;
        hoveredPath = null;
        pressedPath = null;
    }

    private void EndBusy() => busyMessage = null;

    /// <summary>Shows a notice at the top right that goes by itself; an error stays longer.</summary>
    internal void Notify(string message, bool isError = false)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        notices.RemoveAll(notice => notice.Text == message);
        notices.Add(new Notice(nextNoticeId++, message, isError));
        while (notices.Count > MaxNotices)
        {
            notices.RemoveAt(0);
        }

        platform.Invalidate();
    }

    private void AdvanceNotices()
    {
        for (int i = notices.Count - 1; i >= 0; i--)
        {
            Notice notice = notices[i];
            if (double.IsNaN(notice.ShownAt))
            {
                notice.ShownAt = now;
            }
            else if (now - notice.ShownAt >= notice.Lifetime)
            {
                notices.RemoveAt(i);
            }
        }
    }

    private float NoticeAlpha(Notice notice)
    {
        if (double.IsNaN(notice.ShownAt))
        {
            return 1f;
        }

        double age = now - notice.ShownAt;
        double left = notice.Lifetime - age;
        return (float)Math.Clamp(Math.Min(Math.Min(age, left) / NoticeFadeSeconds, 1.0), 0.0, 1.0);
    }

    private bool HandleNoticeAction(string action)
    {
        if (!action.StartsWith(NoticeDismissAction, StringComparison.Ordinal))
        {
            return false;
        }

        if (int.TryParse(action[NoticeDismissAction.Length..], out int id))
        {
            notices.RemoveAll(notice => notice.Id == id);
        }

        return true;
    }

    // Hover and press feedback for anything you can press, drawn as a light layer over it after layout.
    private bool TrackPointer(UiInputEvent input)
    {
        string? before = hoveredPath + "|" + pressedPath + "|" + flashPath;
        if (input.PointerKind != UiPointerKind.Mouse && input.Kind == UiInputKind.PointerMoved)
        {
            hoveredPath = null;
        }

        switch (input.Kind)
        {
            case UiInputKind.PointerMoved:
                if (input.PointerKind == UiPointerKind.Mouse)
                {
                    hoveredPath = input.PresentedFrame?.HitTest(input.X, input.Y)?.Path;
                }

                break;
            case UiInputKind.PointerLeft:
                hoveredPath = null;
                break;
            case UiInputKind.PointerDown:
                pressedPath = input.PresentedFrame?.HitTest(input.X, input.Y)?.Path;
                break;
            case UiInputKind.PointerUp:
                if (pressedPath is not null)
                {
                    flashPath = pressedPath;
                    flashUntil = now + PressFlashSeconds;
                }

                pressedPath = null;
                break;
            case UiInputKind.PointerCaptureLost:
            case UiInputKind.FocusLost:
                pressedPath = null;
                hoveredPath = null;
                draggingWindow = false;
                break;
        }

        return before != hoveredPath + "|" + pressedPath + "|" + flashPath;
    }

    private bool HandleScrolling(UiInputEvent input)
    {
        if (chips.HandleTouch(input) || sidebar.HandleTouch(input) || content.HandleTouch(input))
        {
            return true;
        }

        if (input.Kind != UiInputKind.PointerWheel || input.PresentedFrame is not { } frame)
        {
            return false;
        }

        foreach (ScrollArea area in new[] { chips, sidebar, content })
        {
            if (frame.FindElement(area.Viewport)?.Bounds is { } box && input.X >= box.X && input.X < box.Right &&
                input.Y >= box.Y && input.Y < box.Bottom && area.Wheel(input))
            {
                return true;
            }
        }

        return false;
    }

    private void AdvanceScrolling(double time)
    {
        content.Advance(time);
        sidebar.Advance(time);
        chips.Advance(time);
    }

    private bool HandleWindowDrag(UiInputEvent input)
    {
        if (!platform.HasWindowControls)
        {
            return false;
        }

        switch (input.Kind)
        {
            case UiInputKind.PointerDown when input.Button == UiPointerButton.Primary &&
                                              input.PresentedFrame?.HitTest(input.X, input.Y)?.Id == "drag-region":
                draggingWindow = true;
                lastDragX = input.X;
                lastDragY = input.Y;
                return false;
            case UiInputKind.PointerMoved when draggingWindow:
                float deltaX = input.X - lastDragX;
                float deltaY = input.Y - lastDragY;
                if (platform.MoveWindowBy(deltaX, deltaY))
                {
                    // The window moved under the pointer, so the pointer's client position moved back by as much.
                    lastDragX = input.X - deltaX;
                    lastDragY = input.Y - deltaY;
                }

                return false;
            case UiInputKind.PointerUp when draggingWindow:
                draggingWindow = false;
                return false;
            default:
                return false;
        }
    }

    /// <summary>Paints the hover and press layers and the icons, and keeps the scroll areas in range.</summary>
    public ElementFrame PresentFrame(ElementFrame arranged)
    {
        bool moved = content.Measure(arranged) | sidebar.Measure(arranged) | chips.Measure(arranged);
        if (moved)
        {
            platform.Invalidate();
        }

        paint.Begin(arranged);
        string? layerPath = pressedPath ?? flashPath ?? hoveredPath;
        foreach (ArrangedElement element in arranged.Elements)
        {
            // Painted commands aren't cut by the scroll areas' clips, so anything not wholly inside them is skipped.
            if (!InsideClips(arranged, element))
            {
                continue;
            }

            if (element.Path == layerPath && element.Options.Interaction is { } interaction)
            {
                bool pressing = pressedPath is not null || flashPath is not null;
                paint.DrawAfterElement(element.Path, new RoundedRectangleCommand(element.Bounds, interaction.Radius,
                    pressing ? LibraryTheme.PressLayer : LibraryTheme.HoverLayer));
            }

            IReadOnlyList<IElementPaintAspect> aspects = element.Options.PaintAspects;
            // Drawn after the element that holds the slot, since an empty slot has no commands of its own to follow.
            int slash = element.Path.LastIndexOf('/');
            string anchor = slash > 0 ? element.Path[..slash] : element.Path;
            for (int i = 0; i < aspects.Count; i++)
            {
                switch (aspects[i])
                {
                    case LibraryIconAspect icon:
                        foreach (DrawCommand command in LibraryIcons.Draw(icon.Icon, element.Bounds, icon.Color))
                        {
                            paint.DrawAfterElement(anchor, command);
                        }

                        break;
                    case SpinnerAspect:
                        foreach (DrawCommand command in DrawSpinner(element.Bounds))
                        {
                            paint.DrawAfterElement(anchor, command);
                        }

                        break;
                }
            }
        }

        return paint.Build();
    }

    private static bool InsideClips(ElementFrame frame, ArrangedElement element)
    {
        foreach (string path in element.ClipAncestors)
        {
            if (frame.FindElement(path)?.Bounds is not { } clip)
            {
                continue;
            }

            DrawRect box = element.Bounds;
            if (box.X < clip.X - 0.5f || box.Y < clip.Y - 0.5f || box.Right > clip.Right + 0.5f ||
                box.Bottom > clip.Bottom + 0.5f)
            {
                return false;
            }
        }

        return true;
    }

    private sealed record SpinnerAspect : IElementPaintAspect;

    private static readonly SpinnerAspect Spinner = new();

    private IEnumerable<DrawCommand> DrawSpinner(DrawRect slot)
    {
        const float stroke = 3f;
        float radius = MathF.Min(slot.Width, slot.Height) / 2f - stroke;
        float cx = slot.X + slot.Width / 2f;
        float cy = slot.Y + slot.Height / 2f;
        yield return new EllipseCommand(new DrawRect(cx - radius, cy - radius, radius * 2f, radius * 2f),
            Stroke: LibraryTheme.PanelBorder, StrokeWidth: stroke);
        double turns = now / 0.9;
        float start = (float)((turns - Math.Floor(turns)) * Math.Tau);
        float end = start + MathF.PI / 2f;
        yield return new PathCommand(
        [
            new PathFigure(new DrawPoint(cx + radius * MathF.Cos(start), cy + radius * MathF.Sin(start)),
                [new ArcToSegment(cx + radius * MathF.Cos(end), cy + radius * MathF.Sin(end), radius, radius)],
                IsClosed: false)
        ], Stroke: LibraryTheme.AccentBorder, StrokeWidth: stroke);
    }

    // ---- Dialogs: a group name, or (where exporting is offered) a passphrase. ----

    private void OpenDialog(DialogKind kind, string key)
    {
        Book? book = books.FirstOrDefault(item => item.Key == key);
        if (book is null)
        {
            return;
        }

        selectedKey = key;
        dialog = kind;
        dialogBookKey = key;
        ClearField();
        if (kind == DialogKind.Group && book.ManualGroup is { } current)
        {
            field.Append(current);
        }

        hoveredPath = null;
        pressedPath = null;
    }

    private void CloseDialog()
    {
        dialog = DialogKind.None;
        dialogBookKey = null;
        ClearField();
    }

    private void ClearField()
    {
        // The passphrase is overwritten before it's dropped.
        for (int i = 0; i < field.Length; i++)
        {
            field[i] = '\0';
        }

        field.Clear();
    }

    private bool HandleDialogAction(string action)
    {
        if (dialog == DialogKind.None)
        {
            return false;
        }

        switch (action)
        {
            case "dialog-cancel":
                CloseDialog();
                return true;
            case "dialog-save":
                SubmitDialog();
                return true;
            case "dialog-remove-group":
                string? key = dialogBookKey;
                CloseDialog();
                SaveManualGroup(key, null);
                return true;
            default:
                if (action.StartsWith("dialog-pick:", StringComparison.Ordinal))
                {
                    ClearField();
                    field.Append(action["dialog-pick:".Length..]);
                    return true;
                }

                // Anything else under the dialog waits until it closes.
                return true;
        }
    }

    private void SubmitDialog()
    {
        string? key = dialogBookKey;
        if (dialog == DialogKind.Group)
        {
            string name = field.ToString().Trim();
            if (name.Length == 0)
            {
                Notify("Type a group name, or use Remove from group.", isError: true);
                return;
            }

            CloseDialog();
            SaveManualGroup(key, name);
        }
        else if (dialog == DialogKind.Remove)
        {
            CloseDialog();
            RemoveBook(key);
        }
        else if (dialog == DialogKind.Passphrase && key is not null)
        {
            string secret = field.ToString();
            CloseDialog();
            DecryptBook(key, secret);
        }
    }

    private bool HandleDialogInput(UiInputEvent input)
    {
        if (dialog == DialogKind.Remove)
        {
            // A confirmation has no field: Enter confirms, Escape cancels, and typing does nothing.
            switch (input.Kind)
            {
                case UiInputKind.KeyDown when input.Key == UiKey.Escape:
                    CloseDialog();
                    return true;
                case UiInputKind.KeyDown when input.Key == UiKey.Enter:
                    SubmitDialog();
                    return true;
                default:
                    return false;
            }
        }

        int limit = dialog == DialogKind.Passphrase ? 1024 : 64;
        if (input.Kind is UiInputKind.Text or UiInputKind.KeyDown)
        {
            caretOn = true;
        }

        switch (input.Kind)
        {
            case UiInputKind.Text when input.Text is { } text:
                foreach (char character in text.Where(character => !char.IsControl(character)))
                {
                    if (field.Length < limit)
                    {
                        field.Append(character);
                    }
                }

                return true;
            case UiInputKind.KeyDown:
                switch (input.Key)
                {
                    case UiKey.Backspace:
                        if (field.Length > 0)
                        {
                            field.Length--;
                        }

                        return true;
                    case UiKey.Escape:
                        CloseDialog();
                        return true;
                    case UiKey.Enter:
                        SubmitDialog();
                        return true;
                    case UiKey.V when input.Control || input.Meta:
                        if (platform.Clipboard?.ReadText() is { } pasted)
                        {
                            foreach (char character in pasted.Where(character => !char.IsControl(character))
                                         .Take(limit - field.Length))
                            {
                                field.Append(character);
                            }
                        }

                        return true;
                }

                return false;
            case UiInputKind.CaretBlink:
                caretOn = !caretOn;
                return true;
            default:
                return false;
        }
    }
}
