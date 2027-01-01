using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using ScratchGround.Style;

namespace ScratchGround.Tests.Style;

public sealed class StyleBakeTests
{
    private static readonly string Json = StyleJson.Write(StyleGallery.Document);

    private static byte[] ReadFont(string file) => StyleGallery.ReadFont(file);

    [Fact]
    public void HashFollowsTheStyleFileFontsAndLineEndingsOnlyAsTheyMatter()
    {
        byte[] hash = StyleBake.ComputeHash(Json, ReadFont);
        Assert.Equal(32, hash.Length);
        Assert.Equal(hash, StyleBake.ComputeHash(Json.ReplaceLineEndings("\r\n"), ReadFont));
        string edited = StyleJson.Write(StyleGallery.Document with { Theme = StyleGallery.Document.Theme with { Gloss = 0.3f } });
        Assert.NotEqual(hash, StyleBake.ComputeHash(edited, ReadFont));
        Assert.NotEqual(hash, StyleBake.ComputeHash(Json, f => [.. ReadFont(f), 0]));
    }

    [Fact]
    public void BakedAtlasRemembersItsSources()
    {
        StyleAtlas atlas = StyleBake.Bake(Json, ReadFont);
        StyleAtlas read = StyleAtlas.Read(atlas.ToBytes());
        Assert.Equal(atlas.SourceHash, read.SourceHash);
        Assert.True(StyleBake.IsCurrent(read, Json, ReadFont));
        Assert.False(StyleBake.IsCurrent(read, Json.Replace("\"gloss\": 0.22", "\"gloss\": 0.3"), ReadFont));
        Assert.False(StyleBake.IsCurrent(StyleAtlas.Bake(StyleDocument.Starter), Json, ReadFont)); // no hash at all
        Assert.Throws<ArgumentException>(() => atlas.WithSourceHash([1, 2, 3]));
    }

    [Fact]
    public void BakingIsRepeatable()
    {
        Assert.Equal(StyleBake.Bake(Json, ReadFont).ToBytes(), StyleBake.Bake(Json, ReadFont).ToBytes());
    }

    [Fact]
    public void LoadOrBakeUsesTheShippedAtlasOnlyWhenCurrent()
    {
        byte[] shipped = StyleBake.Bake(Json, ReadFont).ToBytes();
        Assert.False(StyleBake.LoadOrBake(Json, shipped, ReadFont).Baked);
        string edited = Json.Replace("\"gloss\": 0.22", "\"gloss\": 0.3");
        Assert.True(StyleBake.LoadOrBake(edited, shipped, ReadFont).Baked);
        Assert.True(StyleBake.LoadOrBake(Json, null, ReadFont).Baked);
        Assert.True(StyleBake.LoadOrBake(Json, shipped[..100], ReadFont).Baked);
    }

    [Fact]
    public void GeneratedClassCompilesAndFindsEveryFrame()
    {
        string code = StyleBake.GenerateCode(StyleGallery.Document, "Guild.Ui", "GuildStyle", "guild.sgstyle.json");
        Assert.Contains("public SlicedFrame ButtonAccentGreenNormalMedium => Frame(Keys.ButtonAccentGreenNormalMedium);", code);
        Assert.Contains("public BakedGlyphSet LabelText => Text(\"label\");", code);

        string[] references =
        [
            typeof(object).Assembly.Location,
            typeof(StyleAtlas).Assembly.Location,
            typeof(DrawRect).Assembly.Location,
            .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(p => Path.GetFileName(p) is "System.Runtime.dll" or "System.Collections.dll" or "netstandard.dll"),
        ];
        CSharpCompilation compilation = CSharpCompilation.Create("Generated",
            [CSharpSyntaxTree.ParseText(code)],
            references.Distinct().Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        Assert.True(result.Success, string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));

        // And the keys it names are the ones the atlas holds.
        StyleAtlas atlas = StyleAtlas.Bake(StyleGallery.Document, ReadFont);
        Assert.All(StyleGallery.Document.FrameKeys(), key => Assert.True(atlas.TryGetFrame(key, 2, out _)));
        Assert.Throws<ArgumentException>(() => StyleBake.GenerateCode(StyleGallery.Document, "Guild.Ui", "1Bad", "x"));
        Assert.Throws<ArgumentException>(() => StyleBake.GenerateCode(StyleGallery.Document, "Guild..Ui", "Ok", "x"));
    }

    [Fact]
    public void CommandBakesChecksAndWritesCode()
    {
        string folder = Directory.CreateTempSubdirectory("sgstyle-").FullName;
        try
        {
            string style = Path.Combine(folder, "guild.sgstyle.json");
            File.WriteAllText(style, Json);
            File.WriteAllBytes(Path.Combine(folder, "Fredoka-SemiBold.ttf"), ReadFont("Fredoka-SemiBold.ttf"));
            var output = new StringWriter();
            var error = new StringWriter();

            Assert.Equal(1, ScratchGround.Style.Bake.Program.Run([style, "--check"], output, error)); // not baked yet
            Assert.Equal(0, ScratchGround.Style.Bake.Program.Run(
                [style, "--code", Path.Combine(folder, "GuildStyle.g.cs"), "--namespace", "Guild.Ui", "--class", "GuildStyle"],
                output, error));
            Assert.True(File.Exists(Path.Combine(folder, "guild.sgatlas")));
            Assert.Contains("partial class GuildStyle", File.ReadAllText(Path.Combine(folder, "GuildStyle.g.cs")));
            Assert.Equal(0, ScratchGround.Style.Bake.Program.Run([style, "--check"], output, error));

            File.WriteAllText(style, Json.Replace("\"gloss\": 0.22", "\"gloss\": 0.3"));
            Assert.Equal(1, ScratchGround.Style.Bake.Program.Run([style, "--check"], output, error));
            Assert.Equal(2, ScratchGround.Style.Bake.Program.Run([style, "--bogus"], output, error));
            Assert.Equal(2, ScratchGround.Style.Bake.Program.Run([Path.Combine(folder, "missing.sgstyle.json")], output, error));
            Assert.DoesNotContain(error.ToString().Split('\n'), line => line.Contains("Exception", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
