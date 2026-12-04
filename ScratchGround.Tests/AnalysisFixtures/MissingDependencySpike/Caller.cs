namespace MissingDependencySample;

public static class Caller
{
    public static void Run() => global::Missing.Dependency.Service.Invoke();
}