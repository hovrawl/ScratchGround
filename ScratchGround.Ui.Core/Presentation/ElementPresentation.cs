namespace ScratchGround;

/// <summary>Pure presentation transforms over an arranged frame; does not change layout results.</summary>
/// <remarks>
/// Use these to animate: arrange the resting frame, then present a moved copy driven by a
/// <see cref="ScalarTransition"/> or <see cref="BoundsTransition"/>. The copy moves both the elements and their
/// drawing commands, so hit-testing follows what is drawn. They need a frame from
/// <see cref="ClayLayoutAdapter.Arrange(IReadOnlyList{ElementDescription}, float, float)"/> (or one with
/// <see cref="ElementFrame.CommandSources"/> filled in). Paths come from <see cref="ArrangedElement.Path"/>, for
/// example <c>frame.FindElement(address)!.Path</c>.
/// </remarks>
public static class ElementPresentation
{
    /// <summary>Returns a copy with the selected element and slash-delimited descendants translated.</summary>
    /// <param name="frame">The frame to copy.</param>
    /// <param name="elementPath">The <see cref="ArrangedElement.Path"/> of the subtree's root element.</param>
    /// <param name="offsetX">How far to move right, in logical units (DIPs).</param>
    /// <param name="offsetY">How far to move down, in logical units (DIPs).</param>
    /// <returns>A copy of <paramref name="frame"/> with the subtree moved.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="frame"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An offset is not finite.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="elementPath"/> is empty or not in the frame.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The frame's command sources don't line up with its commands, or the move produced non-finite geometry.
    /// </exception>
    /// <exception cref="NotSupportedException">The frame holds a drawing command layout never produces.</exception>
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

        bool found = false;
        for (int index = 0; index < frame.Elements.Count; index++)
        {
            if (frame.Elements[index].Path == elementPath)
            {
                found = true;
                break;
            }
        }

        if (!found)
        {
            throw new ArgumentException($"The frame does not contain element path '{elementPath}'.",
                nameof(elementPath));
        }

        if (frame.Commands.Count != frame.CommandSources.Count)
        {
            throw new InvalidOperationException(
                "Command provenance must align with the frame's drawing commands before presentation transforms can be applied.");
        }

        var elements = new ArrangedElement[frame.Elements.Count];
        for (int index = 0; index < elements.Length; index++)
        {
            ArrangedElement element = frame.Elements[index];
            elements[index] = IsInSubtree(element.Path, elementPath)
                ? element with { Bounds = Translate(element.Bounds, offsetX, offsetY) }
                : element;
        }

        var commands = new DrawCommand[frame.Commands.Count];
        for (int index = 0; index < commands.Length; index++)
        {
            DrawCommand command = frame.Commands[index];
            commands[index] = IsInSubtree(frame.CommandSources[index].ElementPath, elementPath)
                ? Translate(command, offsetX, offsetY)
                : command;
        }

