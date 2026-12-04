namespace AnalysisSpike;

public static class Calculator
{
    public static int Add(int left, int right) => left + right;

    public static string Add(string left, string right) => string.Concat(left, right);
}

public static class Entry
{
    public static int Run(int seed)
        => Calculator.Add(seed, 1);
}