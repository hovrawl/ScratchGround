using ScratchGround;
using ScratchGround.Browser.Engine;

namespace ScratchGround.Browser.Viewport;

public readonly record struct ViewportPoint(double CssX, double CssY);

public sealed class BrowserViewportController
{
    public const double WheelPixelsPerNotch = 100.0;

    private int lastCssWidth;
    private int lastCssHeight;
    private double lastDeviceScale;
    private DrawRect viewportBounds;

    public DrawRect ViewportBounds => viewportBounds;

    public int LastCssWidth => lastCssWidth;

    public int LastCssHeight => lastCssHeight;

    public double LastDeviceScale => lastDeviceScale;

    public void UpdateViewportBounds(DrawRect bounds, uint dpi, TabWorker? activeWorker)
    {
        viewportBounds = bounds;
        SyncViewportGeometry(dpi, activeWorker);
    }

    public void SyncViewportGeometry(uint dpi, TabWorker? activeWorker)
    {
        if (activeWorker is null || viewportBounds.Width <= 0 || viewportBounds.Height <= 0)
        {
            return;
        }

        double scale = DpiToScale(dpi);
        int cssWidth = Math.Max(1, (int)Math.Round(viewportBounds.Width));
        int cssHeight = Math.Max(1, (int)Math.Round(viewportBounds.Height));

        if (Math.Abs(scale - lastDeviceScale) > 0.001)
        {
            lastDeviceScale = scale;
            activeWorker.SetDeviceScale(scale);
        }

        if (cssWidth != lastCssWidth || cssHeight != lastCssHeight)
        {
            lastCssWidth = cssWidth;
            lastCssHeight = cssHeight;
            activeWorker.Resize(cssWidth, cssHeight);
        }
    }

    public void ResetGeometryTracking()
    {
        lastCssWidth = 0;
        lastCssHeight = 0;
        lastDeviceScale = 0;
    }

    public static double DpiToScale(uint dpi) => dpi > 0 ? dpi / 96.0 : 1.0;

    public bool TryMapClientPixelsToViewportCss(int clientX, int clientY, uint dpi, out ViewportPoint point)
    {
        double scale = DpiToScale(dpi);
        double dipX = clientX / scale;
        double dipY = clientY / scale;

        if (viewportBounds.Width <= 0 || viewportBounds.Height <= 0 ||
            dipX < viewportBounds.X || dipX > viewportBounds.Right ||
            dipY < viewportBounds.Y || dipY > viewportBounds.Bottom)
        {
            point = default;
            return false;
        }

        point = new ViewportPoint(dipX - viewportBounds.X, dipY - viewportBounds.Y);
        return true;
    }

    public bool ForwardInput(WindowsUiInputEvent input, TabWorker? activeWorker, bool inputSuppressed)
    {
        if (inputSuppressed || activeWorker is null)
        {
            return false;
        }

        switch (input.Kind)
        {
            case WindowsUiInputKind.PointerMoved:
                if (!TryMapClientPixelsToViewportCss(input.ClientX, input.ClientY, input.Dpi, out ViewportPoint movePoint))
                {
                    return false;
                }

                activeWorker.MovePointer(movePoint.CssX, movePoint.CssY);
                return false;

            case WindowsUiInputKind.PointerDown:
                if (!TryMapClientPixelsToViewportCss(input.ClientX, input.ClientY, input.Dpi, out ViewportPoint downPoint))
                {
                    return false;
                }

                activeWorker.MouseDown(
                    downPoint.CssX,
                    downPoint.CssY,
                    MapPointerButton(input.Button),
                    input.Shift,
                    input.Control,
                    input.Alt);
                return true;

            case WindowsUiInputKind.PointerUp:
                if (!TryMapClientPixelsToViewportCss(input.ClientX, input.ClientY, input.Dpi, out ViewportPoint upPoint))
                {
                    return false;
                }

                activeWorker.MouseUp(
                    upPoint.CssX,
                    upPoint.CssY,
                    MapPointerButton(input.Button),
                    input.Shift,
                    input.Control,
                    input.Alt);
                return true;

            case WindowsUiInputKind.PointerWheel:
                if (!TryMapClientPixelsToViewportCss(input.ClientX, input.ClientY, input.Dpi, out ViewportPoint wheelPoint))
                {
                    return false;
                }

                double notches = input.WheelDelta / 120.0;
                double deltaX = input.HorizontalWheel ? notches * WheelPixelsPerNotch : 0;
                double deltaY = input.HorizontalWheel ? 0 : -notches * WheelPixelsPerNotch;
                activeWorker.Scroll(wheelPoint.CssX, wheelPoint.CssY, deltaX, deltaY);
                return true;

            case WindowsUiInputKind.Character:
                if (!char.IsControl(input.Character))
                {
                    activeWorker.TypeText(input.Character.ToString());
                    return true;
                }

                return false;

            case WindowsUiInputKind.KeyDown:
                if (input.Key is { } key && TryMapDomKey(key, input.Control || input.Alt, out string domKey))
                {
                    activeWorker.PressKey(domKey, input.Shift, input.Control, input.Alt);
                    return true;
                }

                return false;

            default:
                return false;
        }
    }

    public static bool TryMapDomKey(WindowsUiKey key, out string domKey) =>
        TryMapDomKey(key, hasCommandModifier: false, out domKey);

    public static bool TryMapDomKey(WindowsUiKey key, bool hasCommandModifier, out string domKey)
    {
        domKey = key switch
        {
            WindowsUiKey.Enter => "Enter",
            WindowsUiKey.Tab => "Tab",
            WindowsUiKey.Backspace => "Backspace",
            WindowsUiKey.Delete => "Delete",
            WindowsUiKey.Escape => "Escape",
            WindowsUiKey.Left => "ArrowLeft",
            WindowsUiKey.Right => "ArrowRight",
            WindowsUiKey.Up => "ArrowUp",
            WindowsUiKey.Down => "ArrowDown",
            WindowsUiKey.Home => "Home",
            WindowsUiKey.End => "End",
            WindowsUiKey.PageUp => "PageUp",
            WindowsUiKey.PageDown => "PageDown",
            WindowsUiKey.Space => " ",
            WindowsUiKey.A when hasCommandModifier => "a",
            WindowsUiKey.B when hasCommandModifier => "b",
            WindowsUiKey.C when hasCommandModifier => "c",
            WindowsUiKey.F when hasCommandModifier => "f",
            WindowsUiKey.G when hasCommandModifier => "g",
            WindowsUiKey.K when hasCommandModifier => "k",
            WindowsUiKey.L when hasCommandModifier => "l",
            WindowsUiKey.O when hasCommandModifier => "o",
            WindowsUiKey.P when hasCommandModifier => "p",
            WindowsUiKey.R when hasCommandModifier => "r",
            WindowsUiKey.T when hasCommandModifier => "t",
            WindowsUiKey.V when hasCommandModifier => "v",
            WindowsUiKey.W when hasCommandModifier => "w",
            WindowsUiKey.X when hasCommandModifier => "x",
            WindowsUiKey.Y when hasCommandModifier => "y",
            WindowsUiKey.Z when hasCommandModifier => "z",
            _ => string.Empty
        };

        return domKey.Length > 0;
    }

    private static int MapPointerButton(WindowsUiPointerButton button) => button switch
    {
        WindowsUiPointerButton.Secondary => 2,
        _ => 0
    };
}
