using System.Diagnostics;

namespace IpadCompile;

/// <summary>Where a stopped app is and what it holds. Values are the app's own objects, so they can be opened up.</summary>
public sealed record Stop(string File, int Line, object? This, IReadOnlyList<(string Name, object? Value)> Locals, StackTrace Stack, int Depth);

/// <summary>
/// What a build for debugging calls before each statement. The debugger is compiled into the app, because on an iPad
/// nothing else may attach to it: no second process, no debugging port, no entitlement.
/// </summary>
public static class Breakpoints
{
    private static bool[] on = [];
    private static (string File, int Line)[] places = [];
    private static int stepTo = -1;

    /// <summary>Called on the app's thread, which goes on when it returns. The host keeps its own UI alive meanwhile.</summary>
    public static Func<Stop, Next> Stopped { get; set; } = _ => Next.Continue;

    public enum Next
    {
        Continue,
        StepInto,
        StepOver,
        StepOut,
    }

    /// <param name="all">Every place a build can stop at, by number.</param>
    /// <param name="wanted">The places to stop at.</param>
    /// <returns>How many of them exist in this build.</returns>
    public static int Set(IReadOnlyList<(string File, int Line)> all, IEnumerable<(string File, int Line)> wanted)
    {
        HashSet<(string, int)> set = [.. wanted];
        places = [.. all];
        on = [.. places.Select(set.Contains)];
        stepTo = -1;
        return on.Count(stop => stop);
    }

    /// <summary>The check before a statement: one array read while nothing steps.</summary>
    public static bool At(int place) => stepTo >= 0 || on[place];

    public static void Hit(int place, object? self, string[] names, object?[] values)
    {
        var stack = new StackTrace(1, fNeedFileInfo: true);
        if (!on[place] && stack.FrameCount > stepTo)
        {
            return; // stepping over or out, and still deeper than where that started
        }

        stepTo = -1;
        (string file, int line) = places[place];
        Next next = Stopped(new Stop(file, line, self, [.. names.Zip(values)], stack, stack.FrameCount));
        stepTo = next switch
        {
            Next.StepInto => int.MaxValue,
            Next.StepOver => stack.FrameCount,
            Next.StepOut => stack.FrameCount - 1,
            _ => -1,
        };
    }
}
