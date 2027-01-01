using IpadCompile;

// Two words, a project and a folder, make that project's web upload from the extra repository that was embedded.
if (args.Length == 3)
{
    using Stream shell = typeof(Bench).Assembly.GetManifestResourceStream("shell.zip")!;
    Workspace workspace = Bench.Embedded(args[0]);
    BuildResult build = await Toolchain.Create(shell: shell).BuildAsync(workspace, args[1]);
    foreach (string line in build.Problems.Select(problem => problem.ToString()).Concat(build.Unsupported).Take(20))
    {
        Console.WriteLine(line);
    }

    if (build.Succeeded)
    {
        foreach ((string path, byte[] bytes) in WebPackage.Make(shell, build, new Dictionary<string, byte[]>()))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(args[2], path))!);
            File.WriteAllBytes(Path.Combine(args[2], path), bytes);
        }
    }

    Console.WriteLine($"{(build.Succeeded ? "made" : "FAILED")}: {string.Join(", ", build.Assemblies.Select(a => a.Name))} in {build.Milliseconds["total"]:0} ms");
    return;
}

// An extra repository to measure with, when one was embedded: name, project, file, from, to.
if (args.Length == 5)
{
    Bench.Extra = [(args[0], args[1], args[2], args[3], args[4])];
}

Bench.SiteFolder = Environment.GetEnvironmentVariable("SITE");
await Bench.RunAsync(Console.WriteLine);
