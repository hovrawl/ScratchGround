namespace ScratchGround;

/// <summary>Converts individual element aspects into renderer-neutral drawing commands.</summary>
public class ElementAspectRenderer
{
    /// <summary>Creates commands painted before an element's text and children.</summary>
    public virtual IReadOnlyList<DrawCommand> CreateBackgroundCommands(ArrangedElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.Options.Background is { } background
            ? [new RoundedRectangleCommand(element.Bounds, background.Radius, background.Color)]
            : Array.Empty<DrawCommand>();
    }

    /// <summary>Creates commands painted after the background and before text and children.</summary>
    public virtual IReadOnlyList<DrawCommand> CreateUnderlayCommands(ArrangedElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.Options.SharedTexture is { } sharedTexture)
        {
            return [new SharedTextureCommand(element.Bounds, sharedTexture.Texture)];
        }

        return element.Options.Image is { } image
            ? [new ImageCommand(element.Bounds, image.Image)]
            : Array.Empty<DrawCommand>();
    }

    /// <summary>Creates commands painted after the background and before children.</summary>
    public virtual IReadOnlyList<DrawCommand> CreateTextCommands(ArrangedElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.Options.EditableText is { } editor)
        {
            return [new TextEditorCommand(element.Bounds, editor)];
        }

        if (element.Options.Text is not { } text)
        {
            return Array.Empty<DrawCommand>();
        }

        float padding = element.Options.Layout.Padding;
        DrawRect bounds = element.Bounds;
        return
        [
            new TextBoxCommand(text.Content, text.Style,
                new(bounds.X + padding, bounds.Y + padding,
                    Math.Max(0, bounds.Width - 2 * padding), Math.Max(0, bounds.Height - 2 * padding)),
                text.Wrap, text.Color, text.CacheBitmap && text.Runs is null, text.Runs)
        ];
    }

    /// <summary>Creates commands painted after an element's children.</summary>
    public virtual IReadOnlyList<DrawCommand> CreateBorderCommands(ArrangedElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.Options.Border is { Width: > 0 } border
            ? [new RoundedBorderCommand(element.Bounds, border.Radius, border.Width, border.Color)]
            : Array.Empty<DrawCommand>();
    }

    /// <summary>Creates commands painted after an element's children and built-in border.</summary>
    public virtual IReadOnlyList<DrawCommand> CreateOverlayCommands(ArrangedElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return Array.Empty<DrawCommand>();
    }
}