using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Execution;
using Microsoft.Build.Framework;
using Microsoft.Build.Logging;

namespace IpadCompile;

/// <summary>
/// Restores and builds a project with MSBuild as a library: no dotnet, no compiler server, no second program. The
/// SDK is a folder of files (pack-sdk.sh says which), and its tasks are loaded from there like any other assembly.
/// </summary>
public static class VendoredBuild
{
    internal static string Sdk { get; private set; } = "";

    /// <param name="sdk">The folder with Microsoft.Build.dll in it, under a folder laid out as an installed .NET.</param>
    /// <param name="project">The project to build.</param>
    /// <param name="edit">A source file of it, which gets a comment for the last build.</param>
    public static void Measure(string sdk, string project, string edit, Action<string> say)
    {
        Sdk = sdk;
        string temporary = Path.Combine(Path.GetTempPath(), "msbuild");
        foreach ((string name, string value) in new (string, string)[]
                 {
                     ("MSBUILD_EXE_PATH", Path.Combine(sdk, "MSBuild.dll")), ("MSBuildExtensionsPath", sdk + "/"),
                     ("MSBuildSDKsPath", Path.Combine(sdk, "Sdks")), ("NUGET_PACKAGES", Path.Combine(temporary, "packages")),
                     ("NUGET_HTTP_CACHE_PATH", Path.Combine(temporary, "http")), ("DOTNET_CLI_HOME", temporary),
                 })
        {
            Environment.SetEnvironmentVariable(name, value);
        }

        AssemblyLoadContext.Default.Resolving += (context, name) =>
            new[] { "", "Roslyn" }.Select(folder => Path.Combine(sdk, folder, name.Name + ".dll")).Where(File.Exists).Select(context.LoadFromAssemblyPath).FirstOrDefault();

        // MSBuild swallows what keeps it from loading a task in this process, then looks for a helper program instead.
        var seen = new HashSet<string>();
        AppDomain.CurrentDomain.FirstChanceException += (_, thrown) =>
        {
            if (thrown.Exception is IOException or BadImageFormatException or TypeLoadException or NotSupportedException or MissingMemberException
                && new StackTrace().ToString().Contains("TypeLoader") && seen.Add(thrown.Exception.Message))
            {
                say($"  while loading a task: {thrown.Exception.GetType().Name}: {thrown.Exception.Message}");
            }
        };

        string targets = Path.Combine(temporary, "in-process.targets");
        Directory.CreateDirectory(temporary);
        File.WriteAllText(targets, $"""<Project><UsingTask TaskName="Csc" AssemblyName="{typeof(Csc).Assembly.GetName().Name}" Override="true" /></Project>""");
        var properties = new Dictionary<string, string>
        {
            ["Configuration"] = "Release", ["UseSharedCompilation"] = "false", ["UseAppHost"] = "false", ["NuGetAudit"] = "false",
            ["DisableTransitiveFrameworkReferenceDownloads"] = "true", ["Utf8Output"] = "false", // iOS has no console to set that on
            ["CustomAfterMicrosoftCommonTargets"] = targets,
        };

        Build("restore", "Restore");
        Build("first build", "Build");
        Build("nothing changed", "Build");
        string text = File.ReadAllText(edit);
        File.WriteAllText(edit, text + "\n// edited\n");
        Build("one file changed", "Build");
        File.WriteAllText(edit, text);

        void Build(string what, string target)
        {
            var clock = Stopwatch.StartNew();
            using var projects = new ProjectCollection(properties);
            var logger = new ConsoleLogger(LoggerVerbosity.Quiet, line => say(line.TrimEnd()), _ => { }, () => { });
            var parameters = new BuildParameters(projects) { MaxNodeCount = 1, EnableNodeReuse = false, Loggers = [logger] };
            var given = new Dictionary<string, string?>(properties.Select(p => KeyValuePair.Create(p.Key, (string?)p.Value)));
            if (target == "Restore")
            {
                given["MSBuildRestoreSessionId"] = Guid.NewGuid().ToString();
            }

            BuildResult result = BuildManager.DefaultBuildManager.Build(parameters, new BuildRequestData(project, given, null, [target], null));
            say($"msbuild, {what}: {result.OverallResult} in {clock.ElapsedMilliseconds} ms {result.Exception}");
        }
    }
}

/// <summary>The SDK's own compile task, except that where it would start the compiler it calls it.</summary>
public sealed class Csc : Microsoft.CodeAnalysis.BuildTasks.Csc
{
    private static readonly Compiler compiler = new();

    protected override int ExecuteTool(string pathToTool, string responseFileCommands, string commandLineCommands)
    {
        string arguments = Path.GetTempFileName();
        File.WriteAllText(arguments, responseFileCommands);
        TextWriter console = Console.Out;
        var said = new StringWriter();
        Console.SetOut(said);
        try
        {
            MethodInfo main = compiler.LoadFromAssemblyPath(Path.Combine(VendoredBuild.Sdk, "Roslyn/bincore/csc.dll")).EntryPoint!;
            return (int)main.Invoke(null, [new[] { "/noconfig", "@" + arguments }])!;
        }
        finally
        {
            Console.SetOut(console);
            File.Delete(arguments);
            foreach (string line in said.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                LogEventsFromTextOutput(line, MessageImportance.High);
            }
        }
    }

    /// <summary>The SDK's compiler with the SDK's Roslyn, apart from the one the app has for itself.</summary>
    private sealed class Compiler() : AssemblyLoadContext("csc")
    {
        protected override Assembly? Load(AssemblyName name)
        {
            string file = Path.Combine(VendoredBuild.Sdk, "Roslyn/bincore", name.Name + ".dll");
            return name.Name!.StartsWith("Microsoft.CodeAnalysis") && File.Exists(file) ? LoadFromAssemblyPath(file) : null;
        }
    }
}
