using ScratchGround.Emoter.Data;
using ScratchGround.Emoter.Storage;
using ScratchGround.Emoter.Windows;

namespace ScratchGround.Emoter.Ui;

internal sealed class EmoterWindow : WindowsUiWindow
{
    private readonly RecentEmojiStore recentStore;
    private readonly WindowsTextClipboard clipboard;
    private readonly EmoterScene scene;
    private EmojiShortcutHook? shortcutHook;
    private EmoterTrayIcon? trayIcon;
    private bool isVisible;
    private bool suppressFocusLoss;
    private nint capturedTargetWindow;

    internal EmoterWindow() : base(CreateInitialHostOptions())
    {
        recentStore = new RecentEmojiStore();
        recentStore.Load();
        clipboard = new WindowsTextClipboard();
        scene = new EmoterScene(EmojiCatalog.Default, recentStore, clipboard);
    }

    protected override bool HasSurfacePresentation => true;

    protected override void OnStarted()
    {
        shortcutHook = new EmojiShortcutHook(OnShortcutTriggered);
        trayIcon = new EmoterTrayIcon(
            "ScratchGround Emoter (Win+.)",
            onOpen: Summon,
            onQuit: Quit);
    }

    protected override IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout) =>
        scene.Describe((ITextEditorLayout)layout);

    protected override bool IsTextEditorFocused() => isVisible && scene.HasFocusedTextEditor;

    private static readonly WindowsUiSurfacePresentation HiddenPresentation =
        new(0, 0, 1, 1, 0, isVisible: false, acceptsInput: false);

    protected override WindowsUiSurfacePresentation PresentSurface() =>
        isVisible ? WindowsUiSurfacePresentation.VisibleRest : HiddenPresentation;

    protected override void OnActivate(ArrangedElement element)
    {
        if (scene.ActivateAction(element.Options.Interaction?.Action))
        {
            ProcessPendingCommand();
        }
    }

    protected override bool OnInput(WindowsUiInputEvent input)
    {
        if (input.Kind == WindowsUiInputKind.FocusLost)
        {
            if (isVisible && !suppressFocusLoss)
            {
                Dismiss();
                return true;
            }

            return false;
        }

        if (!isVisible)
        {
            return false;
        }

        bool changed = scene.HandleInput(input);
        if (ProcessPendingCommand())
        {
            changed = true;
        }

        return changed;
    }

    protected override void DisposeApplicationResources()
    {
        shortcutHook?.Dispose();
        shortcutHook = null;

        trayIcon?.Dispose();
        trayIcon = null;
    }

    private void OnShortcutTriggered()
    {
        if (isVisible)
        {
            Dismiss();
        }
        else
        {
            Summon();
        }
    }

    private void Summon()
    {
        capturedTargetWindow = EmojiInjector.CaptureForegroundWindow();

        (ScreenPixelRect bounds, uint dpi) = ComputeCursorPlacement();
        scene.ResetForSummon();

        suppressFocusLoss = true;
        try
        {
            isVisible = true;
            Host.SetBounds(bounds, dpi);
            Host.Invalidate();
            Host.Activate();
        }
        finally
        {
            suppressFocusLoss = false;
        }
    }

    private void Dismiss()
    {
        if (!isVisible)
        {
            return;
        }

        isVisible = false;
        scene.OnDismissed();
        Host.Invalidate();
    }

    private void Quit()
    {
        isVisible = false;
        Host.Close();
    }

    private bool ProcessPendingCommand()
    {
        EmoterCommand command = scene.TakePendingCommand();
        switch (command.Kind)
        {
            case EmoterCommandKind.Dismiss:
                Dismiss();
                return true;

            case EmoterCommandKind.Copy when !string.IsNullOrEmpty(command.Glyph):
                recentStore.Record(command.Glyph);
                clipboard.TryWriteText(command.Glyph);
                Dismiss();
                return true;

            case EmoterCommandKind.Insert when !string.IsNullOrEmpty(command.Glyph):
                InsertEmoji(command.Glyph);
                return true;

            default:
                return false;
        }
    }

    private void InsertEmoji(string glyph)
    {
        recentStore.Record(glyph);

        nint target = capturedTargetWindow;
        capturedTargetWindow = 0;

        suppressFocusLoss = true;
        try
        {
            isVisible = false;
            scene.OnDismissed();
            Host.Invalidate();

            EmojiInsertOutcome outcome = EmojiInjector.TryInsert(target, glyph, clipboard);
            if (outcome == EmojiInsertOutcome.CopiedFallback)
            {
                scene.SetStatusNotice("Copied to clipboard (press Ctrl+V)");
                isVisible = true;
                Host.Invalidate();
                Host.Activate();
            }
        }
        finally
        {
            suppressFocusLoss = false;
        }
    }

    private static WindowsUiHostOptions CreateInitialHostOptions()
    {
        (ScreenPixelRect bounds, _) = ComputeCursorPlacement();
        return new WindowsUiHostOptions(
            title: "ScratchGround Emoter",
            bounds: bounds,
            topmost: true,
            presentationPaddingDips: 0,
            showInTaskbar: false);
    }

    private static (ScreenPixelRect Bounds, uint Dpi) ComputeCursorPlacement()
    {
        if (CursorPlacement.TryGetCursorPosition(out PixelPoint cursor))
        {
            WindowsMonitorInfo monitor = WindowsUiHost.MonitorAt(cursor.X, cursor.Y);
            PixelSize size = WindowsUiGeometry.ToPixels(EmoterScene.WindowWidth, EmoterScene.WindowHeight, monitor.Dpi);
            return (CursorPlacement.AnchorNearCursor(cursor, monitor.WorkArea, size), monitor.Dpi);
        }

        WindowsMonitorInfo fallbackMonitor = WindowsUiHost.CursorMonitor;
        PixelSize fallbackSize = WindowsUiGeometry.ToPixels(EmoterScene.WindowWidth, EmoterScene.WindowHeight, fallbackMonitor.Dpi);
        return (WindowsUiGeometry.CenteredWithin(fallbackMonitor.WorkArea, fallbackSize), fallbackMonitor.Dpi);
    }
}
