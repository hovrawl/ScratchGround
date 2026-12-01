using ScratchGround;

namespace ScratchGround.Tests;

public class HotKeyChordTests
{
    private const int Space = 0x20;
    private const int OtherKey = 0x41;

    private static ChordTracker WinSpace() => new(ChordModifiers.Win, Space);

    [Fact]
    public void ThePressWithExactlyTheRequiredModifiersTriggersAndIsSwallowed()
    {
        KeyDecision decision = WinSpace().OnKey(Space, true, ChordModifiers.Win);

        Assert.True(decision.Trigger);
        Assert.True(decision.Swallow);
    }

    [Fact]
    public void AChordWithTheWindowsKeyAsksForTheStartMenuToBeMasked()
    {
        Assert.True(WinSpace().OnKey(Space, true, ChordModifiers.Win).MaskStartMenu);
    }

    [Fact]
    public void AChordWithoutTheWindowsKeyDoesNotMask()
    {
        var tracker = new ChordTracker(ChordModifiers.Control | ChordModifiers.Alt, Space);

        KeyDecision decision = tracker.OnKey(Space, true, ChordModifiers.Control | ChordModifiers.Alt);

        Assert.True(decision.Trigger);
        Assert.False(decision.MaskStartMenu);
    }

    [Fact]
    public void AutoRepeatIsSwallowedButDoesNotTriggerAgain()
    {
        ChordTracker tracker = WinSpace();
        tracker.OnKey(Space, true, ChordModifiers.Win);

        KeyDecision repeat = tracker.OnKey(Space, true, ChordModifiers.Win);

        Assert.True(repeat.Swallow);
        Assert.False(repeat.Trigger);
        Assert.False(repeat.MaskStartMenu);
    }

    [Fact]
    public void TheReleaseOfATakenChordIsSwallowedEvenIfTheModifiersWereReleasedFirst()
    {
        ChordTracker tracker = WinSpace();
        tracker.OnKey(Space, true, ChordModifiers.Win);

        KeyDecision release = tracker.OnKey(Space, false, ChordModifiers.None);

        Assert.True(release.Swallow);
        Assert.False(release.Trigger);
    }

    [Fact]
    public void TheChordCanTriggerAgainAfterItIsReleased()
    {
        ChordTracker tracker = WinSpace();
        tracker.OnKey(Space, true, ChordModifiers.Win);
        tracker.OnKey(Space, false, ChordModifiers.Win);

        Assert.True(tracker.OnKey(Space, true, ChordModifiers.Win).Trigger);
    }

    [Theory]
    [InlineData(ChordModifiers.None)]
    [InlineData(ChordModifiers.Win | ChordModifiers.Shift)]
    [InlineData(ChordModifiers.Control)]
    public void WrongModifiersPassTheKeyThrough(ChordModifiers held)
    {
        KeyDecision decision = WinSpace().OnKey(Space, true, held);

        Assert.Equal(default, decision);
    }

    [Fact]
    public void TheTriggerReleaseWithoutATakenPressPassesThrough()
    {
        // For example Space was pressed before Win, so the chord was never taken.
        ChordTracker tracker = WinSpace();
        tracker.OnKey(Space, true, ChordModifiers.None);

        Assert.Equal(default, tracker.OnKey(Space, false, ChordModifiers.None));
    }

    [Fact]
    public void OtherKeysAndModifierKeysAreNeverSwallowed()
    {
        ChordTracker tracker = WinSpace();

        Assert.Equal(default, tracker.OnKey(OtherKey, true, ChordModifiers.Win));
        Assert.Equal(default, tracker.OnKey(OtherKey, false, ChordModifiers.Win));
        Assert.Equal(default, tracker.OnKey(0x5B, true, ChordModifiers.Win)); // left Windows key
        Assert.Equal(default, tracker.OnKey(0x5B, false, ChordModifiers.None));
    }

    [Fact]
    public void OtherKeysDuringATakenChordDoNotDisturbIt()
    {
        ChordTracker tracker = WinSpace();
        tracker.OnKey(Space, true, ChordModifiers.Win);

        Assert.Equal(default, tracker.OnKey(OtherKey, true, ChordModifiers.Win));
        Assert.True(tracker.OnKey(Space, false, ChordModifiers.Win).Swallow);
    }
}
