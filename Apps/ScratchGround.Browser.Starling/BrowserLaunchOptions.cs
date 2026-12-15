namespace ScratchGround.Browser.Starling;

public enum BrowserSessionMode
{
    Browser,
    Minimal
}

public sealed record BrowserLaunchOptions(
    BrowserSessionMode Mode,
    string? InitialUrl,
    float WidthDips = 1280f,
    float HeightDips = 800f,
    bool Verbose = false)
{
    public const string DefaultBrowserUrl = "https://example.com/";
    public const float MinWindowDips = 320f;
    public const float MaxWindowDips = 4096f;

    public static BrowserLaunchOptions Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        var mode = BrowserSessionMode.Browser;
        string? initialUrl = null;
        float width = 1280f;
        float height = 800f;
        bool verbose = false;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (string.IsNullOrWhiteSpace(arg))
            {
                continue;
            }

            if (arg.Equals("--minimal", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("--single", StringComparison.OrdinalIgnoreCase))
            {
                mode = BrowserSessionMode.Minimal;
                continue;
            }

            if (arg.Equals("--browser", StringComparison.OrdinalIgnoreCase))
            {
                mode = BrowserSessionMode.Browser;
                continue;
            }

            if (arg.Equals("--verbose", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("-v", StringComparison.OrdinalIgnoreCase))
            {
                verbose = true;
                continue;
            }

            if (TryGetOptionValue(args, ref i, "--mode", out string? modeValue))
            {
                if (modeValue.Equals("minimal", StringComparison.OrdinalIgnoreCase) ||
                    modeValue.Equals("single", StringComparison.OrdinalIgnoreCase))
                {
                    mode = BrowserSessionMode.Minimal;
                }
                else if (modeValue.Equals("browser", StringComparison.OrdinalIgnoreCase))
                {
                    mode = BrowserSessionMode.Browser;
                }

                continue;
            }

            if (TryGetOptionValue(args, ref i, "--url", out string? urlValue))
            {
                if (!string.IsNullOrWhiteSpace(urlValue))
                {
                    initialUrl = urlValue.Trim();
                }

                continue;
            }

            if (TryGetOptionValue(args, ref i, "--width", out string? widthValue) &&
                float.TryParse(widthValue, out float parsedWidth))
            {
                width = Math.Clamp(parsedWidth, MinWindowDips, MaxWindowDips);
                continue;
            }

            if (TryGetOptionValue(args, ref i, "--height", out string? heightValue) &&
                float.TryParse(heightValue, out float parsedHeight))
            {
                height = Math.Clamp(parsedHeight, MinWindowDips, MaxWindowDips);
                continue;
            }

            if (!arg.StartsWith("--", StringComparison.Ordinal) && initialUrl is null)
            {
                initialUrl = arg.Trim();
            }
        }

        return new BrowserLaunchOptions(mode, initialUrl, width, height, verbose);
    }

    public string ResolveStartUrl()
    {
        return string.IsNullOrWhiteSpace(InitialUrl)
            ? DefaultBrowserUrl
            : NormalizeUrl(InitialUrl);
    }

    public static string NormalizeUrl(string input)
    {
        string trimmed = input.Trim();
        if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("file://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("about:", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        return "https://" + trimmed;
    }

    private static bool TryGetOptionValue(string[] args, ref int index, string optionName, out string value)
    {
        string current = args[index];
        string prefix = optionName + "=";
        if (current.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            value = current[prefix.Length..];
            return true;
        }

        if (current.Equals(optionName, StringComparison.OrdinalIgnoreCase) && index + 1 < args.Length)
        {
            index++;
            value = args[index];
            return true;
        }

        value = string.Empty;
        return false;
    }
}
