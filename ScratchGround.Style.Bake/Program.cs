namespace ScratchGround.Style.Bake;

/// <summary>
/// <c>sgstyle-bake &lt;style.sgstyle.json&gt; [--out file.sgatlas] [--code file.cs --namespace Ns --class Name] [--check]</c>
/// </summary>
public static class Program
{
    public static int Main(string[] args) => Run(args, Console.Out, Console.Error);

    /// <summary>Runs the command; returns 0 on success, 1 when <c>--check</c> finds the atlas stale, 2 on an error.</summary>
    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        string? style = null, outPath = null, codePath = null, ns = null, className = null;
        bool check = false;
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            string? Next() => i + 1 < args.Length ? args[++i] : null;
            switch (arg)
            {
                case "--out": outPath = Next(); break;
                case "--code": codePath = Next(); break;
                case "--namespace": ns = Next(); break;
                case "--class": className = Next(); break;
                case "--check": check = true; break;
                case "-h" or "--help":
                    output.WriteLine(Usage);
                    return 0;
                default:
                    if (arg.StartsWith('-') || style is not null)
                    {
                        error.WriteLine($"Unknown argument '{arg}'.\n{Usage}");
                        return 2;
                    }

                    style = arg;
                    break;
            }
        }

        if (style is null)
        {
            error.WriteLine(Usage);
            return 2;
        }

        try
        {
            string stylePath = Path.GetFullPath(style);
            string folder = Path.GetDirectoryName(stylePath)!;
            string json = File.ReadAllText(stylePath);
            byte[] ReadFont(string file) => File.ReadAllBytes(Path.Combine(folder, file));
            outPath = Path.GetFullPath(outPath ?? Path.ChangeExtension(stylePath.EndsWith(".sgstyle.json", StringComparison.OrdinalIgnoreCase)
                ? stylePath[..^".sgstyle.json".Length] : stylePath, ".sgatlas"));

            if (check)
            {
                bool current = File.Exists(outPath) && StyleBake.IsCurrent(StyleAtlas.Read(File.ReadAllBytes(outPath)), json, ReadFont);
                output.WriteLine(current ? $"{Path.GetFileName(outPath)} is current." : $"{Path.GetFileName(outPath)} is stale or missing; bake it again.");
                return current ? 0 : 1;
            }

            StyleAtlas atlas = StyleBake.Bake(json, ReadFont);
            File.WriteAllBytes(outPath, atlas.ToBytes());
            output.WriteLine($"Baked {atlas.Entries.Count} frames and {atlas.GlyphSets.Count} glyph sets into {Path.GetFileName(outPath)} ({atlas.PageWidth} x {atlas.PageHeight}).");
            foreach (BakedGlyphSet set in atlas.GlyphSets.Where(s => s.Missing.Count > 0))
            {
                output.WriteLine($"  '{set.Name}': the font has no {string.Join(", ", set.Missing.Select(c => $"U+{c:X4}"))}.");
            }

            if (codePath is not null)
            {
                string code = StyleBake.GenerateCode(StyleJson.Read(json), ns ?? "Styles",
                    className ?? "BakedStyle", Path.GetFileName(stylePath));
                File.WriteAllText(Path.GetFullPath(codePath), code);
                output.WriteLine($"Wrote {Path.GetFileName(codePath)}.");
            }

            return 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                              System.Text.Json.JsonException or InvalidDataException or
                                              ArgumentException or InvalidOperationException)
        {
            error.WriteLine(exception.Message);
            return 2;
        }
    }

    private const string Usage =
        "Usage: sgstyle-bake <style.sgstyle.json> [--out <file.sgatlas>] [--code <file.cs> [--namespace <Ns>] [--class <Name>]] [--check]\n" +
        "  Bakes the style file's frames and lettering into an atlas (by default beside it, as <name>.sgatlas).\n" +
        "  --code writes a typed C# class for the frames and lettering.\n" +
        "  --check bakes nothing and exits with 1 if the atlas is missing or older than the style file or its fonts.";
}
