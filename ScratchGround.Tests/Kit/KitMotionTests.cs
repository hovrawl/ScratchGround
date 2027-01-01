using ScratchGround;
using ScratchGround.Kit;

namespace ScratchGround.Tests.Kit;

public sealed class KitMotionTests
{
    private static readonly KitTheme Theme = KitThemes.Light;

    private static readonly KitNavItem[] NavItems =
    [
        new("tab-chat", "Chat", "tab:chat", KitIcons.Chat),
        new("tab-files", "Files", "tab:files", KitIcons.Folder),
        new("tab-code", "Code", "tab:code", KitIcons.Code),
        new("tab-git", "Git", "tab:git", KitIcons.GitBranch),
    ];

    private sealed class FixedTextMeasurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(text.Length * style.Size * 0.55f, style.Size * 1.25f);

        public TextSize Measure(string text, TextStyle style, TextShape shape) =>
            new(text.Length * style.Size * 0.55f, style.Size * 1.25f);
    }

    private static ElementFrame Arrange(Action<UiBuilder> describe, float width = 390, float height = 844)
    {
        var ui = new UiBuilder { Viewport = new UiViewport(width, height), Appearance = UiAppearance.Light };
        using (ui.OpenElement("root", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column) { Width = ElementSize.Grow, Height = ElementSize.Grow },
               }))
        {
            describe(ui);
        }

        using var layout = new UiLayout(new FixedTextMeasurer(), new KitAspectRenderer());
        return layout.Arrange(ui.Complete(), width, height);
    }

    private static UiInputEvent Touch(UiInputKind kind, ElementFrame frame, string? path, float x, float y, double time) =>
        new(kind, frame, path, null, x, y, time, PointerKind: UiPointerKind.Touch, Button: UiPointerButton.Primary);

    [Fact]
    public void NavBarState_SlidesOnTapAndSelectsDroppedItemOnHorizontalDrag()
    {
        var navState = new KitNavBarState();
        string selected = "tab:chat";

        ElementFrame first = Arrange(ui => KitNavBar.BottomBar(ui, "bottom-bar", NavItems, selected, Theme, state: navState));
        ArrangedElement bar = Assert.Single(first.Elements, e => e.Id == "bottom-bar");
        ArrangedElement chat = Assert.Single(first.Elements, e => e.Id == "tab-chat");
        ArrangedElement code = Assert.Single(first.Elements, e => e.Id == "tab-code");

        float y = bar.Bounds.Y + bar.Bounds.Height / 2f;
        float startX = chat.Bounds.X + chat.Bounds.Width / 2f;
        float endX = code.Bounds.X + code.Bounds.Width / 2f;

        navState.Update(Touch(UiInputKind.PointerDown, first, chat.Path, startX, y, 0.0), "bottom-bar", NavItems);
        Assert.True(navState.Update(Touch(UiInputKind.PointerMoved, first, bar.Path, endX, y, 0.05), "bottom-bar", NavItems));
        Assert.True(navState.IsDragging);
        Assert.Equal("tab:code", navState.HoveredAction);

        Assert.True(navState.Update(Touch(UiInputKind.PointerUp, first, bar.Path, endX, y, 0.10), "bottom-bar", NavItems));
        Assert.False(navState.IsDragging);
        Assert.Equal("tab:code", navState.ActivatedAction);

        // Switching to Git via tap should animate smoothly toward Git's slot.
        selected = "tab:git";
        ElementFrame tapped = Arrange(ui => KitNavBar.BottomBar(ui, "bottom-bar", NavItems, selected, Theme, state: navState));
        Assert.True(navState.IsAnimating);
        Assert.Contains(tapped.Elements, e => e.Id == "bottom-bar" && e.Options.PaintAspects.Any(a => a is KitNavBarThumbAspect));

        for (double t = 0.12; t <= 1.2; t += 0.016)
        {
            navState.Advance(t);
        }

        Assert.False(navState.IsAnimating);
    }

    [Fact]
    public void SelectBottomSheet_DoesNotCloseWhenTappingBlankSheetBody_AndSupportsHandleDragDownAndUp()
    {
        var overlays = new KitOverlays();
        var pointer = new KitPointer();
        KitSelectOption[] options =
        [
            new("a", "Alpha") { Detail = "First option" },
            new("b", "Beta") { Detail = "Second option" },
            new("c", "Gamma") { Detail = "Third option" },
        ];

        ElementFrame DescribeScene() => Arrange(ui =>
        {
            KitSelect.Describe(ui, "mode", "a", options, Theme, overlays, pointer, name: "Mode", compact: true);
            overlays.Describe(ui, Theme, pointer);
        });

        // Signal animation loop is wired (as real hosts do via HasActiveAnimations => Overlays.NeedsFrames).
        _ = overlays.NeedsFrames;

        ElementFrame rest = DescribeScene();
        ArrangedElement trigger = Assert.Single(rest.Elements, e => e.Id == "mode");
        UiInputEvent downTrigger = Touch(UiInputKind.PointerDown, rest, trigger.Path, trigger.Bounds.X + 8, trigger.Bounds.Y + 8, 0.0);
        pointer.Update(downTrigger);
        Assert.True(overlays.Update(downTrigger));
        Assert.True(overlays.IsSelectOpen("mode"));
        Assert.True(overlays.NeedsFrames);

        for (double t = 0.016; t <= 0.6; t += 0.016)
        {
            overlays.Advance(t);
        }

        ElementFrame openFrame = DescribeScene();
        ArrangedElement card = Assert.Single(openFrame.Elements, e => e.Id == "sheet-card");
        ArrangedElement handle = Assert.Single(openFrame.Elements, e => e.Id == "sheet-handle-row");

        // Tapping the blank sheet body / header MUST NOT close the sheet.
        UiInputEvent tapBody = Touch(UiInputKind.PointerDown, openFrame, card.Path, card.Bounds.X + 20, card.Bounds.Y + 20, 0.7);
        Assert.True(overlays.Update(tapBody));
        Assert.True(overlays.IsSelectOpen("mode"));

        // Dragging the handle UP lifts/expands the sheet without closing it.
        float hx = handle.Bounds.X + handle.Bounds.Width / 2f;
        float hy = handle.Bounds.Y + handle.Bounds.Height / 2f;
        overlays.Update(Touch(UiInputKind.PointerDown, openFrame, handle.Path, hx, hy, 0.8));
        Assert.True(overlays.Update(Touch(UiInputKind.PointerMoved, openFrame, handle.Path, hx, hy - 90f, 0.85)));
        Assert.True(overlays.Update(Touch(UiInputKind.PointerUp, openFrame, handle.Path, hx, hy - 90f, 0.90)));
        Assert.True(overlays.IsSelectOpen("mode"));

        // Dragging the handle DOWN past the dismiss threshold closes the sheet smoothly.
        ElementFrame expandedFrame = DescribeScene();
        ArrangedElement expHandle = Assert.Single(expandedFrame.Elements, e => e.Id == "sheet-handle-row");
        float ex = expHandle.Bounds.X + expHandle.Bounds.Width / 2f;
        float ey = expHandle.Bounds.Y + expHandle.Bounds.Height / 2f;
        overlays.Update(Touch(UiInputKind.PointerDown, expandedFrame, expHandle.Path, ex, ey, 1.0));
        overlays.Update(Touch(UiInputKind.PointerMoved, expandedFrame, expHandle.Path, ex, ey + 240f, 1.08));
        overlays.Update(Touch(UiInputKind.PointerUp, expandedFrame, expHandle.Path, ex, ey + 240f, 1.12));
        Assert.False(overlays.IsSelectOpen("mode"));
        Assert.True(overlays.NeedsFrames);

        for (double t = 1.14; t <= 2.0; t += 0.016)
        {
            overlays.Advance(t);
        }

        Assert.False(overlays.NeedsFrames);
    }
}
