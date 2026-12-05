using ScratchGround;

namespace ScratchGround.Designer.Model;

public enum ComponentTemplateKind
{
    Button,
    Card,
    Toolbar,
    InputField,
    DropdownOverlay,
    ModalOverlay
}

public static class ComponentTemplates
{
    public static SceneNode CreateNodeTemplate(ComponentTemplateKind kind) => kind switch
    {
        ComponentTemplateKind.Button => new SceneNode
        {
            Id = "button",
            Layout = new LayoutSpec
            {
                Direction = ElementDirection.Row,
                Width = SizeSpec.Fixed(116),
                Height = SizeSpec.Fixed(34),
                Padding = 8
            },
            Background = new BackgroundSpec(new DrawColorSpec(0.18f, 0.34f, 0.62f), 6),
            Border = new BorderSpec(new DrawColorSpec(0.36f, 0.56f, 0.90f), 1, 6),
            Text = new TextSpec("Button", "Segoe UI", 13, 600, new DrawColorSpec(0.95f, 0.97f, 1.00f)),
            Interaction = new InteractionSpec("button-click", 6)
        },

        ComponentTemplateKind.Card => new SceneNode
        {
            Id = "card",
            Layout = new LayoutSpec
            {
                Direction = ElementDirection.Column,
                Width = SizeSpec.Grow,
                Height = SizeSpec.Fit,
                Padding = 12,
                Gap = 6
            },
            Background = new BackgroundSpec(new DrawColorSpec(0.11f, 0.14f, 0.21f), 8),
            Border = new BorderSpec(new DrawColorSpec(0.24f, 0.31f, 0.45f), 1, 8),
            Children =
            [
                new SceneNode
                {
                    Id = "card-title",
                    Layout = new LayoutSpec
                    {
                        Direction = ElementDirection.Row,
                        Width = SizeSpec.Grow,
                        Height = SizeSpec.Fixed(22)
                    },
                    Text = new TextSpec("Card Title", "Segoe UI", 14, 600, new DrawColorSpec(0.94f, 0.96f, 1.00f))
                },
                new SceneNode
                {
                    Id = "card-body",
                    Layout = new LayoutSpec
                    {
                        Direction = ElementDirection.Row,
                        Width = SizeSpec.Grow,
                        Height = SizeSpec.Fixed(40)
                    },
                    Text = new TextSpec("Reusable card content placeholder.", "Segoe UI", 12, 400, new DrawColorSpec(0.70f, 0.77f, 0.88f), Wrap: true)
                }
            ]
        },

        ComponentTemplateKind.Toolbar => new SceneNode
        {
            Id = "toolbar",
            Layout = new LayoutSpec
            {
                Direction = ElementDirection.Row,
                Width = SizeSpec.Grow,
                Height = SizeSpec.Fixed(44),
                Padding = 8,
                Gap = 8
            },
            Background = new BackgroundSpec(new DrawColorSpec(0.11f, 0.14f, 0.21f), 8),
            Border = new BorderSpec(new DrawColorSpec(0.24f, 0.31f, 0.45f), 1, 8),
            Children =
            [
                new SceneNode
                {
                    Id = "toolbar-title",
                    Layout = new LayoutSpec
                    {
                        Direction = ElementDirection.Row,
                        Width = SizeSpec.Grow,
                        Height = SizeSpec.Grow
                    },
                    Text = new TextSpec("Section Header", "Segoe UI", 14, 600, new DrawColorSpec(0.94f, 0.96f, 1.00f))
                },
                new SceneNode
                {
                    Id = "toolbar-action",
                    Layout = new LayoutSpec
                    {
                        Direction = ElementDirection.Row,
                        Width = SizeSpec.Fixed(84),
                        Height = SizeSpec.Grow,
                        Padding = 6
                    },
                    Background = new BackgroundSpec(new DrawColorSpec(0.18f, 0.34f, 0.62f), 6),
                    Border = new BorderSpec(new DrawColorSpec(0.36f, 0.56f, 0.90f), 1, 6),
                    Text = new TextSpec("Action", "Segoe UI", 12, 600, new DrawColorSpec(0.95f, 0.97f, 1.00f)),
                    Interaction = new InteractionSpec("toolbar-action", 6)
                }
            ]
        },

        ComponentTemplateKind.InputField => new SceneNode
        {
            Id = "field",
            Layout = new LayoutSpec
            {
                Direction = ElementDirection.Column,
                Width = SizeSpec.Grow,
                Height = SizeSpec.Fit,
                Gap = 4
            },
            Children =
            [
                new SceneNode
                {
                    Id = "field-label",
                    Layout = new LayoutSpec
                    {
                        Direction = ElementDirection.Row,
                        Width = SizeSpec.Grow,
                        Height = SizeSpec.Fixed(18)
                    },
                    Text = new TextSpec("Label", "Segoe UI", 11, 600, new DrawColorSpec(0.66f, 0.73f, 0.84f))
                },
                new SceneNode
                {
                    Id = "field-input",
                    Layout = new LayoutSpec
                    {
                        Direction = ElementDirection.Row,
                        Width = SizeSpec.Grow,
                        Height = SizeSpec.Fixed(30),
                        Padding = 6
                    },
                    Background = new BackgroundSpec(new DrawColorSpec(0.05f, 0.065f, 0.10f), 6),
                    Border = new BorderSpec(new DrawColorSpec(0.24f, 0.31f, 0.45f), 1, 6),
                    Text = new TextSpec("Enter value...", "Segoe UI", 12, 400, new DrawColorSpec(0.58f, 0.65f, 0.76f)),
                    Interaction = new InteractionSpec("focus-field", 6)
                }
            ]
        },

        _ => CreateNodeTemplate(ComponentTemplateKind.Card)
    };

