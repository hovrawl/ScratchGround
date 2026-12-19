using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace ScratchGround;

/// <summary>
/// Opt-in per-frame timing and allocation log for a host, used to compare builds before and after host changes.
/// </summary>
/// <remarks>
/// Off unless the <c>SCRATCHGROUND_FRAME_STATS</c> environment variable names a file path when the host starts. When
/// off, the host holds null and pays one null check per frame and per input message. When on, each frame records
/// the time to describe, to lay out and present, and to draw, plus the bytes the UI thread allocated during it; each
/// input message records its handling time and bytes. When the host is disposed, the log is written as CSV to the
/// path once, and a summary (percentiles, allocations, garbage collections, working set) to the same path with
/// <c>.summary.txt</c> added. Samples are kept in preallocated arrays, so recording allocates nothing until the cap of
/// <see cref="Capacity"/> frames or inputs is reached; later samples are counted but not kept.
/// </remarks>
internal sealed class FrameStats
{
    internal const string EnvironmentVariable = "SCRATCHGROUND_FRAME_STATS";
    internal const int Capacity = 50_000;

    private readonly string path;
    private readonly FrameSample[] frames = new FrameSample[Capacity];
    private readonly InputSample[] inputs = new InputSample[Capacity];
    private readonly int[] collectionsAtStart = new int[3];
    private readonly long startTimestamp = Stopwatch.GetTimestamp();
    private int frameCount;
    private int inputCount;
    private long droppedFrames;
    private long droppedInputs;
    private long frameStart;
    private long frameStartBytes;
    private long described;
    private long arranged;
    private bool inFrame;
    private long inputStart;
    private long inputStartBytes;
    private uint inputMessage;
    private bool written;

    private FrameStats(string path)
    {
        this.path = path;
        for (int generation = 0; generation < collectionsAtStart.Length; generation++)
        {
            collectionsAtStart[generation] = GC.CollectionCount(generation);
        }
    }

    /// <summary>A recorder when the environment variable names a path; otherwise null.</summary>
    internal static FrameStats? FromEnvironment()
    {
        string? value = Environment.GetEnvironmentVariable(EnvironmentVariable);
        return string.IsNullOrWhiteSpace(value) ? null : new FrameStats(value.Trim());
    }

    internal static FrameStats ForPath(string path) => new(path);

    internal int FrameCount => frameCount;

    internal int InputCount => inputCount;

    /// <summary>Starts a frame, before the app's describe step.</summary>
    internal void BeginFrame()
    {
        inFrame = true;
        frameStartBytes = GC.GetAllocatedBytesForCurrentThread();
        frameStart = Stopwatch.GetTimestamp();
        described = 0;
        arranged = 0;
    }

    /// <summary>Marks the end of the app's describe step.</summary>
    internal void MarkDescribed()
    {
        if (inFrame)
        {
            described = Stopwatch.GetTimestamp();
        }
    }

    /// <summary>Marks the end of layout and presentation, before drawing.</summary>
    internal void MarkArranged()
    {
        if (inFrame)
        {
            arranged = Stopwatch.GetTimestamp();
        }
    }

    /// <summary>Ends the frame after drawing and presenting.</summary>
    /// <param name="dirtyKind">What was redrawn: 0 nothing, 1 part, 2 the whole surface.</param>
    internal void EndFrame(int dirtyKind)
    {
        if (!inFrame)
        {
            return;
        }

        long end = Stopwatch.GetTimestamp();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - frameStartBytes;
        inFrame = false;
        if (frameCount == frames.Length)
        {
            droppedFrames++;
            return;
        }

        long describedAt = described == 0 ? frameStart : described;
        long arrangedAt = arranged == 0 ? describedAt : arranged;
        frames[frameCount++] = new FrameSample(
            frameStart - startTimestamp,
            describedAt - frameStart,
            arrangedAt - describedAt,
            end - arrangedAt,
            bytes,
            dirtyKind);
    }

    /// <summary>Starts timing one input message (pointer, key or character).</summary>
    internal void BeginInput(uint message)
    {
        inputMessage = message;
        inputStartBytes = GC.GetAllocatedBytesForCurrentThread();
        inputStart = Stopwatch.GetTimestamp();
    }

    /// <summary>Ends timing the input message started by <see cref="BeginInput"/>.</summary>
    internal void EndInput()
    {
        long end = Stopwatch.GetTimestamp();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - inputStartBytes;
        if (inputCount == inputs.Length)
        {
            droppedInputs++;
            return;
        }

        inputs[inputCount++] = new InputSample(inputStart - startTimestamp, end - inputStart, bytes, inputMessage);
    }

    /// <summary>Writes the CSV log and the summary. Failures are swallowed: the log must never break the app.</summary>
    internal void Write()
    {
        if (written)
        {
            return;
        }

        written = true;
        try
        {
            File.WriteAllText(path, BuildCsv());
            File.WriteAllText(path + ".summary.txt", BuildSummary());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException
                                              or NotSupportedException)
        {
        }
    }

