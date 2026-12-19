namespace ScratchGround.Tests;

public sealed class FrameStatsTests
{
    [Fact]
    public void RecordsFramesAndInputsAsCsvRows()
    {
        FrameStats stats = FrameStats.ForPath(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));

        stats.BeginFrame();
        stats.MarkDescribed();
        stats.MarkArranged();
        stats.EndFrame(1);
        stats.BeginInput(0x0200);
        stats.EndInput();

        Assert.Equal(1, stats.FrameCount);
        Assert.Equal(1, stats.InputCount);
        string[] lines = stats.BuildCsv().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        Assert.StartsWith("kind,", lines[0]);
        Assert.StartsWith("frame,", lines[1]);
        Assert.EndsWith(",partial", lines[1].TrimEnd('\r'));
        Assert.StartsWith("input,", lines[2]);
        Assert.EndsWith(",0x0200", lines[2].TrimEnd('\r'));
    }

    [Fact]
    public void EndWithoutBeginRecordsNothing()
    {
        FrameStats stats = FrameStats.ForPath("unused");

        stats.MarkArranged();
        stats.EndFrame(2);

        Assert.Equal(0, stats.FrameCount);
    }

    [Fact]
    public void WritesLogAndSummaryOnce()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".csv");
        FrameStats stats = FrameStats.ForPath(path);
        stats.BeginFrame();
        stats.EndFrame(0);

        try
        {
            stats.Write();
            File.Delete(path);
            stats.Write();

            Assert.False(File.Exists(path));
            string summary = File.ReadAllText(path + ".summary.txt");
            Assert.Contains("Frames: 1", summary);
            Assert.Contains("Redraws: 0 partial, 0 full, 1 unchanged", summary);
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".summary.txt");
        }
    }
}