        return frame with
        {
            Elements = Array.AsReadOnly(elements),
            Commands = Array.AsReadOnly(commands)
        };
    }

    /// <summary>Returns a copy with the selected element's subtree mapped into the requested bounds.</summary>
    /// <remarks>
    /// The element gets <paramref name="targetBounds"/> exactly; its descendants are scaled and moved with it. Corner
    /// radii and line widths scale by the smaller of the two scale factors. Text keeps its font size: only its box
    /// moves and resizes, so scaling down can cut it off.
    /// </remarks>
    /// <param name="frame">The frame to copy.</param>
    /// <param name="elementPath">The <see cref="ArrangedElement.Path"/> of the subtree's root element.</param>
    /// <param name="targetBounds">Where the element goes, in logical units (DIPs); finite with sizes of 0 or more.</param>
    /// <returns>A copy of <paramref name="frame"/> with the subtree mapped.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="frame"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="targetBounds"/> is not finite or has a negative size, or the mapping gives a non-finite scale.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="elementPath"/> is empty or not in the frame, or the element has zero width or height.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The path matches more than one element, the frame's command sources don't line up with its commands, or the
    /// mapping produced non-finite geometry.
    /// </exception>
    /// <exception cref="NotSupportedException">The frame holds a drawing command or path segment it can't map.</exception>
    public static ElementFrame MapSubtreeToBounds(ElementFrame frame, string elementPath, DrawRect targetBounds)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (string.IsNullOrWhiteSpace(elementPath))
        {
            throw new ArgumentException("An element path is required.", nameof(elementPath));
        }

        ValidateBounds(targetBounds, nameof(targetBounds));
        ArrangedElement? root = null;
        for (int index = 0; index < frame.Elements.Count; index++)
        {
            ArrangedElement candidate = frame.Elements[index];
            if (candidate.Path == elementPath)
            {
                if (root is not null)
                {
                    throw new InvalidOperationException("Sequence contains more than one matching element");
                }

                root = candidate;
            }
        }

        if (root is null)
        {
            throw new ArgumentException(
                $"The frame does not contain element path '{elementPath}'.",
                nameof(elementPath));
        }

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
        var elements = new ArrangedElement[frame.Elements.Count];
        for (int index = 0; index < elements.Length; index++)
        {
            ArrangedElement element = frame.Elements[index];
            elements[index] = IsInSubtree(element.Path, elementPath)
                ? MapElement(element, sourceBounds, targetBounds, scaleX, scaleY, metricScale,
                    element.Path == elementPath)
                : element;
        }

        var commands = new DrawCommand[frame.Commands.Count];
        for (int index = 0; index < commands.Length; index++)
        {
            DrawCommand command = frame.Commands[index];
            string sourcePath = frame.CommandSources[index].ElementPath;
            commands[index] = IsInSubtree(sourcePath, elementPath)
                ? MapCommand(command, sourceBounds, targetBounds, scaleX, scaleY, metricScale,
                    sourcePath == elementPath)
                : command;
        }

        return frame with
        {
            Elements = Array.AsReadOnly(elements),
            Commands = Array.AsReadOnly(commands)
        };
    }

    private static bool IsInSubtree(string path, string rootPath) =>
        string.Equals(path, rootPath, StringComparison.Ordinal) ||
        (path.Length > rootPath.Length &&
         path[rootPath.Length] == '/' &&
         path.AsSpan(0, rootPath.Length).SequenceEqual(rootPath.AsSpan()));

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
        EllipseCommand ellipse => ellipse with
        {
            Bounds = MapBounds(ellipse.Bounds, sourceBounds, targetBounds, scaleX, scaleY, isRoot),
            StrokeWidth = ScaleMetric(ellipse.StrokeWidth, metricScale)
        },
        PathCommand path => path with
        {
            Figures = path.Figures
                .Select(figure => MapFigure(figure, sourceBounds, targetBounds, scaleX, scaleY))
                .ToArray(),
            StrokeWidth = ScaleMetric(path.StrokeWidth, metricScale)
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
        SharedTextureCommand texture => texture with
        {
            Bounds = MapBounds(texture.Bounds, sourceBounds, targetBounds, scaleX, scaleY, isRoot)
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
            EllipseCommand ellipse => ellipse with
            {
                Bounds = Translate(ellipse.Bounds, offsetX, offsetY)
            },
            PathCommand path => path with
            {
                Figures = path.Figures.Select(figure => TranslateFigure(figure, offsetX, offsetY)).ToArray()
            },
            PushClipCommand clip => clip with { Bounds = Translate(clip.Bounds, offsetX, offsetY) },
            PopClipCommand => command,
            ImageCommand image => image with { Bounds = Translate(image.Bounds, offsetX, offsetY) },
            SharedTextureCommand texture => texture with { Bounds = Translate(texture.Bounds, offsetX, offsetY) },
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

    private static PathFigure TranslateFigure(PathFigure figure, float offsetX, float offsetY) => new(
        new DrawPoint(TranslateCoordinate(figure.Start.X, offsetX), TranslateCoordinate(figure.Start.Y, offsetY)),
        figure.Segments.Select(segment => TranslateSegment(segment, offsetX, offsetY)).ToArray(),
        figure.IsClosed);

    private static PathSegment TranslateSegment(PathSegment segment, float offsetX, float offsetY) => segment switch
    {
        LineToSegment line => new LineToSegment(
            TranslateCoordinate(line.X, offsetX),
            TranslateCoordinate(line.Y, offsetY)),
        QuadraticBezierToSegment quad => new QuadraticBezierToSegment(
            TranslateCoordinate(quad.ControlX, offsetX),
            TranslateCoordinate(quad.ControlY, offsetY),
            TranslateCoordinate(quad.EndX, offsetX),
            TranslateCoordinate(quad.EndY, offsetY)),
        CubicBezierToSegment cubic => new CubicBezierToSegment(
            TranslateCoordinate(cubic.Control1X, offsetX),
            TranslateCoordinate(cubic.Control1Y, offsetY),
            TranslateCoordinate(cubic.Control2X, offsetX),
            TranslateCoordinate(cubic.Control2Y, offsetY),
            TranslateCoordinate(cubic.EndX, offsetX),
            TranslateCoordinate(cubic.EndY, offsetY)),
        ArcToSegment arc => arc with
        {
            EndX = TranslateCoordinate(arc.EndX, offsetX),
            EndY = TranslateCoordinate(arc.EndY, offsetY)
        },
        _ => throw new NotSupportedException($"Unsupported path segment '{segment.GetType().Name}'.")
    };

    private static PathFigure MapFigure(
        PathFigure figure, DrawRect sourceBounds, DrawRect targetBounds, float scaleX, float scaleY) => new(
        new DrawPoint(
            MapCoordinate(figure.Start.X, sourceBounds.X, targetBounds.X, scaleX),
            MapCoordinate(figure.Start.Y, sourceBounds.Y, targetBounds.Y, scaleY)),
        figure.Segments.Select(segment => MapSegment(segment, sourceBounds, targetBounds, scaleX, scaleY)).ToArray(),
        figure.IsClosed);

    private static PathSegment MapSegment(
        PathSegment segment, DrawRect sourceBounds, DrawRect targetBounds, float scaleX, float scaleY) => segment switch
    {
        LineToSegment line => new LineToSegment(
            MapCoordinate(line.X, sourceBounds.X, targetBounds.X, scaleX),
            MapCoordinate(line.Y, sourceBounds.Y, targetBounds.Y, scaleY)),
        QuadraticBezierToSegment quad => new QuadraticBezierToSegment(
            MapCoordinate(quad.ControlX, sourceBounds.X, targetBounds.X, scaleX),
            MapCoordinate(quad.ControlY, sourceBounds.Y, targetBounds.Y, scaleY),
            MapCoordinate(quad.EndX, sourceBounds.X, targetBounds.X, scaleX),
            MapCoordinate(quad.EndY, sourceBounds.Y, targetBounds.Y, scaleY)),
        CubicBezierToSegment cubic => new CubicBezierToSegment(
            MapCoordinate(cubic.Control1X, sourceBounds.X, targetBounds.X, scaleX),
            MapCoordinate(cubic.Control1Y, sourceBounds.Y, targetBounds.Y, scaleY),
            MapCoordinate(cubic.Control2X, sourceBounds.X, targetBounds.X, scaleX),
            MapCoordinate(cubic.Control2Y, sourceBounds.Y, targetBounds.Y, scaleY),
            MapCoordinate(cubic.EndX, sourceBounds.X, targetBounds.X, scaleX),
            MapCoordinate(cubic.EndY, sourceBounds.Y, targetBounds.Y, scaleY)),
        ArcToSegment arc => arc with
        {
            EndX = MapCoordinate(arc.EndX, sourceBounds.X, targetBounds.X, scaleX),
            EndY = MapCoordinate(arc.EndY, sourceBounds.Y, targetBounds.Y, scaleY),
            RadiusX = ScaleMetric(arc.RadiusX, scaleX),
            RadiusY = ScaleMetric(arc.RadiusY, scaleY)
        },
        _ => throw new NotSupportedException($"Unsupported path segment '{segment.GetType().Name}'.")
    };
}