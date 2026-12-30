using System.Text.Json;

namespace ScratchGround.Automation;

/// <summary>
/// A frame as JSON, and back. It carries what finding, reading, hit testing and overflow checks need from each element:
/// where it is, its text, its action, what it is and is called, how it clips, floats and pads. Colours, images and draw commands stay behind, so the
/// frame that comes out can be searched and hit tested but not drawn.
/// </summary>
internal static class FrameWire
{
    // A frame read back only needs the text, not how it is set.
    private static readonly TextStyle AnyStyle = new("Segoe UI", 1);

    internal static void Write(Utf8JsonWriter writer, ElementFrame frame)
    {
        writer.WriteStartObject();
        writer.WriteNumber("width", frame.Viewport.Width);
        writer.WriteNumber("height", frame.Viewport.Height);
        writer.WriteStartArray("elements");
        var index = new Dictionary<string, int>(frame.Elements.Count, StringComparer.Ordinal);
        foreach (ArrangedElement element in frame.Elements)
        {
            index.TryAdd(element.Path, index.Count);
            ElementOptions options = element.Options;
            writer.WriteStartObject();
            writer.WriteString("path", element.Path);
            if (element.Id is { } id)
            {
                writer.WriteString("id", id);
            }

            writer.WriteStartArray("bounds");
            writer.WriteNumberValue(element.Bounds.X);
            writer.WriteNumberValue(element.Bounds.Y);
            writer.WriteNumberValue(element.Bounds.Width);
            writer.WriteNumberValue(element.Bounds.Height);
            writer.WriteEndArray();
            if (UiTree.TextOf(element) is { } text)
            {
                writer.WriteString("text", text);
            }

            if (Semantics.Known(element) is { } semantics)
            {
                writer.WriteNumber("role", (int)semantics.Role);
                writer.WriteNumber("states", (int)semantics.States);
                if (semantics.Name is not null)
                {
                    writer.WriteString("name", semantics.Name);
                }

                if (semantics.Value is not null)
                {
                    writer.WriteString("value", semantics.Value);
                }
            }

            if (options.Interaction is { } interaction)
            {
                writer.WriteString("action", interaction.Action);
                WriteUnlessZero(writer, "hitRadius", interaction.Radius);
            }

            if (options.Background is { } background)
            {
                WriteUnlessZero(writer, "radius", background.Radius);
            }

            if (options.Floating is { } floating)
            {
                writer.WriteBoolean("floating", floating.CapturesPointer);
            }

            if (options.Clip is { } clip)
            {
                // Which ways it cuts, and which ways it scrolls: h, v, x, y.
                writer.WriteString("clip", string.Concat(clip.Horizontal ? "h" : "", clip.Vertical ? "v" : "",
                    clip.ScrollsX ? "x" : "", clip.ScrollsY ? "y" : ""));
            }

            ElementPadding padding = options.Layout.EffectivePadding;
            if (padding != default)
            {
                writer.WriteStartArray("padding");
                writer.WriteNumberValue(padding.Left);
                writer.WriteNumberValue(padding.Top);
                writer.WriteNumberValue(padding.Right);
                writer.WriteNumberValue(padding.Bottom);
                writer.WriteEndArray();
            }

            if (element.ClipAncestors.Count > 0)
            {
                // Ancestors come before what is in them, so each is already numbered.
                writer.WriteStartArray("clippedBy");
                foreach (string ancestor in element.ClipAncestors)
                {
                    if (index.TryGetValue(ancestor, out int at))
                    {
                        writer.WriteNumberValue(at);
                    }
                }

                writer.WriteEndArray();
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    internal static ElementFrame Read(JsonElement json)
    {
        var elements = new List<ArrangedElement>();
        foreach (JsonElement item in json.GetProperty("elements").EnumerateArray())
        {
            float[] bounds = Numbers(item.GetProperty("bounds"));
            float[] padding = item.TryGetProperty("padding", out JsonElement pad) ? Numbers(pad) : [0, 0, 0, 0];
            var options = new ElementOptions
            {
                Layout = new ElementLayout { Sides = new ElementPadding(padding[0], padding[1], padding[2], padding[3]) },
                Text = String(item, "text") is { } text ? new ElementText(text, AnyStyle, default) : null,
                Semantics = SemanticsOf(item),
                Interaction = String(item, "action") is { } action ? new ElementInteraction(action, Number(item, "hitRadius")) : null,
                Background = item.TryGetProperty("radius", out JsonElement radius) ? new ElementBackground(default, radius.GetSingle()) : null,
                Floating = item.TryGetProperty("floating", out JsonElement floating)
                    ? new ElementFloating(CapturesPointer: floating.GetBoolean())
                    : null,
                Clip = String(item, "clip") is { } clip
                    ? new ElementClip(clip.Contains('h'), clip.Contains('v')) { ScrollsX = clip.Contains('x'), ScrollsY = clip.Contains('y') }
                    : null
            };
            elements.Add(new ArrangedElement(item.GetProperty("path").GetString()!, String(item, "id"),
                new DrawRect(bounds[0], bounds[1], bounds[2], bounds[3]), options)
            {
                ClipAncestors = item.TryGetProperty("clippedBy", out JsonElement clips)
                    ? clips.EnumerateArray().Select(at => elements[at.GetInt32()].Path).ToArray()
                    : []
            });
        }

        return new ElementFrame(new DrawRect(0, 0, json.GetProperty("width").GetSingle(), json.GetProperty("height").GetSingle()),
            [], elements);
    }

    private static ElementSemantics? SemanticsOf(JsonElement item) => item.TryGetProperty("role", out JsonElement role)
        ? new ElementSemantics((UiRole)role.GetInt32(), String(item, "name"), (UiStates)item.GetProperty("states").GetInt32(), String(item, "value"))
        : null;

    private static void WriteUnlessZero(Utf8JsonWriter writer, string name, float value)
    {
        if (value != 0)
        {
            writer.WriteNumber(name, value);
        }
    }

    private static string? String(JsonElement item, string name) =>
        item.TryGetProperty(name, out JsonElement value) ? value.GetString() : null;

    private static float Number(JsonElement item, string name) =>
        item.TryGetProperty(name, out JsonElement value) ? value.GetSingle() : 0;

    private static float[] Numbers(JsonElement array) => [.. array.EnumerateArray().Select(value => value.GetSingle())];
}
