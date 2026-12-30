using System.Net;
using System.Text;
using ScratchGround.Automation;

namespace ScratchGround.Testing;

/// <summary>Pages that show how a failed test got there: its steps with a picture of each where the app draws, the elements
/// on screen, and for a picture that didn't match, both pictures and what differs.</summary>
public static class UiReports
{
    private static int written;

    /// <summary>The folder reports go in, or null for none. It starts as the <c>SCRATCHGROUND_REPORTS</c> environment
    /// variable, so CI can turn reports on and upload the folder.</summary>
    public static string? Folder { get; set; } =
        Environment.GetEnvironmentVariable("SCRATCHGROUND_REPORTS") is { Length: > 0 } folder ? folder : null;

    /// <summary>Writes a report and returns its file, or null when none is wanted or it can't be written. A report that
    /// fails mustn't hide the failure it is about.</summary>
    internal static string? Write(string message, IReadOnlyList<UiStep> steps, ElementFrame? frame, PictureFailure? picture)
    {
        if (Folder is not { } folder)
        {
            return null;
        }

        try
        {
            Directory.CreateDirectory(folder);
            string name = $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Environment.ProcessId}-{Interlocked.Increment(ref written)}";
            string file = Path.GetFullPath(Path.Combine(folder, name + ".html"));
            File.WriteAllText(file, Page(message, steps, frame, picture));
            if (picture is not null)
            {
                // As a file too, laid out as they are beside the tests, so accepting it is a copy.
                string kept = Path.Combine(folder, "Pictures", picture.Set, picture.Name + ".png");
                Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
                File.WriteAllBytes(kept, picture.Actual);
            }

            return file;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string Page(string message, IReadOnlyList<UiStep> steps, ElementFrame? frame, PictureFailure? picture)
    {
        var page = new StringBuilder("""
            <!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width">
            <title>ScratchGround test report</title>
            <style>
              :root { color-scheme: light dark; font: 15px/1.5 system-ui, sans-serif }
              body { max-width: 1200px; margin: 2rem auto; padding: 0 1rem }
              pre { overflow: auto; padding: 1rem; border: 1px solid #8886; border-radius: 6px }
              h1 { font-size: 1.3rem; white-space: pre-wrap }
              img { max-width: 100%; border: 1px solid #8886 }
              .pictures { display: grid; grid-template-columns: repeat(auto-fit, minmax(300px, 1fr)); gap: 1rem }
              figure { margin: 0 }
              details { margin: .4rem 0 }
            </style>

            """);
        page.Append("<h1>").Append(Html(message)).Append("</h1>\n");
        if (picture is not null)
        {
            page.Append("<div class=\"pictures\">");
            Figure(page, "Expected", picture.Expected);
            Figure(page, "Actual", picture.Actual);
            Figure(page, "Difference", picture.Difference);
            page.Append("</div>\n");
        }

        page.Append("<h2>Steps</h2>\n");
        for (int index = 0; index < steps.Count; index++)
        {
            UiStep step = steps[index];
            // The last two are the ones to look at first.
            page.Append(index >= steps.Count - 2 ? "<details open>" : "<details>")
                .Append("<summary>").Append(index + 1).Append(". ").Append(Html(step.Name)).Append("</summary>");
            Figure(page, null, step.Picture);
            if (step.Picture is null && step.Frame is not null)
            {
                page.Append("<pre>").Append(Html(UiTree.Write(step.Frame))).Append("</pre>");
            }

            page.Append("</details>\n");
        }

        if (frame is not null)
        {
            page.Append("<h2>On screen</h2>\n<pre>").Append(Html(UiTree.Write(frame))).Append("</pre>\n");
        }

        return page.Append("</html>\n").ToString();
    }

    private static void Figure(StringBuilder page, string? caption, byte[]? png)
    {
        if (png is null)
        {
            return;
        }

        page.Append("<figure>");
        if (caption is not null)
        {
            page.Append("<figcaption>").Append(caption).Append("</figcaption>");
        }

        page.Append("<img alt=\"").Append(caption ?? "The app after this step").Append("\" src=\"data:image/png;base64,")
            .Append(Convert.ToBase64String(png)).Append("\"></figure>");
    }

    private static string Html(string text) => WebUtility.HtmlEncode(text);
}
