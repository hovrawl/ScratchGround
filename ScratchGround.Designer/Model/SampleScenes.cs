using ScratchGround;

namespace ScratchGround.Designer.Model;

public static class SampleScenes
{
    public static SceneDocument CreateBlankScene(string name = "UntitledScene") => new()
    {
        SchemaVersion = SceneDocument.CurrentSchemaVersion,
        Name = string.IsNullOrWhiteSpace(name) ? "UntitledScene" : name,
        Artboard = new ArtboardSpec(640, 420, new DrawColorSpec(0.07f, 0.09f, 0.14f)),
        RootNodes =
        [
            new SceneNode
            {
                Id = "root",
                Layout = new LayoutSpec
                {
                    Direction = ElementDirection.Column,
                    Width = SizeSpec.Grow,
                    Height = SizeSpec.Grow,
                    Padding = 16,
                    Gap = 12
                }
            }
        ]
    };

    public static SceneDocument CreateStarterScene() => new()
    {
        SchemaVersion = SceneDocument.CurrentSchemaVersion,
        Name = "StarterDashboard",
        Artboard = new ArtboardSpec(640, 420, new DrawColorSpec(0.07f, 0.09f, 0.14f)),
        RootNodes =
        [
            new SceneNode
            {
                Id = "root",
                Layout = new LayoutSpec
                {
                    Direction = ElementDirection.Column,
                    Width = SizeSpec.Grow,
                    Height = SizeSpec.Grow,
                    Padding = 16,
                    Gap = 14
                },
                Children =
                [
                    new SceneNode
                    {
                        Id = "toolbar",
                        Layout = new LayoutSpec
                        {
                            Direction = ElementDirection.Row,
                            Width = SizeSpec.Grow,
                            Height = SizeSpec.Fixed(48),
                            Padding = 10,
                            Gap = 10
                        },
                        Background = new BackgroundSpec(new DrawColorSpec(0.11f, 0.14f, 0.21f), 10),
                        Border = new BorderSpec(new DrawColorSpec(0.24f, 0.30f, 0.42f), 1, 10),
                        Children =
                        [
                            new SceneNode
                            {
                                Id = "app-title",
                                Layout = new LayoutSpec
                                {
                                    Width = SizeSpec.Grow,
                                    Height = SizeSpec.Grow
                                },
                                Text = new TextSpec(
                                    "ScratchGround Scene",
                                    "Segoe UI",
                                    16,
                                    600,
                                    new DrawColorSpec(0.94f, 0.96f, 0.99f))
                            },
                            new SceneNode
                            {
                                Id = "menu-btn",
                                Layout = new LayoutSpec
                                {
                                    Width = SizeSpec.Fixed(110),
                                    Height = SizeSpec.Fixed(28),
                                    Padding = 6
                                },
                                Background = new BackgroundSpec(new DrawColorSpec(0.20f, 0.42f, 0.78f), 6),
                                Border = new BorderSpec(new DrawColorSpec(0.38f, 0.62f, 0.96f), 1, 6),
                                Text = new TextSpec(
                                    "Actions",
                                    "Segoe UI",
                                    12,
                                    600,
                                    new DrawColorSpec(0.97f, 0.98f, 1f)),
                                Interaction = new InteractionSpec("toggle-menu", 6)
                            }
                        ]
                    },
                    new SceneNode
                    {
                        Id = "content-row",
                        Layout = new LayoutSpec
                        {
                            Direction = ElementDirection.Row,
                            Width = SizeSpec.Grow,
                            Height = SizeSpec.Grow,
                            Gap = 14
                        },
                        Children =
                        [
                            new SceneNode
                            {
                                Id = "primary-card",
                                Layout = new LayoutSpec
                                {
                                    Direction = ElementDirection.Column,
                                    Width = SizeSpec.Grow,
                                    Height = SizeSpec.Grow,
                                    Padding = 16,
                                    Gap = 10
                                },
                                Background = new BackgroundSpec(new DrawColorSpec(0.10f, 0.13f, 0.19f), 12),
                                Border = new BorderSpec(new DrawColorSpec(0.22f, 0.28f, 0.40f), 1, 12),
                                Children =
                                [
                                    new SceneNode
                                    {
                                        Id = "card-heading",
                                        Layout = new LayoutSpec
                                        {
                                            Width = SizeSpec.Grow,
                                            Height = SizeSpec.Fixed(24)
                                        },
                                        Text = new TextSpec(
                                            "Overview Card",
                                            "Segoe UI",
                                            15,
                                            600,
                                            new DrawColorSpec(0.93f, 0.95f, 0.99f))
                                    },
                                    new SceneNode
                                    {
                                        Id = "card-body",
                                        Layout = new LayoutSpec
                                        {
                                            Width = SizeSpec.Fixed(360),
                                            Height = SizeSpec.Fixed(54)
                                        },
                                        Text = new TextSpec(
                                            "Select elements in the hierarchy or canvas to inspect and refine Clay layouts in real time.",
                                            "Segoe UI",
                                            13,
                                            400,
                                            new DrawColorSpec(0.70f, 0.76f, 0.86f),
                                            Wrap: true)
                                    }
                                ]
                            },
                            new SceneNode
                            {
                                Id = "status-card",
                                Layout = new LayoutSpec
                                {
                                    Direction = ElementDirection.Column,
                                    Width = SizeSpec.Fixed(190),
                                    Height = SizeSpec.Grow,
                                    Padding = 14,
                                    Gap = 8
                                },
                                Background = new BackgroundSpec(new DrawColorSpec(0.09f, 0.12f, 0.17f), 12),
                                Border = new BorderSpec(new DrawColorSpec(0.20f, 0.26f, 0.36f), 1, 12),
                                Children =
                                [
                                    new SceneNode
                                    {
                                        Id = "status-label",
                                        Layout = new LayoutSpec
                                        {
                                            Width = SizeSpec.Grow,
                                            Height = SizeSpec.Fixed(20)
                                        },
                                        Text = new TextSpec(
                                            "STATUS",
                                            "Segoe UI",
                                            11,
                                            700,
                                            new DrawColorSpec(0.56f, 0.66f, 0.82f))
                                    },
                                    new SceneNode
                                    {
                                        Id = "status-badge",
                                        Layout = new LayoutSpec
                                        {
                                            Width = SizeSpec.Grow,
                                            Height = SizeSpec.Fixed(32),
                                            Padding = 8
                                        },
                                        Background = new BackgroundSpec(new DrawColorSpec(0.11f, 0.28f, 0.21f), 6),
                                        Border = new BorderSpec(new DrawColorSpec(0.24f, 0.64f, 0.44f), 1, 6),
                                        Text = new TextSpec(
                                            "Ready",
                                            "Segoe UI",
                                            12,
                                            600,
                                            new DrawColorSpec(0.78f, 0.96f, 0.86f)),
                                        Interaction = new InteractionSpec("cycle-status", 6),
                                        Overrides =
                                        [
                                            new NodeStateOverride(
                                                new StateCondition("statusMode", "Running"),
                                                Background: new BackgroundSpec(new DrawColorSpec(0.14f, 0.24f, 0.44f), 6),
                                                Border: new BorderSpec(new DrawColorSpec(0.36f, 0.62f, 0.96f), 1, 6),
                                                Text: new TextSpec("Running", "Segoe UI", 12, 600, new DrawColorSpec(0.84f, 0.93f, 1f))),
                                            new NodeStateOverride(
                                                new StateCondition("statusMode", "Paused"),
                                                Background: new BackgroundSpec(new DrawColorSpec(0.34f, 0.24f, 0.10f), 6),
                                                Border: new BorderSpec(new DrawColorSpec(0.86f, 0.64f, 0.24f), 1, 6),
                                                Text: new TextSpec("Paused", "Segoe UI", 12, 600, new DrawColorSpec(1f, 0.93f, 0.78f)))
                                        ]
                                    }
                                ]
                            }
                        ]
                    }
                ]
            }
        ],
        States =
        [
            new SceneStateVariable("menuOpen", StateValueKind.Bool, "false", ["false", "true"]),
            new SceneStateVariable("statusMode", StateValueKind.Enum, "Ready", ["Ready", "Running", "Paused"])
        ],
        Rules =
        [
            new InteractionRule("toggle-menu", "menuOpen", StateMutationKind.Toggle),
            new InteractionRule("set-running", "statusMode", StateMutationKind.Set, "Running"),
            new InteractionRule("set-running", "menuOpen", StateMutationKind.Set, "false"),
            new InteractionRule("set-paused", "statusMode", StateMutationKind.Set, "Paused"),
            new InteractionRule("set-paused", "menuOpen", StateMutationKind.Set, "false"),
            new InteractionRule("cycle-status", "statusMode", StateMutationKind.Cycle)
        ],
        Overlays =
        [
            new SceneOverlay(
                "actions-menu",
                new OverlayAnchor("menu-btn", OverlayEdge.BottomRight, 0f, 6f),
                new StateCondition("menuOpen", "true"),
                new SceneNode
                {
                    Id = "dropdown-panel",
                    Layout = new LayoutSpec
                    {
                        Direction = ElementDirection.Column,
                        Width = SizeSpec.Fixed(164),
                        Height = SizeSpec.Fit,
                        Padding = 8,
                        Gap = 6
                    },
                    Background = new BackgroundSpec(new DrawColorSpec(0.11f, 0.14f, 0.22f, 0.98f), 8),
                    Border = new BorderSpec(new DrawColorSpec(0.34f, 0.50f, 0.78f), 1, 8),
                    Children =
                    [
                        new SceneNode
                        {
                            Id = "item-run",
                            Layout = new LayoutSpec
                            {
                                Width = SizeSpec.Grow,
                                Height = SizeSpec.Fixed(28),
                                Padding = 6
                            },
                            Background = new BackgroundSpec(new DrawColorSpec(0.16f, 0.21f, 0.32f), 5),
                            Text = new TextSpec("Start Running", "Segoe UI", 12, 600, new DrawColorSpec(0.92f, 0.96f, 1f)),
                            Interaction = new InteractionSpec("set-running", 5)
                        },
                        new SceneNode
                        {
                            Id = "item-pause",
                            Layout = new LayoutSpec
                            {
                                Width = SizeSpec.Grow,
                                Height = SizeSpec.Fixed(28),
                                Padding = 6
                            },
                            Background = new BackgroundSpec(new DrawColorSpec(0.16f, 0.21f, 0.32f), 5),
                            Text = new TextSpec("Pause", "Segoe UI", 12, 600, new DrawColorSpec(0.92f, 0.96f, 1f)),
                            Interaction = new InteractionSpec("set-paused", 5)
                        }
                    ]
                })
        ],
        Animations =
        [
            new AnimationTrackSpec(
                Id: "menu-pop",
                TargetPath: "actions-menu",
                Kind: AnimationKind.MapBounds,
                ActiveWhen: new StateCondition("menuOpen", "true"),
                DurationSeconds: 0.25,
                Easing: EasingKind.OutBack,
                FromX: 0f,
                FromY: -10f,
                ToX: 0f,
                ToY: 0f,
                FromScaleX: 0.88f,
                FromScaleY: 0.82f),
            new AnimationTrackSpec(
                Id: "status-nudge",
                TargetPath: "root/content-row/status-card",
                Kind: AnimationKind.Translate,
                ActiveWhen: new StateCondition("statusMode", "Running"),
                DurationSeconds: 0.30,
                Easing: EasingKind.OutCubic,
                FromX: 0f,
                FromY: 0f,
                ToX: 0f,
                ToY: -8f)
        ]
    };
}
