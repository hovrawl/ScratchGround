using System.Globalization;
using ScratchGround.Automation;

namespace ScratchGround.Testing;

/// <summary>Two pictures compared pixel by pixel.</summary>
/// <param name="Matches">Whether they are close enough.</param>
/// <param name="Summary">What differs, for a failure message.</param>
/// <param name="Image">A PNG with what differs in red over a faded copy, or null when they match or have different
/// sizes.</param>
internal sealed record PictureDifference(bool Matches, string Summary, byte[]? Image)
{
    internal static PictureDifference Between(byte[] expected, byte[] actual, PictureOptions options)
    {
        if (expected.AsSpan().SequenceEqual(actual))
        {
            return new PictureDifference(true, "nothing differs", null);
        }

        Png before = Png.Decode(expected), after = Png.Decode(actual);
        if (before.Width != after.Width || before.Height != after.Height)
        {
            return new PictureDifference(false,
                $"it is {after.Width}x{after.Height} pixels, not {before.Width}x{before.Height}", null);
        }

        byte[] shown = new byte[after.Rgba.Length];
        int different = 0, left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        for (int at = 0; at < shown.Length; at += 4)
        {
            if (IsFar(before.Rgba, after.Rgba, at, options.Tolerance))
            {
                int pixel = at / 4, x = pixel % after.Width, y = pixel / after.Width;
                (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
                different++;
                (shown[at], shown[at + 1], shown[at + 2]) = (230, 20, 20);
            }
            else
            {
                // A faded grey copy, so the red can be placed.
                int light = (after.Rgba[at] * 3 + after.Rgba[at + 1] * 6 + after.Rgba[at + 2]) / 10;
                shown[at] = shown[at + 1] = shown[at + 2] = (byte)(200 + light * 55 / 255);
            }

            shown[at + 3] = 255;
        }

        double share = different / (double)(after.Width * after.Height);
        return share <= options.AllowedShare
            ? new PictureDifference(true, "close enough", null)
            : new PictureDifference(false, string.Create(CultureInfo.InvariantCulture,
                $"{different} pixels differ ({share * 100:0.###}%), between {left},{top} and {right},{bottom}"),
                new Png(after.Width, after.Height, shown).Encode());
    }

    private static bool IsFar(byte[] a, byte[] b, int at, int tolerance)
    {
        for (int channel = 0; channel < 4; channel++)
        {
            if (Math.Abs(a[at + channel] - b[at + channel]) > tolerance)
            {
                return true;
            }
        }

        return false;
    }
}
