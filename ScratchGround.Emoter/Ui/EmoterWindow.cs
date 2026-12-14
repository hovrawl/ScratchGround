using ScratchGround.Emoter.Data;
using ScratchGround.Emoter.Storage;
using ScratchGround.Emoter.Windows;

namespace ScratchGround.Emoter.Ui;

internal sealed class EmoterWindow : WindowsUiWindow
{
    private readonly RecentEmojiStore recentStore;
    private readonly WindowsTextClipboard clipboard;
    private readonly EmoterScene scene;
    private readonly EmoterVisibility visibility = new();
    private EmojiShortcutHook? shortcutHook;
    private EmoterTrayIcon? trayIcon;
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

    protected override bool IsTextEditorFocused() => visibility.TargetVisible && scene.HasFocusedTextEditor;

    protected override bool HasActiveAnimations() => visibility.TargetVisible && scene.HasActiveAnimations;

    protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds) =>
        scene.AdvanceAnimations(deltaSeconds);

    protected override ElementFrame PresentFrame(ElementFrame arrangedFrame) =>
        scene.PresentFrame(arrangedFrame);

    protected override WindowsUiSurfacePresentation PresentSurface() =>
        visibility.CurrentPresentation;

    protected override WindowsUiSurfaceAnimation? RequestSurfaceAnimation(double nowSeconds) =>
        visibility.TakePendingAnimation(nowSeconds);

    protected override void CompleteSurfaceAnimation(double nowSeconds)
    {
        visibility.CompleteAnimation(nowSeconds);
        if (visibility.TargetVisible)
        {
            suppressFocusLoss = true;
            try
            {
                Host.Activate();
            }
            finally
            {
                suppressFocusLoss = false;
            }
        }
    }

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
            if (visibility.TargetVisible && !visibility.IsAnimating && !suppressFocusLoss)
            {
                Dismiss();
                return true;
            }

            return false;
        }

        if (!visibility.TargetVisible)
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
        if (visibility.TargetVisible)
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
            visibility.RequestSummon();
            Host.SetBounds(bounds, dpi);
            Host.Activate();
        }
        finally
        {
            suppressFocusLoss = false;
        }
    }

    private void Dismiss()
    {
        if (!visibility.IsVisible)
        {
            return;
        }

        visibility.DismissImmediate();
        scene.OnDismissed();
        Host.Invalidate();
    }

    private void Quit()
    {
        visibility.DismissImmediate();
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
            visibility.DismissImmediate();
            scene.OnDismissed();
            Host.Invalidate();

            EmojiInsertOutcome outcome = EmojiInjector.TryInsert(target, glyph, clipboard);
            if (outcome == EmojiInsertOutcome.CopiedFallback)
            {
                scene.SetStatusNotice("Copied to clipboard (press Ctrl+V)");
                visibility.RequestSummon();
                Host.Invalidate();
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
            presentationPaddingDips: 32,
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
