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

    /// <summary>Returns a copy with the selected element's subtree mapped into the requested bounds.</summary>
    public static ElementFrame MapSubtreeToBounds(ElementFrame frame, string elementPath, DrawRect targetBounds)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (string.IsNullOrWhiteSpace(elementPath))
        {
            throw new ArgumentException("An element path is required.", nameof(elementPath));
        }

        ValidateBounds(targetBounds, nameof(targetBounds));
        ArrangedElement root = frame.Elements.SingleOrDefault(element => element.Path == elementPath)
                               ?? throw new ArgumentException(
                                   $"The frame does not contain element path '{elementPath}'.",
                                   nameof(elementPath));
        DrawRect sourceBounds = root.Bounds;
        ValidateBounds(sourceBounds, nameof(frame));
        if (sourceBounds.Width == 0 || sourceBounds.Height == 0)
        {
            throw new ArgumentException("The selected element must have non-zero bounds to map its subtree.",
                nameof(elementPath));
        }

        if (frame.Commands.Count != frame.CommandSources.Count)
        {
            throw new InvalidOperationException(
                "Command provenance must align with the frame's drawing commands before presentation transforms can be applied.");
        }

        float scaleX = targetBounds.Width / sourceBounds.Width;
        float scaleY = targetBounds.Height / sourceBounds.Height;
        if (!float.IsFinite(scaleX) || !float.IsFinite(scaleY))
        {
            throw new ArgumentOutOfRangeException(nameof(targetBounds), targetBounds,
                "The target bounds produce a non-finite scale.");
        }

        float metricScale = Math.Min(scaleX, scaleY);
        ArrangedElement[] elements = frame.Elements
            .Select(element => IsInSubtree(element.Path, elementPath)
                ? MapElement(element, sourceBounds, targetBounds, scaleX, scaleY, metricScale,
                    element.Path == elementPath)
                : element)
            .ToArray();
        DrawCommand[] commands = frame.Commands
            .Select((command, index) => IsInSubtree(frame.CommandSources[index].ElementPath, elementPath)
                ? MapCommand(command, sourceBounds, targetBounds, scaleX, scaleY, metricScale,
                    frame.CommandSources[index].ElementPath == elementPath)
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

    private static ArrangedElement MapElement(ArrangedElement element, DrawRect sourceBounds, DrawRect targetBounds,
        float scaleX, float scaleY, float metricScale, bool isRoot)
    {
        ElementOptions options = element.Options;
        if (options.Interaction is { } interaction)
        {
            options = options with
            {
                Interaction = interaction with { Radius = ScaleMetric(interaction.Radius, metricScale) }
            };
        }

        return element with
        {
            Bounds = MapBounds(element.Bounds, sourceBounds, targetBounds, scaleX, scaleY, isRoot),
            Options = options
        };
    }

    private static DrawCommand MapCommand(DrawCommand command, DrawRect sourceBounds, DrawRect targetBounds,
        float scaleX, float scaleY, float metricScale, bool isRoot) => command switch
    {
        RoundedRectangleCommand rectangle => rectangle with
        {
            Bounds = MapBounds(rectangle.Bounds, sourceBounds, targetBounds, scaleX, scaleY, isRoot),
            Radius = ScaleMetric(rectangle.Radius, metricScale)
        },
        RoundedBorderCommand border => border with
        {
            Bounds = MapBounds(border.Bounds, sourceBounds, targetBounds, scaleX, scaleY, isRoot),
            Radius = ScaleMetric(border.Radius, metricScale),
            Width = ScaleMetric(border.Width, metricScale)
        },
        LineSegmentCommand line => line with
        {
            StartX = MapCoordinate(line.StartX, sourceBounds.X, targetBounds.X, scaleX),
            StartY = MapCoordinate(line.StartY, sourceBounds.Y, targetBounds.Y, scaleY),
            EndX = MapCoordinate(line.EndX, sourceBounds.X, targetBounds.X, scaleX),
            EndY = MapCoordinate(line.EndY, sourceBounds.Y, targetBounds.Y, scaleY),
            Width = ScaleMetric(line.Width, metricScale)
        },
        PushClipCommand clip => clip with
        {
            Bounds = MapBounds(clip.Bounds, sourceBounds, targetBounds, scaleX, scaleY, isRoot)
        },
        PopClipCommand => command,
        ImageCommand image => image with
        {
            Bounds = MapBounds(image.Bounds, sourceBounds, targetBounds, scaleX, scaleY, isRoot)
        },
        TextBoxCommand text => text with
        {
            Bounds = MapBounds(text.Bounds, sourceBounds, targetBounds, scaleX, scaleY, isRoot)
        },
        TextEditorCommand editor => editor with
        {
            Bounds = MapBounds(editor.Bounds, sourceBounds, targetBounds, scaleX, scaleY, isRoot)
        },
        _ => throw new NotSupportedException("Unsupported drawing command in a layout frame.")
    };

    private static DrawRect MapBounds(DrawRect bounds, DrawRect sourceBounds, DrawRect targetBounds,
        float scaleX, float scaleY, bool isRoot)
    {
        if (isRoot)
        {
            return targetBounds;
        }

        var mapped = new DrawRect(
            targetBounds.X + (bounds.X - sourceBounds.X) * scaleX,
            targetBounds.Y + (bounds.Y - sourceBounds.Y) * scaleY,
            bounds.Width * scaleX,
            bounds.Height * scaleY);
        ValidateBounds(mapped, nameof(bounds));
        return mapped;
    }

    private static float MapCoordinate(float value, float sourceOrigin, float targetOrigin, float scale)
    {
        float mapped = targetOrigin + (value - sourceOrigin) * scale;
        if (!float.IsFinite(mapped))
        {
            throw new InvalidOperationException("The presentation mapping produced a non-finite drawing coordinate.");
        }

        return mapped;
    }

    private static float ScaleMetric(float value, float scale)
    {
        float scaled = value * scale;
        if (!float.IsFinite(scaled))
        {
            throw new InvalidOperationException("The presentation mapping produced a non-finite drawing metric.");
        }

        return scaled;
    }

    private static void ValidateBounds(DrawRect bounds, string parameterName)
    {
        if (!float.IsFinite(bounds.X) || !float.IsFinite(bounds.Y) || !float.IsFinite(bounds.Width) ||
            !float.IsFinite(bounds.Height) || bounds.Width < 0 || bounds.Height < 0 ||
            !float.IsFinite(bounds.Right) || !float.IsFinite(bounds.Bottom))
        {
            throw new ArgumentOutOfRangeException(parameterName, bounds,
                "Bounds must be finite with non-negative dimensions and finite edges.");
        }
    }

    private static DrawCommand Translate(DrawCommand command, float offsetX, float offsetY)
    {
        return command switch
        {
            RoundedRectangleCommand rectangle => rectangle with
            {
                Bounds = Translate(rectangle.Bounds, offsetX, offsetY)
            },
            RoundedBorderCommand border => border with { Bounds = Translate(border.Bounds, offsetX, offsetY) },
            LineSegmentCommand line => line with
            {
                StartX = TranslateCoordinate(line.StartX, offsetX),
                StartY = TranslateCoordinate(line.StartY, offsetY),
                EndX = TranslateCoordinate(line.EndX, offsetX),
                EndY = TranslateCoordinate(line.EndY, offsetY)
            },
            PushClipCommand clip => clip with { Bounds = Translate(clip.Bounds, offsetX, offsetY) },
            PopClipCommand => command,
            ImageCommand image => image with { Bounds = Translate(image.Bounds, offsetX, offsetY) },
            TextBoxCommand text => text with { Bounds = Translate(text.Bounds, offsetX, offsetY) },
            TextEditorCommand editor => editor with { Bounds = Translate(editor.Bounds, offsetX, offsetY) },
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

    private static float TranslateCoordinate(float value, float offset)
    {
        float translated = value + offset;
        if (!float.IsFinite(translated))
        {
            throw new InvalidOperationException("The presentation translation produced a non-finite drawing coordinate.");
        }

        return translated;
    }
}