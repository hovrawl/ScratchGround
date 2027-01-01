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
        Assert.Contains(tapped.Elements, e => e.Id == "bottom-bar-items" && e.Options.PaintAspects.Any(a => a is KitNavBarThumbAspect));

        for (double t = 0.12; t <= 1.2; t += 0.016)
        {
            navState.Advance(t);
        }

        Assert.False(navState.IsAnimating);
    }

    [Fact]
    public void NavBarState_VerticalDragTucksAndRevealsSubRow_AndPillGroupWrapsWithoutOverflow()
    {
        KitNavItem[] nested =
        [
            new("tab-combat", "Combat", "grp:combat", KitIcons.Sword)
            {
                SubItems =
                [
                    new("sub-ess", "Essences", "page:essences"),
                    new("sub-sk", "Skills", "page:skills"),
                    new("sub-pa", "Passives", "page:passives"),
                ],
            },
            new("tab-levels", "Levels", "grp:levels", KitIcons.Map),
        ];

        var navState = new KitNavBarState();
        ElementFrame open = Arrange(ui => KitNavBar.BottomBar(ui, "nav", nested, "grp:combat", Theme, state: navState, selectedSubAction: "page:essences", subMenuMode: KitNavSubMenuMode.Drawer));
        Assert.True(navState.IsSubRowOpen);
        ArrangedElement itemsRow = Assert.Single(open.Elements, e => e.Id == "nav-items");
        ArrangedElement drawerSub = Assert.Single(open.Elements, e => e.Id == "nav-sub-wrap");
        Assert.True(drawerSub.Bounds.Y >= itemsRow.Bounds.Bottom - 0.5f,
            $"Drawer sub-row should sit beneath primary tabs: sub.Y={drawerSub.Bounds.Y}, items.Bottom={itemsRow.Bounds.Bottom}");
        Assert.Contains(open.Elements, e => e.Id == "nav-sub");

        // Drag vertically DOWN on the nav bar to tuck the sub-row away.
        ArrangedElement bar = Assert.Single(open.Elements, e => e.Id == "nav");
        float cx = bar.Bounds.X + bar.Bounds.Width / 2f;
        float cy = itemsRow.Bounds.Y + itemsRow.Bounds.Height / 2f;
        navState.Update(Touch(UiInputKind.PointerDown, open, itemsRow.Path, cx, cy, 0.0), "nav", nested);
        Assert.True(navState.Update(Touch(UiInputKind.PointerMoved, open, bar.Path, cx, cy + 48f, 0.05), "nav", nested));
        Assert.True(navState.IsDraggingSubRow);
        Assert.True(navState.Update(Touch(UiInputKind.PointerUp, open, bar.Path, cx, cy + 48f, 0.10), "nav", nested));
        Assert.False(navState.IsSubRowOpen);

        // Drag vertically UP on the nav bar to reveal the sub-row again.
        navState.Update(Touch(UiInputKind.PointerDown, open, itemsRow.Path, cx, cy, 0.20), "nav", nested);
        Assert.True(navState.Update(Touch(UiInputKind.PointerMoved, open, bar.Path, cx, cy - 48f, 0.25), "nav", nested));
        Assert.True(navState.Update(Touch(UiInputKind.PointerUp, open, bar.Path, cx, cy - 48f, 0.30), "nav", nested));
        Assert.True(navState.IsSubRowOpen);

        // Popover mode overlays above the bar without pushing layout height, shows a chevron, and dismisses on outside tap.
        var popState = new KitNavBarState(subRowOpen: false);
        ElementFrame popClosed = Arrange(ui => KitNavBar.BottomBar(ui, "pnav", nested, "grp:combat", Theme, state: popState, selectedSubAction: "page:essences", subMenuMode: KitNavSubMenuMode.Popover));
        float closedHeight = Assert.Single(popClosed.Elements, e => e.Id == "pnav").Bounds.Height;
        Assert.DoesNotContain(popClosed.Elements, e => e.Id == "pnav-sub-wrap");

        popState.OpenSubRow();
        for (double t = 0.0; t <= 1.0; t += 0.016)
        {
            popState.Advance(t);
        }

        ElementFrame popOpen = Arrange(ui => KitNavBar.BottomBar(ui, "pnav", nested, "grp:combat", Theme, state: popState, selectedSubAction: "page:essences", subMenuMode: KitNavSubMenuMode.Popover));
        ArrangedElement popBar = Assert.Single(popOpen.Elements, e => e.Id == "pnav");
        ArrangedElement popSub = Assert.Single(popOpen.Elements, e => e.Id == "pnav-sub-wrap");
        Assert.Equal(closedHeight, popBar.Bounds.Height, precision: 1);
        Assert.NotNull(popSub.Options.Floating);
        Assert.True(popSub.Bounds.Bottom <= popBar.Bounds.Y + 0.5f,
            $"Popover sub-menu should float above the bar: sub.Bottom={popSub.Bounds.Bottom}, bar.Y={popBar.Bounds.Y}");

        // Tapping outside the popover and bar dismisses the popover overlay.
        Assert.True(popState.Update(Touch(UiInputKind.PointerDown, popOpen, null, 10f, popBar.Bounds.Bottom + 40f, 1.1), "pnav", nested));
        Assert.False(popState.IsSubRowOpen);

        // TopBar places the sub-menu inline to the right of primary groups with a right chevron.
        ElementFrame topFrame = Arrange(ui => KitNavBar.TopBar(ui, "tnav", nested, "grp:combat", Theme, selectedSubAction: "page:essences"), width: 1180, height: 800);
        ArrangedElement groups = Assert.Single(topFrame.Elements, e => e.Id == "tnav-groups");
        ArrangedElement chev = Assert.Single(topFrame.Elements, e => e.Id == "tnav-chevron");
        ArrangedElement topSub = Assert.Single(topFrame.Elements, e => e.Id == "tnav-sub");
        Assert.True(chev.Bounds.X >= groups.Bounds.Right - 0.5f);
        Assert.True(topSub.Bounds.X >= chev.Bounds.Right - 0.5f);

        // PillGroup wraps wide merchant tags onto multiple rows inside 340 DIPs with zero overflow.
        KitPillItem[] merchants =
        [
            new("Ashfall Reach", "m:0", Selected: true),
            new("Tidemarch", "m:1", Selected: true),
            new("The Pale Abbey", "m:2"),
            new("Duskwood", "m:3"),
        ];
        ElementFrame wrapped = Arrange(ui => KitButtons.PillGroup(ui, "merchants", merchants, 340f, Theme), width: 340, height: 300);
        Assert.Contains(wrapped.Elements, e => e.Id == "row-1");
        Assert.All(wrapped.Elements.Where(e => e.Id.StartsWith("pill-", StringComparison.Ordinal)),
            pill => Assert.True(pill.Bounds.Right <= 340.5f, $"Pill {pill.Id} overflowed: right={pill.Bounds.Right}"));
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

    [Fact]
    public void SelectBottomSheet_TouchDragOnOptionsScrollsInsteadOfSelecting_AndCleanTapSelectsOnRelease()
    {
        var overlays = new KitOverlays();
        var pointer = new KitPointer();
        KitSelectOption[] options = Enumerable.Range(0, 20)
            .Select(i => new KitSelectOption($"e{i}", $"Essence {i}"))
            .ToArray();

        ElementFrame DescribeScene() => Arrange(ui =>
        {
            KitSelect.Describe(ui, "essence", "e0", options, Theme, overlays, pointer, name: "Essence");
            overlays.Describe(ui, Theme, pointer);
        });

        // Open sheet via touch on compact phone width.
        ElementFrame rest = DescribeScene();
        ArrangedElement trigger = Assert.Single(rest.Elements, e => e.Id == "essence");
        UiInputEvent downTrigger = Touch(UiInputKind.PointerDown, rest, trigger.Path, trigger.Bounds.X + 8, trigger.Bounds.Y + 8, 0.0);
        pointer.Update(downTrigger);
        Assert.True(overlays.Update(downTrigger));
        Assert.True(overlays.IsSelectOpen("essence"));

        ElementFrame openFrame = DescribeScene();
        overlays.Measure(openFrame);

        // Touch on option 3 and drag UP to scroll: MUST NOT select option 3 on PointerDown or PointerUp!
        ArrangedElement opt3 = Assert.Single(openFrame.Elements, e => e.Id == "opt-3");
        float ox = opt3.Bounds.X + opt3.Bounds.Width / 2f;
        float oy = opt3.Bounds.Y + opt3.Bounds.Height / 2f;

        Assert.True(overlays.Update(Touch(UiInputKind.PointerDown, openFrame, opt3.Path, ox, oy, 0.10)));
        Assert.True(overlays.IsSelectOpen("essence"));
        Assert.Null(overlays.SelectedChoice);

        Assert.True(overlays.Update(Touch(UiInputKind.PointerMoved, openFrame, opt3.Path, ox, oy - 20f, 0.13)));
        Assert.True(overlays.Update(Touch(UiInputKind.PointerMoved, openFrame, opt3.Path, ox, oy - 100f, 0.16)));
        Assert.True(overlays.IsSelectOpen("essence"));
        Assert.Null(overlays.SelectedChoice);

        Assert.True(overlays.Update(Touch(UiInputKind.PointerUp, openFrame, opt3.Path, ox, oy - 100f, 0.20)));
        Assert.True(overlays.IsSelectOpen("essence"));
        Assert.Null(overlays.SelectedChoice);

        // Content actually scrolled upward (opt-3 moved up after re-arranging).
        ElementFrame scrolledFrame = DescribeScene();
        ArrangedElement opt3After = Assert.Single(scrolledFrame.Elements, e => e.Id == "opt-3");
        Assert.True(opt3After.Bounds.Y < opt3.Bounds.Y - 20f,
            $"Expected list to scroll upward: before Y={opt3.Bounds.Y}, after Y={opt3After.Bounds.Y}");

        // Clean tap (<10px movement) on option 5 selects it on PointerUp and closes the sheet.
        ArrangedElement opt5 = Assert.Single(scrolledFrame.Elements, e => e.Id == "opt-5");
        float tx = opt5.Bounds.X + opt5.Bounds.Width / 2f;
        float ty = opt5.Bounds.Y + opt5.Bounds.Height / 2f;

        Assert.True(overlays.Update(Touch(UiInputKind.PointerDown, scrolledFrame, opt5.Path, tx, ty, 0.50)));
        Assert.Null(overlays.SelectedChoice);
        Assert.True(overlays.IsSelectOpen("essence"));

        Assert.True(overlays.Update(Touch(UiInputKind.PointerUp, scrolledFrame, opt5.Path, tx + 2f, ty + 2f, 0.55)));
        Assert.Equal(new KitSelectChoice("essence", "e5"), overlays.SelectedChoice);
        Assert.False(overlays.IsSelectOpen("essence"));
    }
}