    internal string BuildCsv()
    {
        var csv = new StringBuilder();
        csv.AppendLine("kind,at_ms,describe_ms,layout_ms,draw_ms,total_ms,bytes,detail");
        for (int i = 0; i < frameCount; i++)
        {
            FrameSample frame = frames[i];
            csv.Append("frame,")
                .Append(Ms(frame.At)).Append(',')
                .Append(Ms(frame.Describe)).Append(',')
                .Append(Ms(frame.Layout)).Append(',')
                .Append(Ms(frame.Draw)).Append(',')
                .Append(Ms(frame.Describe + frame.Layout + frame.Draw)).Append(',')
                .Append(frame.Bytes.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(frame.DirtyKind switch { 0 => "unchanged", 1 => "partial", _ => "full" })
                .AppendLine();
        }

        for (int i = 0; i < inputCount; i++)
        {
            InputSample input = inputs[i];
            csv.Append("input,")
                .Append(Ms(input.At)).Append(",,,,")
                .Append(Ms(input.Duration)).Append(',')
                .Append(input.Bytes.ToString(CultureInfo.InvariantCulture)).Append(",0x")
                .Append(input.Message.ToString("X4", CultureInfo.InvariantCulture))
                .AppendLine();
        }

        return csv.ToString();
    }

    internal string BuildSummary()
    {
        var summary = new StringBuilder();
        summary.AppendLine("ScratchGround frame stats");
        summary.AppendLine(CultureInfo.InvariantCulture,
            $"Recorded over {Ms(Stopwatch.GetTimestamp() - startTimestamp)} ms; times in ms, memory in bytes.");
        summary.AppendLine(CultureInfo.InvariantCulture,
            $"Frames: {frameCount} (+{droppedFrames} not kept), inputs: {inputCount} (+{droppedInputs} not kept)");
        summary.AppendLine();
        summary.AppendLine("                 p50       p95       p99       max      mean");
        AppendRow(summary, "describe", frames.AsSpan(0, frameCount).ToArray().Select(f => f.Describe));
        AppendRow(summary, "layout", frames.AsSpan(0, frameCount).ToArray().Select(f => f.Layout));
        AppendRow(summary, "draw", frames.AsSpan(0, frameCount).ToArray().Select(f => f.Draw));
        AppendRow(summary, "frame total",
            frames.AsSpan(0, frameCount).ToArray().Select(f => f.Describe + f.Layout + f.Draw));
        AppendRow(summary, "input", inputs.AsSpan(0, inputCount).ToArray().Select(i => i.Duration));
        summary.AppendLine();

        long[] frameBytes = frames.AsSpan(0, frameCount).ToArray().Select(f => f.Bytes).Order().ToArray();
        long[] inputBytes = inputs.AsSpan(0, inputCount).ToArray().Select(i => i.Bytes).Order().ToArray();
        summary.AppendLine(CultureInfo.InvariantCulture,
            $"Allocated per frame: p50 {Pick(frameBytes, 0.50)}, p95 {Pick(frameBytes, 0.95)}, max {Pick(frameBytes, 1)}, mean {Mean(frameBytes)}");
        summary.AppendLine(CultureInfo.InvariantCulture,
            $"Allocated per input: p50 {Pick(inputBytes, 0.50)}, p95 {Pick(inputBytes, 0.95)}, max {Pick(inputBytes, 1)}, mean {Mean(inputBytes)}");
        summary.AppendLine(CultureInfo.InvariantCulture,
            $"Garbage collections: gen0 {GC.CollectionCount(0) - collectionsAtStart[0]}, gen1 {GC.CollectionCount(1) - collectionsAtStart[1]}, gen2 {GC.CollectionCount(2) - collectionsAtStart[2]}");
        summary.AppendLine(CultureInfo.InvariantCulture,
            $"Managed heap at end: {GC.GetTotalMemory(false)}");
        if (!OperatingSystem.IsBrowser())
        {
            using Process process = Process.GetCurrentProcess();
            summary.AppendLine(CultureInfo.InvariantCulture,
                $"Working set at end: {process.WorkingSet64}, peak: {process.PeakWorkingSet64}");
        }

        int partial = 0;
        int full = 0;
        int unchanged = 0;
        for (int i = 0; i < frameCount; i++)
        {
            switch (frames[i].DirtyKind)
            {
                case 0: unchanged++; break;
                case 1: partial++; break;
                default: full++; break;
            }
        }

        summary.AppendLine(CultureInfo.InvariantCulture,
            $"Redraws: {partial} partial, {full} full, {unchanged} unchanged");
        return summary.ToString();
    }

    private static void AppendRow(StringBuilder summary, string name, IEnumerable<long> ticks)
    {
        long[] sorted = ticks.Order().ToArray();
        summary.Append(name.PadRight(12));
        foreach (double fraction in new[] { 0.50, 0.95, 0.99, 1.0 })
        {
            summary.Append(Ms(Pick(sorted, fraction)).PadLeft(10));
        }

        summary.Append((sorted.Length == 0 ? "0.000" : Ms((long)sorted.Average())).PadLeft(10));
        summary.AppendLine();
    }

    private static long Pick(long[] sorted, double fraction) =>
        sorted.Length == 0 ? 0 : sorted[Math.Clamp((int)Math.Ceiling(fraction * sorted.Length) - 1, 0, sorted.Length - 1)];

    private static long Mean(long[] values) => values.Length == 0 ? 0 : (long)values.Average();

    private static string Ms(long ticks) =>
        (ticks * 1000.0 / Stopwatch.Frequency).ToString("0.000", CultureInfo.InvariantCulture);

    private readonly record struct FrameSample(long At, long Describe, long Layout, long Draw, long Bytes, int DirtyKind);

    private readonly record struct InputSample(long At, long Duration, long Bytes, uint Message);
}
