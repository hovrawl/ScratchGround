using ScratchGround.Browser.Ladybird.Native;

namespace ScratchGround.Browser.Ladybird;

public sealed record LaunchOptions(
    string StartUrl,
    int WidthDips,
    int HeightDips,
    string? BridgeDllPath,
    string? LadybirdBinDir,
    bool TemporaryProfile)
{
    public const string DefaultUrl = "https://example.com";
    public const int DefaultWidthDips = 1280;
    public const int DefaultHeightDips = 820;

    public static LaunchOptions Parse(string[] args)
    {
        string? url = null;
        int width = DefaultWidthDips;
        int height = DefaultHeightDips;
        string? bridgeDll = null;
        string? ladybirdBin = null;
        bool temporaryProfile = false;

        foreach (string arg in args)
        {
            if (arg.StartsWith("--width=", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(arg["--width=".Length..], out int parsedW) && parsedW >= 320)
            {
                width = parsedW;
            }
            else if (arg.StartsWith("--height=", StringComparison.OrdinalIgnoreCase) &&
                     int.TryParse(arg["--height=".Length..], out int parsedH) && parsedH >= 240)
            {
                height = parsedH;
            }
            else if (arg.StartsWith("--bridge-dll=", StringComparison.OrdinalIgnoreCase))
            {
                bridgeDll = arg["--bridge-dll=".Length..].Trim('"');
            }
            else if (arg.StartsWith("--ladybird-bin=", StringComparison.OrdinalIgnoreCase))
            {
                ladybirdBin = arg["--ladybird-bin=".Length..].Trim('"');
            }
            else if (string.Equals(arg, "--temp-profile", StringComparison.OrdinalIgnoreCase))
            {
                temporaryProfile = true;
            }
            else if (!arg.StartsWith("--", StringComparison.Ordinal) && url is null)
            {
                url = arg;
            }
        }

        return new LaunchOptions(
            LadybirdInputMapper.NormalizeUrl(url ?? DefaultUrl),
            width,
            height,
            bridgeDll,
            ladybirdBin,
            temporaryProfile);
    }
}
