namespace ScratchGround;

[Flags]
public enum ChordModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Win = 8
}

/// <summary>What a keyboard hook should do with one key event.</summary>
/// <param name="Swallow">Keep the event from reaching the rest of the system.</param>
/// <param name="Trigger">The chord was just pressed (once per press, not per auto-repeat).</param>
/// <param name="MaskStartMenu">
/// Inject a harmless key press now: the chord includes the Windows key, and releasing it with no other
/// key seen in between would open the Start menu, because the swallowed trigger key never reached it.
/// </param>
public readonly record struct KeyDecision(bool Swallow, bool Trigger, bool MaskStartMenu);

/// <summary>
/// Decides which key events make up a hotkey chord (modifiers plus one trigger key). A pure state
/// machine: native code reports each key event and which modifiers are held, and acts on the decision.
/// Modifier events are never swallowed. The trigger key is swallowed on press (including auto-repeat)
/// and on release, only when exactly the required modifiers are held when it goes down.
/// </summary>
public sealed class ChordTracker(ChordModifiers required, int triggerKey)
{
    private bool triggerHeld;

    /// <param name="held">The modifiers held right now. Only consulted for the trigger key's press.</param>
    public KeyDecision OnKey(int virtualKey, bool isDown, ChordModifiers held)
    {
        if (virtualKey != triggerKey)
        {
            return default;
        }

        if (isDown)
        {
            if (triggerHeld)
            {
                // Auto-repeat of a chord we already took: swallow it, do not trigger again.
                return new KeyDecision(true, false, false);
            }

            if (held != required)
            {
                return default;
            }

            triggerHeld = true;
            return new KeyDecision(true, true, required.HasFlag(ChordModifiers.Win));
        }

        if (!triggerHeld)
        {
            return default;
        }

        triggerHeld = false;
        return new KeyDecision(true, false, false);
    }
}
