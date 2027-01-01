using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.Loader;

namespace IpadCompile;

/// <summary>Loads one build's assemblies side by side with the last build's and makes its app.</summary>
public static class PreviewLoader
{
    public sealed record Loaded(PreviewApp App, AssemblyLoadContext Context);

    public static Loaded Load(BuildResult build, int number)
    {
        var context = new BuildContext(number);
        Assembly? last = null;
        foreach (CompiledAssembly compiled in build.Assemblies)
        {
            last = context.LoadFromStream(new MemoryStream(compiled.Pe), compiled.Pdb.Length == 0 ? null : new MemoryStream(compiled.Pdb));
        }

        Type type = last!.GetTypes().Single(type => type.IsAssignableTo(typeof(PreviewApp)) && !type.IsAbstract);
        return new Loaded((PreviewApp)Activator.CreateInstance(type)!, context);
    }

    /// <summary>Finds a build's own projects among what it loaded, without holding on to them: a context that keeps its
    /// assemblies in a field or a closure never goes away.</summary>
    private sealed class BuildContext(int number) : AssemblyLoadContext($"build {number}", isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName name) => Assemblies.FirstOrDefault(assembly => assembly.GetName().Name == name.Name);
    }
}
