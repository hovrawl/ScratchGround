namespace ScratchGround;

/// <summary>Pure presentation transforms over an arranged frame; does not change layout results.</summary>
public static class ElementPresentation
{
    /// <summary>Returns a copy with the selected element and slash-delimited descendants translated.</summary>
    public static ElementFrame TranslateSubtree(ElementFrame frame, string elementPath, float offsetX, float offsetY)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (string.IsNullOrWhiteSpace(elementPath))
        {
            throw new ArgumentException("An element path is required.", nameof(elementPath));
        }

        if (!float.IsFinite(offsetX))
        {
            throw new ArgumentOutOfRangeException(nameof(offsetX), offsetX, "Translation must be finite.");
        }

        if (!float.IsFinite(offsetY))
        {
            throw new ArgumentOutOfRangeException(nameof(offsetY), offsetY, "Translation must be finite.");
        }

        if (!frame.Elements.Any(element => element.Path == elementPath))
        {
            throw new ArgumentException($"The frame does not contain element path '{elementPath}'.",
                nameof(elementPath));
        }

        if (frame.Commands.Count != frame.CommandSources.Count)
        {
            throw new InvalidOperationException(
                "Command provenance must align with the frame's drawing commands before presentation transforms can be applied.");
        }

        ArrangedElement[] elements = frame.Elements
            .Select(element => IsInSubtree(element.Path, elementPath)
                ? element with { Bounds = Translate(element.Bounds, offsetX, offsetY) }
                : element)
            .ToArray();
        DrawCommand[] commands = frame.Commands
            .Select((command, index) => IsInSubtree(frame.CommandSources[index].ElementPath, elementPath)
                ? Translate(command, offsetX, offsetY)
                : command)
            .ToArray();

        return frame with
        {
            Elements = Array.AsReadOnly(elements),
            Commands = Array.AsReadOnly(commands)
        };
    }

    private static bool IsInSubtree(string path, string rootPath) =>
        path == rootPath || path.StartsWith(rootPath + "/", StringComparison.Ordinal);

    private static DrawCommand Translate(DrawCommand command, float offsetX, float offsetY)
    {
        return command switch
        {
            RoundedRectangleCommand rectangle => rectangle with
            {
                Bounds = Translate(rectangle.Bounds, offsetX, offsetY)
            },
            RoundedBorderCommand border => border with { Bounds = Translate(border.Bounds, offsetX, offsetY) },
            TextBoxCommand text => text with { Bounds = Translate(text.Bounds, offsetX, offsetY) },
            _ => throw new NotSupportedException("Unsupported drawing command in a layout frame.")
        };
    }

    private static DrawRect Translate(DrawRect bounds, float offsetX, float offsetY)
    {
        DrawRect translated = bounds with { X = bounds.X + offsetX, Y = bounds.Y + offsetY };
        if (!float.IsFinite(translated.X) || !float.IsFinite(translated.Y) ||
            !float.IsFinite(translated.Right) || !float.IsFinite(translated.Bottom))
        {
            throw new InvalidOperationException("The presentation translation produced non-finite bounds.");
        }

        return translated;
    }
}