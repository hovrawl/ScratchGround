namespace ScratchGround.Browser.Ladybird.Native;

public readonly record struct LadybirdRuntimeConfig(
    string BridgeDllPath,
    string LadybirdBinDir);

public static class LadybirdRuntimePaths
{
    public static LadybirdRuntimeConfig Resolve(
        string? explicitBridgeDllPath = null,
        string? explicitLadybirdBinDir = null,
        string? searchStartDirectory = null)
    {
        string startDir = string.IsNullOrWhiteSpace(searchStartDirectory)
            ? AppContext.BaseDirectory
            : Path.GetFullPath(searchStartDirectory);

        string? bridgePath = ResolveBridgeDll(explicitBridgeDllPath, startDir);
        if (string.IsNullOrWhiteSpace(bridgePath) || !File.Exists(bridgePath))
        {
            throw new FileNotFoundException(
                "Could not locate ladybird_bridge.dll. Build native\\ladybird-bridge first or pass --bridge-dll=<path> / set LADYBIRD_BRIDGE_DLL.",
                bridgePath ?? "ladybird_bridge.dll");
        }

        string? binDir = ResolveLadybirdBinDir(explicitLadybirdBinDir, startDir);
        if (string.IsNullOrWhiteSpace(binDir) || !Directory.Exists(binDir))
        {
            throw new DirectoryNotFoundException(
                "Could not locate Ladybird's bin directory (containing ladybird-render.exe and lagom-*.dll). Build ladybird first or pass --ladybird-bin=<path> / set LADYBIRD_BIN_DIR.");
        }

        return new LadybirdRuntimeConfig(
            Path.GetFullPath(bridgePath),
            Path.GetFullPath(binDir));
    }

    public static bool TryResolve(
        out LadybirdRuntimeConfig config,
        string? explicitBridgeDllPath = null,
        string? explicitLadybirdBinDir = null,
        string? searchStartDirectory = null)
    {
        try
        {
            config = Resolve(explicitBridgeDllPath, explicitLadybirdBinDir, searchStartDirectory);
            return true;
        }
        catch
        {
            config = default;
            return false;
        }
    }

    private static string? ResolveBridgeDll(string? explicitPath, string startDir)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            return Path.GetFullPath(explicitPath);
        }

        string? envPath = Environment.GetEnvironmentVariable("LADYBIRD_BRIDGE_DLL");
        if (!string.IsNullOrWhiteSpace(envPath) && File.Exists(envPath))
        {
            return Path.GetFullPath(envPath);
        }

        string adjacent = Path.Combine(startDir, "ladybird_bridge.dll");
        if (File.Exists(adjacent))
        {
            return adjacent;
        }

        return WalkUpForFile(startDir, Path.Combine("native", "ladybird-bridge", "build", "ladybird_bridge.dll"))
            ?? WalkUpForFile(Environment.CurrentDirectory, Path.Combine("native", "ladybird-bridge", "build", "ladybird_bridge.dll"));
    }

    private static string? ResolveLadybirdBinDir(string? explicitDir, string startDir)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir))
        {
            return Path.GetFullPath(explicitDir);
        }

        string? envDir = Environment.GetEnvironmentVariable("LADYBIRD_BIN_DIR");
        if (!string.IsNullOrWhiteSpace(envDir) && Directory.Exists(envDir))
        {
            return Path.GetFullPath(envDir);
        }

        return WalkUpForDirectoryWithFile(startDir, Path.Combine("ladybird", "Build", "release", "bin"), "lagom-webview.dll")
            ?? WalkUpForDirectoryWithFile(Environment.CurrentDirectory, Path.Combine("ladybird", "Build", "release", "bin"), "lagom-webview.dll");
    }

    private static string? WalkUpForFile(string startDir, string relativePath)
    {
        var dir = new DirectoryInfo(Path.GetFullPath(startDir));
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, relativePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        return null;
    }

    private static string? WalkUpForDirectoryWithFile(string startDir, string relativeDir, string markerFile)
    {
        var dir = new DirectoryInfo(Path.GetFullPath(startDir));
        while (dir is not null)
        {
            string candidateDir = Path.Combine(dir.FullName, relativeDir);
            if (File.Exists(Path.Combine(candidateDir, markerFile)))
            {
                return candidateDir;
            }

            dir = dir.Parent;
        }

        return null;
    }
}
