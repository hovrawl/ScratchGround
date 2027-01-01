using IpadCompile;

// An extra repository, when one was embedded: name, project, file, from, to.
if (args.Length == 5)
{
    Bench.Extra = [(args[0], args[1], args[2], args[3], args[4])];
}

Bench.SiteFolder = Environment.GetEnvironmentVariable("SITE");
await Bench.RunAsync(Console.WriteLine);
