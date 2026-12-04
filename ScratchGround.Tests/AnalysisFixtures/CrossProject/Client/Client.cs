namespace AnalysisClient;

public static class ClientEntry
{
    public static string Run() => AnalysisDependency.Library.Value();
}