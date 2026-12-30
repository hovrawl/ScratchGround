using System.Buffers;
using System.Text;
using System.Text.Json;

namespace ScratchGround.Automation;

/// <summary>Answers requests about one app. A request is a JSON object whose <c>op</c> says what is wanted; the answer is
/// one too, with <c>error</c> when it couldn't be done.</summary>
internal sealed class AutomationSession
{
    private readonly IUiAutomationHost app;
    private ElementFrame? arranged;

    internal AutomationSession(IUiAutomationHost app)
    {
        this.app = app;
        app.WatchArranged(frame => arranged = frame);
    }

    internal string Answer(string request)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(request);
            string? op = document.RootElement.TryGetProperty("op", out JsonElement value) ? value.GetString() : null;
            return op switch
            {
                // The frame on screen, and whether another is on its way.
                "frame" => Write(app.PresentedFrame),
                // The same frame as it was laid out, for finding content that doesn't fit. Until one has been drawn with
                // this attached, the one on screen has to do.
                "arranged" => Write(arranged ?? app.PresentedFrame),
                // Whether there is anything to wait for.
                "state" => Json(WriteState),
                _ => Error($"There is no '{op}'.")
            };
        }
        catch (Exception exception)
        {
            return Error(exception.Message);
        }
    }

    private string Write(ElementFrame? frame) => Json(writer =>
    {
        writer.WriteString("name", app.AutomationName);
        writer.WriteNumber("scale", app.PixelScale);
        WriteState(writer);
        if (frame is not null)
        {
            writer.WritePropertyName("frame");
            FrameWire.Write(writer, frame);
        }
    });

    private void WriteState(Utf8JsonWriter writer)
    {
        writer.WriteBoolean("animating", app.IsAnimating);
        writer.WriteBoolean("pending", app.IsFramePending);
        if (app.StoppedBy is { } thrown)
        {
            writer.WriteString("stopped", thrown.ToString());
        }
    }

    private static string Error(string message) => Json(writer => writer.WriteString("error", message));

    private static string Json(Action<Utf8JsonWriter> content)
    {
        var buffer = new ArrayBufferWriter<byte>(16 * 1024);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            content(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
