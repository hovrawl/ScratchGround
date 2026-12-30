using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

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

    internal string Name => app.AutomationName;

    /// <summary>Answers what only reads the app, on its own thread.</summary>
    internal string Read(string request)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(request);
            return Read(document.RootElement);
        }
        catch (Exception exception)
        {
            return Error(exception.Message);
        }
    }

    /// <summary>Answers anything, from any thread.</summary>
    internal async Task<string> AnswerAsync(string request)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(request);
            JsonElement root = document.RootElement;
            string answer = "{}";
            switch (Op(root))
            {
                case "input":
                    AutomatedInput input = root.GetProperty("input").Deserialize(AutomationJson.Default.AutomatedInput);
                    await app.AutomateAsync(() => app.Automate(input));
                    break;
                case "catchUp":
                    await CatchUpAsync();
                    await app.AutomateAsync(() => answer = Write(app.PresentedFrame));
                    break;
                case "picture":
                    await app.AutomateAsync(() => answer = Picture());
                    break;
                default:
                    await app.AutomateAsync(() => answer = Read(root));
                    break;
            }

            return answer;
        }
        catch (Exception exception)
        {
            return Error(exception.Message);
        }
    }

    private static string? Op(JsonElement request) =>
        request.TryGetProperty("op", out JsonElement value) ? value.GetString() : null;

    private string Read(JsonElement request) => Op(request) switch
    {
        // The frame on screen, and whether another is on its way.
        "frame" => Write(app.PresentedFrame),
        // The same frame as it was laid out, for finding content that doesn't fit. Until one has been drawn with this
        // attached, the one on screen has to do.
        "arranged" => Write(arranged ?? app.PresentedFrame),
        // Whether there is anything to wait for.
        "state" => Json(WriteState),
        var op => Error($"There is no '{op}'.")
    };

    // Lets the frames an input leads to be drawn. An animating app always wants another, so it gets two: one for the input,
    // and one more in case that frame asked for a second.
    private async Task CatchUpAsync()
    {
        for (int frames = 1; frames <= 20; frames++)
        {
            if (OperatingSystem.IsBrowser())
            {
                // Time for the page to draw. Elsewhere the app's thread draws before it gets to the next look.
                await Task.Delay(17);
            }

            bool done = false;
            await app.AutomateAsync(() => done = app.StoppedBy is not null || app.IsAnimating || !app.IsFramePending);
            if (frames >= 2 && done)
            {
                return;
            }
        }
    }

    private string Picture()
    {
        string? png = app.DrawPicture() is { } drawn
            ? Convert.ToBase64String(new Png(drawn.Width, drawn.Height, drawn.Rgba).Encode())
            : UiAutomation.PagePicture(app.AutomationName);
        return png is null ? Error("The app has no picture.") : Json(writer => writer.WriteString("png", png));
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

[JsonSerializable(typeof(AutomatedInput))]
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault)]
internal sealed partial class AutomationJson : JsonSerializerContext;
