using System.Reflection;
using System.Text;

namespace ScratchGround.Tests;

/// <summary>
/// Guards the public surface a Windows app sees (ScratchGround.Ui.Core plus the Windows host, ScratchGround.Ui): any
/// added, removed or changed public or protected member fails this test until the snapshot is updated on purpose.
/// </summary>
/// <remarks>
/// To accept a deliberate change, run the tests with <c>SCRATCHGROUND_UPDATE_API=1</c>; the snapshot file in
/// <c>ScratchGround.Tests/PublicApi</c> is rewritten, and the diff shows the change for review.
/// </remarks>
public sealed class PublicApiTests
{
    private const string SnapshotFile = "ScratchGround.Ui.api.txt";

    [Fact]
    public void PublicSurfaceMatchesSnapshot()
    {
        // One snapshot for both assemblies, so moving a type between the core and the Windows host is not an API change.
        string actual = Describe(typeof(UiBuilder).Assembly, typeof(WindowsUiWindow).Assembly);
        string snapshotPath = Path.Combine(SourceDirectory(), "PublicApi", SnapshotFile);

        if (Environment.GetEnvironmentVariable("SCRATCHGROUND_UPDATE_API") == "1")
        {
            File.WriteAllText(snapshotPath, actual);
        }

        Assert.True(File.Exists(snapshotPath), $"Missing {snapshotPath}; run with SCRATCHGROUND_UPDATE_API=1.");
        string expected = File.ReadAllText(snapshotPath).ReplaceLineEndings("\n");
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void BrowserHostSurfaceMatchesSnapshot()
    {
        // The browser host's own types; the core types it uses are covered by the snapshot above.
        string actual = Describe(typeof(BrowserUiHost).Assembly);
        string snapshotPath = Path.Combine(SourceDirectory(), "PublicApi", "ScratchGround.Ui.Browser.api.txt");

        if (Environment.GetEnvironmentVariable("SCRATCHGROUND_UPDATE_API") == "1")
        {
            File.WriteAllText(snapshotPath, actual);
        }

        Assert.True(File.Exists(snapshotPath), $"Missing {snapshotPath}; run with SCRATCHGROUND_UPDATE_API=1.");
        string expected = File.ReadAllText(snapshotPath).ReplaceLineEndings("\n");
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void KitSurfaceMatchesSnapshot()
    {
        // The opt-in kit (both halves) is versioned with the library, so its surface is guarded the same way.
        string actual = Describe(typeof(ScratchGround.Kit.KitTheme).Assembly, typeof(ScratchGround.Kit.KitWindowState).Assembly);
        string snapshotPath = Path.Combine(SourceDirectory(), "PublicApi", "ScratchGround.Kit.api.txt");

        if (Environment.GetEnvironmentVariable("SCRATCHGROUND_UPDATE_API") == "1")
        {
            File.WriteAllText(snapshotPath, actual);
        }

        Assert.True(File.Exists(snapshotPath), $"Missing {snapshotPath}; run with SCRATCHGROUND_UPDATE_API=1.");
        string expected = File.ReadAllText(snapshotPath).ReplaceLineEndings("\n");
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void CoreHasNoWindowsTypes()
    {
        // The shared core is what every platform host builds on; Windows-named types belong in the Windows host.
        Assert.NotEqual(typeof(UiBuilder).Assembly, typeof(WindowsUiWindow).Assembly);
        Assert.DoesNotContain(typeof(UiBuilder).Assembly.GetExportedTypes(), type => type.Name.StartsWith("Windows"));
    }

    private static string Describe(params Assembly[] assemblies)
    {
        const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance |
                                     BindingFlags.Static | BindingFlags.DeclaredOnly;
        var lines = new List<string>();
        foreach (Type type in assemblies.SelectMany(assembly => assembly.GetExportedTypes()))
        {
            lines.Add($"type {Kind(type)} {type.FullName}" +
                      (type.BaseType is { } baseType && baseType != typeof(object) && baseType != typeof(ValueType) &&
                       baseType != typeof(Enum)
                          ? $" : {baseType.FullName}"
                          : ""));
            foreach (MemberInfo member in type.GetMembers(Members))
            {
                if (IsVisible(member))
                {
                    lines.Add($"  {type.FullName} :: {member.MemberType} {member}");
                }
            }
        }

        lines.Sort(StringComparer.Ordinal);
        var text = new StringBuilder();
        foreach (string line in lines)
        {
            text.Append(line).Append('\n');
        }

        return text.ToString();
    }

    private static string Kind(Type type) =>
        type.IsEnum ? "enum" : type.IsInterface ? "interface" : type.IsValueType ? "struct" :
        type.IsAbstract && type.IsSealed ? "static class" : type.IsAbstract ? "abstract class" :
        type.IsSealed ? "sealed class" : "class";

    private static bool IsVisible(MemberInfo member) => member switch
    {
        MethodBase method => method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly,
        FieldInfo field => field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly,
        PropertyInfo property => property.GetAccessors(nonPublic: true).Any(accessor =>
            accessor.IsPublic || accessor.IsFamily || accessor.IsFamilyOrAssembly),
        EventInfo @event => @event.AddMethod is { } add && (add.IsPublic || add.IsFamily || add.IsFamilyOrAssembly),
        Type nested => nested.IsNestedPublic || nested.IsNestedFamily || nested.IsNestedFamORAssem,
        _ => false
    };

    private static string SourceDirectory([System.Runtime.CompilerServices.CallerFilePath] string path = "") =>
        Path.GetDirectoryName(path)!;
}
