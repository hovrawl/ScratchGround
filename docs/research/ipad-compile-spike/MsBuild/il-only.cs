#:package Mono.Cecil@0.11.6
#:property PublishAot=false
// Takes the prebuilt machine code out of assemblies, in place: il-only.cs <folder>. The SDK's own are ReadyToRun for the
// machine it was downloaded for, and .NET on an iPad refuses to load another machine's. What is left is plain IL.
using Mono.Cecil;

int done = 0;
string[] files = Directory.GetFiles(args[0], "*.dll", SearchOption.AllDirectories);
var resolver = new DefaultAssemblyResolver();
foreach (string folder in files.Select(file => Path.GetDirectoryName(file)!).Distinct().Where(folder => !folder.Contains("/ref/")).Prepend(Path.GetDirectoryName(typeof(object).Assembly.Location)!))
{
    resolver.AddSearchDirectory(folder);
}

foreach (string file in files)
{
    byte[] bytes = File.ReadAllBytes(file);
    ModuleDefinition module;
    try
    {
        module = ModuleDefinition.ReadModule(new MemoryStream(bytes), new ReaderParameters { AssemblyResolver = resolver });
    }
    catch (BadImageFormatException)
    {
        continue; // not .NET
    }

    if ((module.Attributes & ModuleAttributes.ILOnly) == 0)
    {
        module.Attributes = ModuleAttributes.ILOnly;
        module.Architecture = TargetArchitecture.I386; // with nothing but IL, that means any
        var plain = new MemoryStream();
        module.Write(plain);
        File.WriteAllBytes(file, plain.ToArray());
        done++;
    }
}

Console.WriteLine($"{done} assemblies are plain IL now");
