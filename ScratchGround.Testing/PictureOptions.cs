namespace ScratchGround.Testing;

/// <summary>How far a picture may be from the one kept beside the test and still match.</summary>
/// <param name="Tolerance">How much a pixel's red, green, blue or alpha may differ, from 0 to 255, before the pixel
/// counts as different.</param>
/// <param name="AllowedShare">How much of the picture may be different, from 0 to 1.</param>
public sealed record PictureOptions(int Tolerance = 12, double AllowedShare = 0.0005)
{
    /// <summary>Room for a stray edge pixel, not for a moved label.</summary>
    public static PictureOptions Default { get; } = new();
}

/// <summary>The pictures behind a failed comparison, for the report.</summary>
internal sealed record PictureFailure(string Set, string Name, byte[]? Expected, byte[] Actual, byte[]? Difference);
