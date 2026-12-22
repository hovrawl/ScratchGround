// Research spike for docs/research/designer-in-browser.md: can .NET's WebAssembly runtime parse, compile, load and
// run ScratchGround UI code with Roslyn, the way a browser Designer's live preview would? Prints timings.
using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using ScratchGround;

static string Ms(Stopwatch s) => $"{s.Elapsed.TotalMilliseconds:F0} ms";
Console.WriteLine($"Runtime: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription} on {System.Runtime.InteropServices.RuntimeInformation.OSDescription}");

var sw = Stopwatch.StartNew();
var asm = typeof(Program).Assembly;
var refs = new List<MetadataReference>();
foreach (string name in asm.GetManifestResourceNames().Where(n => n.StartsWith("ref/")))
{
    using Stream s = asm.GetManifestResourceStream(name)!;
    refs.Add(MetadataReference.CreateFromStream(s));
}
// Core is loaded in this process, but assemblies have no file path in the browser, so its image is embedded too.
using (Stream core = asm.GetManifestResourceStream("core/ScratchGround.Ui.Core.dll")!)
    refs.Add(MetadataReference.CreateFromStream(core));
Console.WriteLine($"Loaded {refs.Count} metadata references in {Ms(sw)}");

string Source(int padding) => $$"""
using ScratchGround;
public static class Widgets
{
    public static void Card(UiBuilder ui, string id, int count)
    {
        using (ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column, Padding: {{padding}}, Gap: 4) { Width = ElementSize.Grow }
        }))
        {
            for (int i = 0; i < count; i++)
            {
                using (ui.OpenElement("row" + i, new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Row) { Width = ElementSize.Grow, Height = ElementSize.Fixed(24) }
                })) { }
            }
        }
    }
}
""";

for (int round = 1; round <= 3; round++)
{
    sw.Restart();
    SyntaxTree tree = CSharpSyntaxTree.ParseText(Source(8 * round));
    long parse = sw.ElapsedMilliseconds;
    var compilation = CSharpCompilation.Create($"Widgets{round}", [tree], refs,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Debug, concurrentBuild: false));
    using var pe = new MemoryStream();
    var result = compilation.Emit(pe);
    long emit = sw.ElapsedMilliseconds;
    if (!result.Success)
    {
        foreach (var d in result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)) Console.WriteLine(d);
        return 1;
    }
    pe.Position = 0;
    var alc = new AssemblyLoadContext($"live{round}", isCollectible: true);
    Assembly loaded;
    try { loaded = alc.LoadFromStream(pe); }
    catch (Exception ex) { Console.WriteLine($"Collectible load failed: {ex.GetType().Name}: {ex.Message}"); pe.Position = 0; loaded = Assembly.Load(pe.ToArray()); }
    long load = sw.ElapsedMilliseconds;
    MethodInfo card = loaded.GetType("Widgets")!.GetMethod("Card")!;
    var ui = new UiBuilder();
    card.Invoke(null, [ui, "card", 20]);
    var layout = new UiLayout(new FixedMeasurer());
    ElementFrame frame = layout.Arrange(ui, 390, 844);
    long run = sw.ElapsedMilliseconds;
    Console.WriteLine($"Round {round}: parse {parse} ms, compile+emit {emit - parse} ms ({pe.Length} bytes), load {load - emit} ms, run+layout {run - load} ms; frame root count {frame.Elements.Count}");
    try { alc.Unload(); Console.WriteLine("  unload requested"); } catch (Exception ex) { Console.WriteLine($"  unload: {ex.GetType().Name}: {ex.Message}"); }
}
// A real scene from the repo: the web demo's DemoScene + DemoState (Core only).
var trees = asm.GetManifestResourceNames().Where(n => n.StartsWith("src/")).Select(n =>
{
    using var r = new StreamReader(asm.GetManifestResourceStream(n)!);
    return CSharpSyntaxTree.ParseText(r.ReadToEnd(), path: n);
}).Append(CSharpSyntaxTree.ParseText(
    // What MSBuild's ImplicitUsings adds for Microsoft.NET.Sdk; without MSBuild the Designer has to supply it.
    "global using System; global using System.Collections.Generic; global using System.IO; global using System.Linq; global using System.Threading; global using System.Threading.Tasks;",
    path: "GlobalUsings.g.cs")).ToArray();
