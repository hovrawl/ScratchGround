using ScratchGround.Emoter.Storage;

namespace ScratchGround.Tests.Emoter;

public sealed class RecentEmojiStoreTests : IDisposable
{
    private readonly string tempDirectory;

    public RecentEmojiStoreTests()
    {
        tempDirectory = Path.Combine(Path.GetTempPath(), "ScratchGround.Emoter.Tests." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(tempDirectory))
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    [Fact]
    public void Record_DeduplicatesMovesToFrontEnforcesCapAndPersistsAcrossReload()
    {
        string path = Path.Combine(tempDirectory, "recents.json");
        RecentEmojiStore store = new(path, maxCount: 3);

        store.Record("😀");
        store.Record("🔥");
        store.Record("🚀");
        store.Record("😀");
        Assert.Equal(["😀", "🚀", "🔥"], store.Items);

        store.Record("👍");
        Assert.Equal(["👍", "😀", "🚀"], store.Items);

        RecentEmojiStore reloaded = new(path, maxCount: 3);
        reloaded.Load();
        Assert.Equal(["👍", "😀", "🚀"], reloaded.Items);
    }

    [Fact]
    public void Load_MissingOrCorruptFile_FallsBackToEmptyListWithoutThrowing()
    {
        string missingPath = Path.Combine(tempDirectory, "does-not-exist.json");
        RecentEmojiStore missingStore = new(missingPath);
        missingStore.Load();
        Assert.Empty(missingStore.Items);

        string corruptPath = Path.Combine(tempDirectory, "corrupt.json");
        File.WriteAllText(corruptPath, "{ not valid json !!!");

        RecentEmojiStore corruptStore = new(corruptPath);
        corruptStore.Load();
        Assert.Empty(corruptStore.Items);
    }
}
