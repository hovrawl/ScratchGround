using System.Text;
using ScratchGround.Designer.Agent;
using ScratchGround.Designer.Sync;
using Xunit;

namespace ScratchGround.Tests;

public sealed class DesignerAgentTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "sg-agent-" + Guid.NewGuid().ToString("N"));

    public DesignerAgentTests()
    {
        Directory.CreateDirectory(Path.Combine(root, "App", "Scenes"));
        Directory.CreateDirectory(Path.Combine(root, "App", "bin"));
        File.WriteAllText(Path.Combine(root, "App", "App.csproj"), "<Project />");
        File.WriteAllText(Path.Combine(root, "App", "Home.cs"), "class Home {}\n");
        File.WriteAllText(Path.Combine(root, "App", "Scenes", "Home.sgscene.json"), "{}\n");
        File.WriteAllText(Path.Combine(root, "App", "bin", "Skip.cs"), "class Skip {}\n");
        File.WriteAllText(Path.Combine(root, "App", "notes.txt"), "not a Designer file\n");
        File.WriteAllText(Path.Combine(root, "Secret.cs"), "class Secret {}\n");
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private ProjectFolder Folder() => new(Path.Combine(root, "App", "App.csproj"));

    [Fact]
    public void ListsOnlyTheDesignerFilesInTheProjectFolder()
    {
        ProjectFolder folder = Folder();
        Assert.Equal("App", folder.Name);
        Assert.Equal(["App.csproj", "Home.cs", "Scenes/Home.sgscene.json"],
            folder.List().Select(file => file.Path).Order(StringComparer.Ordinal));
        Assert.Equal(WorkingCopy.BlobId(Encoding.UTF8.GetBytes("class Home {}\n")), folder.IdOf("Home.cs"));
    }

    [Theory]
    [InlineData("../Secret.cs")]
    [InlineData("Scenes/../../Secret.cs")]
    [InlineData("/etc/passwd.cs")]
    [InlineData("bin/Skip.cs")]
    [InlineData("notes.txt")]
    [InlineData("Scenes\\Home.cs")]
    [InlineData("")]
    public void RefusesPathsOutsideTheProjectOrNotForTheDesigner(string path) =>
        Assert.Throws<UnauthorizedAccessException>(() => Folder().Resolve(path));

    [Fact]
    public void RefusesFilesReachedThroughALink()
    {
        Directory.CreateSymbolicLink(Path.Combine(root, "App", "Linked"), root);
        Assert.Throws<UnauthorizedAccessException>(() => Folder().Resolve("Linked/Secret.cs"));
        Assert.DoesNotContain(Folder().List(), file => file.Path.StartsWith("Linked/", StringComparison.Ordinal));
    }

    [Fact]
    public void WritesOnlyOverTheVersionTheClientSaw()
    {
        ProjectFolder folder = Folder();
        string? seen = folder.IdOf("Home.cs");
        string written = folder.Write("Home.cs", "class Home { }\n", seen);
        Assert.Equal(written, folder.IdOf("Home.cs"));

        // The client still thinks the file is at the old version: someone else's change is never overwritten.
        Assert.Throws<ConflictException>(() => folder.Write("Home.cs", "class Home { int x; }\n", seen));
        // A new file must not exist yet.
        Assert.Throws<ConflictException>(() => folder.Write("Home.cs", "x", null));
        folder.Write("Scenes/New.sgscene.json", "{}\n", null);
        Assert.NotNull(folder.IdOf("Scenes/New.sgscene.json"));

        Assert.Throws<ConflictException>(() => folder.Delete("Scenes/New.sgscene.json", seen));
        folder.Delete("Scenes/New.sgscene.json", folder.IdOf("Scenes/New.sgscene.json"));
        Assert.Null(folder.IdOf("Scenes/New.sgscene.json"));
    }

    [Theory]
    [InlineData("https://scratchground-designer.hovrawl.workers.dev", true)]
    [InlineData("http://localhost:5090", true)]
    [InlineData("http://127.0.0.1:5173", true)]
    [InlineData("https://evil.example", false)]
    [InlineData("http://localhost.evil.example:80", false)]
    [InlineData("http://localhost:", false)]
    [InlineData(null, false)]
    public void AcceptsOnlyTheWebDesignersOrigins(string? origin, bool allowed) =>
        Assert.Equal(allowed, AgentOptions.Parse([root]).AllowsOrigin(origin));

    [Fact]
    public void ParsesPortAndExtraOrigins()
    {
        AgentOptions options = AgentOptions.Parse(["App.csproj", "--port", "5000", "--origin", "https://designer.example.com/"]);
        Assert.Equal("App.csproj", options.ProjectPath);
        Assert.Equal(5000, options.Port);
        Assert.True(options.AllowsOrigin("https://designer.example.com"));
    }

    [Fact]
    public void TokensAreLongRandomAndKept()
    {
        string path = Path.Combine(root, "token", "token.txt");
        string first = AgentToken.LoadOrCreate(path);
        Assert.True(first.Length >= 32);
        Assert.Equal(first, AgentToken.LoadOrCreate(path));
        Assert.True(AgentToken.Matches(first, first));
        Assert.False(AgentToken.Matches(first, first[..^1]));
        Assert.False(AgentToken.Matches(first, null));
    }
}

public sealed class DesignerQuickTunnelTests
{
    [Theory]
    [InlineData("2026-12-23T00:00:00Z INF |  https://quiet-river-bend-1234.trycloudflare.com                    |",
        "wss://quiet-river-bend-1234.trycloudflare.com/designer")]
    [InlineData("INF Requesting new quick Tunnel on trycloudflare.com...", null)]
    [InlineData("https://evil.example/https://x.trycloudflare.com.evil.example", null)]
    public void FindsTheQuickTunnelsAddressInCloudflaredsOutput(string line, string? address) =>
        Assert.Equal(address, QuickTunnel.FindAddress(line));

    [Fact]
    public void TheTunnelIsOptIn()
    {
        Assert.False(AgentOptions.Parse(["App.csproj"]).QuickTunnel);
        Assert.True(AgentOptions.Parse(["App.csproj", "--tunnel"]).QuickTunnel);
    }
}
