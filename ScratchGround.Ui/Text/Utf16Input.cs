namespace ScratchGround;

/// <summary>Assembles UTF-16 character messages without emitting unpaired surrogates.</summary>
public sealed class Utf16Input
{
    private char pendingHigh;

    public string? Push(char value)
    {
        if (char.IsHighSurrogate(value))
        {
            pendingHigh = value;
            return null;
        }

        char high = pendingHigh;
        pendingHigh = '\0';

        if (char.IsLowSurrogate(value))
        {
            return high != '\0' ? new string([high, value]) : null;
        }

        return value.ToString();
    }

    /// <summary>Drops an incomplete pair when the input target or editing context changes.</summary>
    public void Reset()
    {
        pendingHigh = '\0';
    }
}
