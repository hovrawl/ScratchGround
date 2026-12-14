namespace ScratchGround.Emoter.Windows;

[Flags]
internal enum HookModifiers
{
    None = 0,
    Win = 1 << 0,
    Control = 1 << 1,
    Alt = 1 << 2,
    Shift = 1 << 3
}

internal readonly record struct ChordDecision(
    bool Swallow,
    bool Trigger,
    bool MaskStartMenu)
{
    public static ChordDecision PassThrough => default;
}

internal sealed class ChordState
{
    public const int VkOem1 = 0xBA;      // ';' on US keyboard
    public const int VkOemPeriod = 0xBE; // '.' on US keyboard

    private int activeSwallowedKey;

    public static bool IsEmojiTriggerKey(int virtualKey) =>
        virtualKey is VkOemPeriod or VkOem1;

    public ChordDecision OnKey(int virtualKey, bool isDown, HookModifiers heldModifiers, bool isInjected)
    {
        if (isInjected)
        {
            return ChordDecision.PassThrough;
        }

        if (!IsEmojiTriggerKey(virtualKey))
        {
            return ChordDecision.PassThrough;
        }

        if (isDown)
        {
            if (activeSwallowedKey == virtualKey)
            {
                // Swallow auto-repeat while the trigger key stays held without double-toggling.
                return new ChordDecision(Swallow: true, Trigger: false, MaskStartMenu: false);
            }

            if (heldModifiers == HookModifiers.Win)
            {
                activeSwallowedKey = virtualKey;
                return new ChordDecision(Swallow: true, Trigger: true, MaskStartMenu: true);
            }

            return ChordDecision.PassThrough;
        }

        if (activeSwallowedKey == virtualKey)
        {
            activeSwallowedKey = 0;
            return new ChordDecision(Swallow: true, Trigger: false, MaskStartMenu: false);
        }

        return ChordDecision.PassThrough;
    }

    public void Reset() => activeSwallowedKey = 0;
}
