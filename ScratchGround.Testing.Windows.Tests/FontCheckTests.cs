using System.Runtime.CompilerServices;

namespace ScratchGround.Testing.Windows.Tests;

public sealed class FontCheckTests
{
    [Fact]
    public async Task Draw()
    {
        await using WindowsApp app = await WindowsApp.StartAsync(() => new FontWindow(Here()));
        await app.SettleAsync();
        await Task.Delay(500);
        await File.WriteAllBytesAsync(Path.Combine(Path.GetDirectoryName(Here())!, "fonts-check.png"), await app.PictureAsync());
    }

    private static string Here([CallerFilePath] string file = "") => file;
}

internal sealed class FontWindow(string here) : WindowsUiWindow(
    new WindowsUiHostOptions("Fonts", new ScreenPixelRect(20, 20, 720, 420))
    {
        Fonts = [.. new[] { "Medium", "SemiBold", "Bold" }.Select(w =>
            (ReadOnlyMemory<byte>)File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(here)!, "Fonts", $"Fredoka-{w}.ttf")))]
    })
{
    protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout)
    {
        using (ui.OpenElement("root", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column)
                   { Width = ElementSize.Grow, Height = ElementSize.Grow, Padding = 20, Gap = 10 },
                   Background = new ElementBackground(new DrawColor(.2f, .28f, .7f))
               }))
        {
            Row(ui, "a", "Fredoka 500: Slay the Marsh Warden 0/3", new("Fredoka", 24, 500));
            Row(ui, "b", "Fredoka 600: Slay the Marsh Warden 0/3", new("Fredoka", 24, 600));
            Row(ui, "c", "Fredoka 700: Slay the Marsh Warden 0/3", new("Fredoka", 24, 700));
            Row(ui, "d", "Fredoka 500 at 13: Fill the front pair first, then the rear pair.", new("Fredoka", 13, 500));
            Row(ui, "e", "Characters it lacks: \u25B8 \u6F22\u5B57 \u2694 \U0001F600", new("Fredoka", 24, 600));
            Row(ui, "f", "Segoe UI, from the system", new("Segoe UI", 24));
            Row(ui, "g", "A family nobody has", new("Fredoka Missing", 24));
            Row(ui, "h", "Wrapped: the news from the guild runs over more than one row, so this one has to break where the words in Fredoka end.",
                new("Fredoka", 18, 500), true);
        }
    }

    private static void Row(UiBuilder ui, string id, string text, TextStyle style, bool wrap = false)
    {
        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout() { Width = wrap ? ElementSize.Grow : ElementSize.Fit },
                   Text = new ElementText(text, style, new DrawColor(1, 1, 1), Wrap: wrap)
               }))
        {
        }
    }
}
