using ScratchGround;
using ScratchGround.Kit;

namespace ScratchGround.Tests.Kit;

public class KitControlTests
{
    private static readonly KitTheme Theme = KitThemes.Light;

    private static ElementFrame Arrange(Action<UiBuilder> describe, float width = 400, float height = 300)
    {
        using var layout = new UiLayout(new ApproximateTextMeasurer(), new KitAspectRenderer());
        var ui = new UiBuilder();
        using (ui.OpenElement("root", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Gap: 4) { Width = ElementSize.Grow, Height = ElementSize.Grow },
               }))
        {
            describe(ui);
        }

        return layout.Arrange(ui, width, height);
    }

    private static UiInputEvent At(ElementFrame frame, string id, UiInputKind kind, double time = 0,
        UiPointerKind pointer = UiPointerKind.Mouse)
    {
        ArrangedElement element = frame.Elements.First(e => e.Id == id);
        return new UiInputEvent(kind, frame, element.Path, null, element.Bounds.X + 1, element.Bounds.Y + 1, time,
            PointerKind: pointer);
    }

    private static ArrangedElement Find(ElementFrame frame, string id) => frame.Elements.First(e => e.Id == id);

    [Fact]
    public void APointerTracksHoverAndPressByAction()
    {
        ElementFrame frame = Arrange(ui => KitButtons.Describe(ui, "save", new KitButton("save") { Label = "Save" }, Theme));
        var pointer = new KitPointer();

        Assert.True(pointer.Update(At(frame, "save", UiInputKind.PointerMoved)));
        Assert.Equal("save", pointer.HoveredAction);
        Assert.Equal(Theme.Hover, pointer.LayerFor("save", Theme));
        Assert.False(pointer.Update(At(frame, "save", UiInputKind.PointerMoved)));

        Assert.True(pointer.Update(At(frame, "save", UiInputKind.PointerDown)));
        Assert.Equal(Theme.Press, pointer.LayerFor("save", Theme));
        Assert.Null(pointer.LayerFor("other", Theme));

        Assert.True(pointer.Update(At(frame, "save", UiInputKind.PointerUp)));
        Assert.Null(pointer.PressedAction);
        Assert.Equal("save", pointer.HoveredAction);

        Assert.True(pointer.Update(new UiInputEvent(UiInputKind.PointerLeft, frame, null, null, -1, -1, 0)));
        Assert.Null(pointer.HoveredAction);
        Assert.False(pointer.Update(new UiInputEvent(UiInputKind.KeyDown, frame, null, UiKey.Enter, -1, -1, 0)));
    }

    [Fact]
    public void AFingerShowsNoHoverAndItsTapFlashesUntilAdvancePassesIt()
    {
        ElementFrame frame = Arrange(ui => KitButtons.Describe(ui, "save", new KitButton("save") { Label = "Save" }, Theme));
        var pointer = new KitPointer();

        pointer.Update(At(frame, "save", UiInputKind.PointerMoved, pointer: UiPointerKind.Touch));
        Assert.Null(pointer.HoveredAction);
        Assert.True(pointer.IsTouch);

        pointer.Update(At(frame, "save", UiInputKind.PointerDown, 1.0, UiPointerKind.Touch));
        pointer.Update(At(frame, "save", UiInputKind.PointerUp, 1.1, UiPointerKind.Touch));
        Assert.True(pointer.IsFlashing);
        Assert.Equal(Theme.Press, pointer.LayerFor("save", Theme));

        Assert.False(pointer.Advance(1.1 + KitPointer.FlashSeconds / 2));
        Assert.True(pointer.Advance(1.1 + KitPointer.FlashSeconds));
        Assert.Null(pointer.PressedAction);
        Assert.False(pointer.IsFlashing);
    }

    [Fact]
    public void ALabelledButtonFitsItsContentAndAnIconButtonIsSquare()
    {
        ElementFrame frame = Arrange(ui =>
        {
            KitButtons.Describe(ui, "add", new KitButton("add") { Label = "Add book", Icon = KitIcons.Plus, Kind = KitButtonKind.Accent }, Theme);
            KitButtons.Describe(ui, "close", new KitButton("close") { Icon = KitIcons.Close, Kind = KitButtonKind.Quiet }, Theme);
        });

        ArrangedElement add = Find(frame, "add");
        Assert.Equal(Theme.ControlHeight, add.Bounds.Height);
        Assert.True(add.Bounds.Width > Theme.ControlHeight);
        Assert.Equal(Theme.Accent, add.Options.Background!.Value.Color);
        Assert.Equal("add", add.Options.Interaction!.Value.Action);
        ArrangedElement label = frame.Elements.First(e => e.Id == "label" && e.Path.StartsWith(add.Path, StringComparison.Ordinal));
        Assert.Equal(Theme.OnAccent, label.Options.Text!.Value.Color);

        ArrangedElement close = Find(frame, "close");
        Assert.Equal(close.Bounds.Height, close.Bounds.Width);
        Assert.Null(close.Options.Border);
        Assert.Contains(frame.Commands, command => command is PathCommand);
    }

    [Fact]
    public void ADisabledButtonSendsNothingAndTouchMakesButtonsTaller()
    {
        var pointer = new KitPointer();
        ElementFrame first = Arrange(ui => KitButtons.Describe(ui, "go", new KitButton("go") { Label = "Go" }, Theme, pointer));
        pointer.Update(At(first, "go", UiInputKind.PointerDown, pointer: UiPointerKind.Touch));

        ElementFrame frame = Arrange(ui =>
        {
            KitButtons.Describe(ui, "go", new KitButton("go") { Label = "Go" }, Theme, pointer);
            KitButtons.Describe(ui, "off", new KitButton("off") { Label = "Off", Enabled = false }, Theme, pointer);
        });

        Assert.Equal(Theme.TouchControlHeight, Find(frame, "go").Bounds.Height);
        Assert.Null(Find(frame, "off").Options.Interaction);
        Assert.Contains(Find(frame, "go").Options.PaintAspects, aspect => aspect is KitLayerAspect layer && layer.Color == Theme.Press);
        Assert.Contains(frame.Commands, command => command is RoundedRectangleCommand { Color: var color } && color == Theme.Press);
    }

    [Fact]
    public void ASegmentedChoiceDrawsOnlyTheChosenThumbInAUnifiedTrack()
    {
        ElementFrame frame = Arrange(ui => KitButtons.Segmented(ui, "theme",
            [new KitSegment("Light", "theme:light"), new KitSegment("Dark", "theme:dark"), new KitSegment("System", "theme:system")],
            "theme:dark", Theme));

        Assert.Equal(Theme.Panel, Find(frame, "theme").Options.Background!.Value.Color);
        Assert.Null(Find(frame, "option-0").Options.Background);
        Assert.Equal(Theme.Card, Find(frame, "option-1").Options.Background!.Value.Color);
        Assert.Equal("theme:system", Find(frame, "option-2").Options.Interaction!.Value.Action);
    }

    [Fact]
    public void NoticesKeepTheNewestThreeAndRestartARepeatedText()
    {
        var notices = new KitNotices();
        Assert.False(notices.Notify("  "));
        notices.Notify("one");
        notices.Notify("two");
        notices.Notify("three");
        notices.Notify("one");
        notices.Notify("four");

        Assert.Equal(["three", "one", "four"], notices.Showing.Select(n => n.Text));
        Assert.True(notices.NeedsFrames);
    }

    [Fact]
    public void NoticesFadeInAndOutAndAnErrorStaysLonger()
    {
        var notices = new KitNotices();
        notices.Notify("Saved");
        notices.Notify("Failed", KitNoticeKind.Error);
        int saved = notices.Showing[0].Id, failed = notices.Showing[1].Id;

        notices.Advance(10);
        Assert.Equal(0f, notices.Opacity(saved));
        notices.Advance(10 + KitNotices.FadeSeconds / 2);
        Assert.Equal(0.5f, notices.Opacity(saved), 3);
        notices.Advance(12);
        Assert.Equal(1f, notices.Opacity(saved));

        Assert.True(notices.Advance(10 + KitNotices.Seconds));
        Assert.Equal(["Failed"], notices.Showing.Select(n => n.Text));
        Assert.False(notices.Advance(10 + KitNotices.Seconds + 1));
        Assert.True(notices.Advance(10 + KitNotices.ErrorSeconds));
        Assert.False(notices.NeedsFrames);
        Assert.Equal(0f, notices.Opacity(failed));
    }

    [Fact]
    public void ATapDismissesANoticeAndOtherActionsPassThrough()
    {
        var notices = new KitNotices();
        notices.Notify("Saved");
        int id = notices.Showing[0].Id;

        Assert.False(notices.TryHandle("save"));
        Assert.False(notices.TryHandle(null));
        Assert.True(notices.TryHandle(KitNotices.DismissAction + id));
        Assert.Empty(notices.Showing);
        Assert.True(notices.TryHandle(KitNotices.DismissAction + "gone"));
    }

    [Fact]
    public void NoticesFloatInTheirCornerWithoutTakingThePointerAndErrorsUseTheDangerColours()
    {
        var notices = new KitNotices { Placement = KitNoticePlacement.BottomRight };
        notices.Notify("Saved", KitNoticeKind.Success);
        notices.Notify("Failed", KitNoticeKind.Error);
        ElementFrame frame = Arrange(ui => notices.Describe(ui, Theme, 400, inset: 20));

        ArrangedElement group = Find(frame, "kit-notices");
        Assert.False(group.Options.Floating!.Value.CapturesPointer);
        Assert.Equal(ElementAnchor.RightBottom, group.Options.Floating!.Value.ElementPoint);
        Assert.Equal(-20, group.Options.Floating!.Value.OffsetY);
        Assert.True(group.Bounds.Right <= 400 - 12 + 0.5f && group.Bounds.Bottom <= 300 - 20 + 0.5f);

        ArrangedElement error = Find(frame, "notice-" + notices.Showing[1].Id);
        Assert.Equal(Theme.Danger, error.Options.Background!.Value.Color);
        Assert.StartsWith(KitNotices.DismissAction, error.Options.Interaction!.Value.Action);
    }

    [Fact]
    public void TheLoaderCoversTheWindowAndTurnsItsSpinner()
    {
        ElementFrame frame = Arrange(ui => KitLoader.Describe(ui, Theme, "Opening…", KitLoader.TurnSeconds * 2.25, 400));

        ArrangedElement scrim = Find(frame, "kit-loader");
        Assert.True(scrim.Options.Floating!.Value.CapturesPointer);
        Assert.Equal(new DrawRect(0, 0, 400, 300), scrim.Bounds);
        KitSpinnerAspect spinner = Assert.IsType<KitSpinnerAspect>(Assert.Single(Find(frame, "spinner").Options.PaintAspects));
        Assert.Equal(0.25f, spinner.Turn, 3);
        Assert.Contains(frame.Commands, command => command is PathCommand { Stroke: var stroke } && stroke == Theme.Progress);
        Assert.Contains(frame.Commands, command => command is EllipseCommand { Stroke: var stroke } && stroke == Theme.PanelBorder);
    }

    [Fact]
    public void ADialogCentresItsCardInWhatTheKeyboardLeaves()
    {
        ElementFrame frame = Arrange(ui =>
        {
            using (KitDialog.Open(ui, Theme, width: 440, viewWidth: 400, bottomInset: 100))
            {
                KitText.Paragraph(ui, "heading", "Remove the book?", Theme.Type.Heading, Theme.Foreground);
                using (KitDialog.OpenButtons(ui))
                {
                    KitText.Spacer(ui);
                    KitButtons.Describe(ui, "remove", new KitButton("remove") { Label = "Remove", Kind = KitButtonKind.Danger }, Theme);
                }
            }
        });

        ArrangedElement scrim = Find(frame, "kit-dialog");
        ArrangedElement card = frame.Elements.First(e => e.Id == "card" && e.Path.StartsWith(scrim.Path, StringComparison.Ordinal));
        Assert.Equal(368, card.Bounds.Width);
        Assert.Equal((16 + (300 - 116)) / 2f, card.Bounds.Y + card.Bounds.Height / 2, 1);
        ArrangedElement remove = Find(frame, "remove");
        Assert.True(remove.Bounds.Right <= card.Bounds.Right - 20 + 0.5f);
        Assert.StartsWith(card.Path, remove.Path, StringComparison.Ordinal);
    }
}
