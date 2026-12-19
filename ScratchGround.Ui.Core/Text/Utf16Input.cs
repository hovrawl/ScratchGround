namespace ScratchGround;

/// <summary>Assembles UTF-16 character messages without emitting unpaired surrogates.</summary>
/// <remarks>
/// Windows delivers characters outside the Basic Multilingual Plane (most emoji) as two WM_CHAR messages.
/// <see cref="TextEditor"/> uses one internally; use your own only when handling character input yourself.
/// </remarks>
public sealed class Utf16Input
{
    private char pendingHigh;

    /// <summary>Takes one UTF-16 code unit and returns the text it completes, if any.</summary>
    /// <param name="value">The code unit from a character message.</param>
    /// <returns>
    /// The character as a string, or a whole surrogate pair once its second half arrives; null for a first half
    /// (held until the next call) or for a second half with no first half (dropped).
    /// </returns>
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