for (int round = 1; round <= 3; round++)
{
    sw.Restart();
    var comp = CSharpCompilation.Create($"Demo{round}", trees, refs,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, concurrentBuild: false, nullableContextOptions: NullableContextOptions.Enable));
    using var pe2 = new MemoryStream();
    var res = comp.Emit(pe2);
    long emit = sw.ElapsedMilliseconds;
    if (!res.Success) { foreach (var d in res.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(10)) Console.WriteLine(d); return 2; }
    pe2.Position = 0;
    var alc2 = new AssemblyLoadContext($"demo{round}", isCollectible: true);
    Assembly demo = alc2.LoadFromStream(pe2);
    Type sceneType = demo.GetType("ScratchGround.Web.Scenes.DemoScene") ?? demo.GetTypes().First(t => t.Name == "DemoScene");
    Type stateType = demo.GetTypes().First(t => t.Name == "DemoState");
    object state;
    try { state = Activator.CreateInstance(stateType, "wasm")!; }
    catch (TargetInvocationException ex) { Console.WriteLine($"DemoState ctor: {ex.InnerException}"); return 3; }
    var ui2 = new UiBuilder();
    sceneType.GetMethod("Describe")!.Invoke(null, [ui2, state]);
    ElementFrame f2 = new UiLayout(new FixedMeasurer()).Arrange(ui2, 390, 844);
    Console.WriteLine($"DemoScene round {round}: compile+emit {emit} ms ({pe2.Length} bytes), load+describe+layout {sw.ElapsedMilliseconds - emit} ms, {f2.Elements.Count} elements, {f2.FindOverflow().Count} overflow findings at 390x844");
    alc2.Unload();
}

// Syntax-only parse of the Designer's largest file, the way its project importer reads sources.
{
    using var r = new StreamReader(asm.GetManifestResourceStream("big/DesignerScene.cs")!);
    string big = r.ReadToEnd();
    for (int i = 1; i <= 3; i++)
    {
        sw.Restart();
        var t = CSharpSyntaxTree.ParseText(big);
        int methods = t.GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax>().Count();
        Console.WriteLine($"Parse DesignerScene.cs ({big.Length / 1024} KB) round {i}: {sw.ElapsedMilliseconds} ms, {methods} methods");
    }
}

// Does unloading free anything on this runtime? Compile and load 40 more times, then collect.
long before = GC.GetTotalMemory(true);
var weak = new List<WeakReference>();
for (int i = 0; i < 40; i++)
{
    var c = CSharpCompilation.Create($"Leak{i}", [CSharpSyntaxTree.ParseText(Source(i))], refs,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, concurrentBuild: false));
    var ms = new MemoryStream(); c.Emit(ms); ms.Position = 0;
    var ctx = new AssemblyLoadContext($"leak{i}", isCollectible: true);
    ctx.LoadFromStream(ms);
    weak.Add(new WeakReference(ctx));
    ctx.Unload();
}
for (int i = 0; i < 5; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
Console.WriteLine($"After 40 load+unload: {weak.Count(w => w.IsAlive)} of 40 contexts still alive, {AppDomain.CurrentDomain.GetAssemblies().Length} assemblies in the domain, managed heap {before / 1024} KB -> {GC.GetTotalMemory(true) / 1024} KB");
return 0;

sealed class FixedMeasurer : ITextLayoutMeasurer
{
    // A stand-in for real font measuring: every character is half the font size wide.
    public TextSize Measure(string text, TextStyle style) => new(text.Length * style.Size * 0.5f, style.Size * 1.2f);
    public TextSize Measure(string text, TextStyle style, TextShape shape)
    {
        float width = text.Length * style.Size * 0.5f;
        if (!shape.Wrap || width <= shape.MaxWidth) return new(width, style.Size * 1.2f);
        int lines = (int)MathF.Ceiling(width / Math.Max(1f, shape.MaxWidth));
        return new(shape.MaxWidth, lines * style.Size * 1.2f);
    }
}