    public static MutationResult InsertTemplate(
        SceneDocument document,
        ComponentTemplateKind kind,
        string? selectedNodePath)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (kind is ComponentTemplateKind.DropdownOverlay or ComponentTemplateKind.ModalOverlay)
        {
            return InsertOverlayTemplate(document, kind, selectedNodePath);
        }

        SceneNode template = CreateNodeTemplate(kind);
        return SceneDocumentMutations.AddChild(document, selectedNodePath, template);
    }

    private static MutationResult InsertOverlayTemplate(
        SceneDocument document,
        ComponentTemplateKind kind,
        string? selectedNodePath)
    {
        bool isModal = kind == ComponentTemplateKind.ModalOverlay;
        string baseId = isModal ? "modal" : "dropdown";
        string overlayId = EnsureUniqueOverlayId(document.Overlays, baseId);
        string stateName = EnsureUniqueStateName(document.States, isModal ? "modalOpen" : "dropdownOpen");
        string toggleAction = $"toggle-{overlayId}";
        string closeAction = $"close-{overlayId}";

        SceneNode? anchorNode = SceneDocumentMutations.FindNodeByPath(document, selectedNodePath);
        OverlayAnchor anchor = isModal
            ? new OverlayAnchor(null, OverlayEdge.Fixed, Math.Max(16f, (document.Artboard.Width - 280f) / 2f), Math.Max(16f, (document.Artboard.Height - 150f) / 2f))
            : new OverlayAnchor(anchorNode?.Id, OverlayEdge.BottomLeft, 0f, 6f);

        SceneNode overlayRoot = isModal
            ? new SceneNode
            {
                Id = $"{overlayId}-root",
                Layout = new LayoutSpec
                {
                    Direction = ElementDirection.Column,
                    Width = SizeSpec.Fixed(280),
                    Height = SizeSpec.Fit,
                    Padding = 14,
                    Gap = 10
                },
                Background = new BackgroundSpec(new DrawColorSpec(0.11f, 0.14f, 0.22f, 0.98f), 10),
                Border = new BorderSpec(new DrawColorSpec(0.36f, 0.56f, 0.90f), 1, 10),
                Children =
                [
                    new SceneNode
                    {
                        Id = $"{overlayId}-title",
                        Layout = new LayoutSpec { Width = SizeSpec.Grow, Height = SizeSpec.Fixed(22) },
                        Text = new TextSpec("Modal Dialog", "Segoe UI", 14, 600, new DrawColorSpec(0.95f, 0.97f, 1.00f))
                    },
                    new SceneNode
                    {
                        Id = $"{overlayId}-body",
                        Layout = new LayoutSpec { Width = SizeSpec.Grow, Height = SizeSpec.Fixed(42) },
                        Text = new TextSpec("Confirm this action or dismiss the dialog.", "Segoe UI", 12, 400, new DrawColorSpec(0.72f, 0.79f, 0.90f), Wrap: true)
                    },
                    new SceneNode
                    {
                        Id = $"{overlayId}-close",
                        Layout = new LayoutSpec
                        {
                            Direction = ElementDirection.Row,
                            Width = SizeSpec.Fixed(84),
                            Height = SizeSpec.Fixed(28),
                            Padding = 6
                        },
                        Background = new BackgroundSpec(new DrawColorSpec(0.18f, 0.34f, 0.62f), 6),
                        Border = new BorderSpec(new DrawColorSpec(0.36f, 0.56f, 0.90f), 1, 6),
                        Text = new TextSpec("Close", "Segoe UI", 12, 600, new DrawColorSpec(0.95f, 0.97f, 1.00f)),
                        Interaction = new InteractionSpec(closeAction, 6)
                    }
                ]
            }
            : new SceneNode
            {
                Id = $"{overlayId}-root",
                Layout = new LayoutSpec
                {
                    Direction = ElementDirection.Column,
                    Width = SizeSpec.Fixed(170),
                    Height = SizeSpec.Fit,
                    Padding = 6,
                    Gap = 4
                },
                Background = new BackgroundSpec(new DrawColorSpec(0.11f, 0.14f, 0.22f, 0.98f), 8),
                Border = new BorderSpec(new DrawColorSpec(0.34f, 0.50f, 0.80f), 1, 8),
                Children =
                [
                    new SceneNode
                    {
                        Id = $"{overlayId}-opt-1",
                        Layout = new LayoutSpec { Width = SizeSpec.Grow, Height = SizeSpec.Fixed(26), Padding = 5 },
                        Background = new BackgroundSpec(new DrawColorSpec(0.15f, 0.20f, 0.30f), 5),
                        Text = new TextSpec("Option One", "Segoe UI", 12, 500, new DrawColorSpec(0.94f, 0.96f, 1.00f)),
                        Interaction = new InteractionSpec(closeAction, 5)
                    },
                    new SceneNode
                    {
                        Id = $"{overlayId}-opt-2",
                        Layout = new LayoutSpec { Width = SizeSpec.Grow, Height = SizeSpec.Fixed(26), Padding = 5 },
                        Background = new BackgroundSpec(new DrawColorSpec(0.15f, 0.20f, 0.30f), 5),
                        Text = new TextSpec("Option Two", "Segoe UI", 12, 500, new DrawColorSpec(0.94f, 0.96f, 1.00f)),
                        Interaction = new InteractionSpec(closeAction, 5)
                    }
                ]
            };

        SceneOverlay overlay = new(overlayId, anchor, new StateCondition(stateName, "true"), overlayRoot);
        SceneStateVariable state = new(stateName, StateValueKind.Bool, "false", ["false", "true"]);
        List<InteractionRule> rules =
        [
            .. document.Rules,
            new InteractionRule(toggleAction, stateName, StateMutationKind.Toggle),
            new InteractionRule(closeAction, stateName, StateMutationKind.Set, "false")
        ];

        SceneDocument updated = document with
        {
            States = [.. document.States, state],
            Overlays = [.. document.Overlays, overlay],
            Rules = rules
        };

        return MutationResult.Ok(updated, selectedNodePath);
    }

    private static string EnsureUniqueOverlayId(IReadOnlyList<SceneOverlay> existing, string baseId)
    {
        if (!existing.Any(o => string.Equals(o.Id, baseId, StringComparison.Ordinal)))
        {
            return baseId;
        }

        int suffix = 2;
        while (existing.Any(o => string.Equals(o.Id, $"{baseId}-{suffix}", StringComparison.Ordinal)))
        {
            suffix++;
        }

        return $"{baseId}-{suffix}";
    }

    private static string EnsureUniqueStateName(IReadOnlyList<SceneStateVariable> existing, string baseName)
    {
        if (!existing.Any(s => string.Equals(s.Name, baseName, StringComparison.Ordinal)))
        {
            return baseName;
        }

        int suffix = 2;
        while (existing.Any(s => string.Equals(s.Name, $"{baseName}{suffix}", StringComparison.Ordinal)))
        {
            suffix++;
        }

        return $"{baseName}{suffix}";
    }
}
