using System.Text;
using ScratchGround.Designer.Sync;
using Xunit;

namespace ScratchGround.Tests;

public sealed class DesignerWorkingCopyTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "sg-working-copy-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void BlobIdsMatchGit()
    {
        // `printf 'hello\n' | git hash-object --stdin` and the empty blob.
        Assert.Equal("ce013625030ba8dba906f756967f9e9ca394464a", WorkingCopy.BlobId(Encoding.UTF8.GetBytes("hello\n")));
        Assert.Equal("e69de29bb2d1d6434b8b29ae775ad8c2e48c5391", WorkingCopy.BlobId([]));
    }

    [Theory]
    [InlineData("App/Scene.cs", "App", true)]
    [InlineData("App/Scenes/Home.sgscene.json", "App", true)]
    [InlineData("App/App.csproj", "", true)]
    [InlineData("Other/Scene.cs", "App", false)]
    [InlineData("App/bin/Debug/x.json", "App", false)]
    [InlineData("App/obj/project.assets.json", "App", false)]
    [InlineData("App/logo.png", "App", false)]
    [InlineData("AppOther/Scene.cs", "App", false)]
    public void OnlyTheProjectsDesignerFilesAreCopied(string path, string scope, bool copied) =>
        Assert.Equal(copied, WorkingCopy.IsCopied(path, scope));

    [Fact]
    public void ListsAddedModifiedAndDeletedFilesAndForgetsThemOnceAccepted()
    {
        Write("App/Keep.cs", "class Keep {}\n");
        Write("App/Change.cs", "class Change {}\n");
        Write("App/Gone.cs", "class Gone {}\n");
        Write("App/bin/Ignored.cs", "class Ignored {}\n");
        var baseIds = new Dictionary<string, string>
        {
            ["App/Keep.cs"] = Id("class Keep {}\n"),
            ["App/Change.cs"] = Id("class Change {}\n"),
            ["App/Gone.cs"] = Id("class Gone {}\n")
        };
        var copy = new WorkingCopy(root, "App", baseIds);
        Assert.Empty(copy.Changes());

        Write("App/Change.cs", "class Change { int x; }\n");
        File.Delete(Path.Combine(root, "App/Gone.cs"));
        Write("App/Scenes/New.sgscene.json", "{}\n");

        IReadOnlyList<WorkingCopyChange> changes = copy.Changes();
        Assert.Equal(
            ["App/Change.cs Modified", "App/Gone.cs Deleted", "App/Scenes/New.sgscene.json Added"],
            changes.Select(change => $"{change.Path} {change.Kind}"));
        Assert.Null(changes.Single(change => change.Kind == WorkingCopyChangeKind.Deleted).Text);

        copy.Accept(changes);
        Assert.Empty(copy.Changes());
    }

    [Fact]
    public void StyleFilesOutsideTheProjectAreCopiedWithTheirFontsAndOnlyTheStylesAreCompared()
    {
        string[] tree =
        [
            "src/Game/Game.csproj", "src/Game/Scene.cs", "content/ui/guild.sgstyle.json", "content/ui/fonts/Font.ttf",
            "content/ui/guild.sgatlas", "content/ui/ref.png", "content/other.png", "src/Game/bin/x.sgstyle.json",
            "src/Game/own.sgstyle.json"
        ];
        IReadOnlyList<string> folders = WorkingCopy.StyleFolders(tree, "src/Game");
        Assert.Equal(["content/ui"], folders);

        Assert.True(WorkingCopy.IsStyleFile("content/ui/guild.sgstyle.json", folders, out bool compared) && compared);
        Assert.True(WorkingCopy.IsStyleFile("content/ui/fonts/Font.ttf", folders, out compared) && !compared);
        Assert.True(WorkingCopy.IsStyleFile("content/ui/ref.png", folders, out compared) && !compared);
        Assert.False(WorkingCopy.IsStyleFile("content/ui/guild.sgatlas", folders, out _));
        Assert.False(WorkingCopy.IsStyleFile("content/other.png", folders, out _));

        Write("src/Game/Scene.cs", "class Scene {}\n");
        Write("content/ui/guild.sgstyle.json", "{\"version\": 2}\n");
        Write("content/ui/fonts/Font.ttf", "font");
        var copy = new WorkingCopy(root, "src/Game", new Dictionary<string, string>
        {
            ["src/Game/Scene.cs"] = Id("class Scene {}\n"),
            ["content/ui/guild.sgstyle.json"] = Id("{\"version\": 2}\n")
        }, folders);
        Assert.Empty(copy.Changes());

        Write("content/ui/guild.sgstyle.json", "{\"version\": 2, \"x\": 1}\n");
        Write("content/ui/fonts/Font.ttf", "changed font");
        Write("content/ui/new.sgstyle.json", "{}\n");
        Assert.Equal(["content/ui/guild.sgstyle.json Modified", "content/ui/new.sgstyle.json Added"],
            copy.Changes().Select(change => $"{change.Path} {change.Kind}"));
    }

    [Fact]
    public void PathsCantLeaveTheLocalFolder()
    {
        var copy = new WorkingCopy(root, "", new Dictionary<string, string>());
        Assert.StartsWith(root, copy.LocalPath("App/Scene.cs"), StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => copy.LocalPath("../outside.cs"));
        Assert.Throws<InvalidOperationException>(() => copy.LocalPath("App/../../outside.cs"));
    }

    [Fact]
    public void LineDiffShowsChangedLinesWithContext()
    {
        string before = string.Join('\n', Enumerable.Range(1, 20).Select(i => $"line {i}")) + "\n";
        string after = before.Replace("line 10\n", "line ten\n", StringComparison.Ordinal);
        string diff = LineDiff.Unified(before, after);
        Assert.Contains("- line 10\n+ line ten\n", diff, StringComparison.Ordinal);
        Assert.Contains("  line 7\n", diff, StringComparison.Ordinal);
        Assert.DoesNotContain("line 1\n", diff, StringComparison.Ordinal);
        Assert.StartsWith("…", diff, StringComparison.Ordinal);

        Assert.Equal("+ new\n", LineDiff.Unified(null, "new\n"));
        Assert.Equal("- old\n", LineDiff.Unified("old\n", null));
        Assert.Equal("(no line changes)", LineDiff.Unified("same\n", "same\r\n"));
    }

    private void Write(string path, string text)
    {
        string full = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private static string Id(string text) => WorkingCopy.BlobId(Encoding.UTF8.GetBytes(text));
}
