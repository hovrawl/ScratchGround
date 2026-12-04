namespace AnalysisAsync;

public static class Caller
{
    public static async Task<int> RunAsync()
    {
        await Task.Yield();
        return 1;
    }
}