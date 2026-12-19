using System.Reflection;
using ScratchGround;
using ScratchGround.Dock;

namespace ScratchGround.Tests;

public class LibraryBoundaryTests
{
    [Fact]
    public void ReusableUiTypesBelongToStandaloneLibraryWithoutApplicationDependency()
    {
        Assembly core = typeof(UiBuilder).Assembly;
        Assembly windows = typeof(WindowsUiHost).Assembly;

        Assert.Equal("ScratchGround.Ui.Core", core.GetName().Name);
        Assert.Equal("ScratchGround.Ui", windows.GetName().Name);
        Assert.Same(core, typeof(ClayLayoutAdapter).Assembly);
        Assert.Same(core, typeof(ElementPresentation).Assembly);
        Assert.Same(core, typeof(ScalarTransition).Assembly);
        Assert.Same(core, typeof(BoundsTransition).Assembly);
        Assert.Same(core, typeof(ScalarKeyframeCurve).Assembly);
        Assert.Same(windows, typeof(WindowsUiHotKey).Assembly);
        Assert.Same(windows, typeof(WindowsUiSurfacePresentation).Assembly);
        Assert.Same(windows, typeof(WindowsUiSurfaceAnimation).Assembly);
        Assert.Same(windows, typeof(WindowsUiAnimationTrack).Assembly);
        Assert.Same(core, typeof(TextBuffer).Assembly);
        Assert.Same(core, typeof(TextSelectionModel).Assembly);
        Assert.Same(core, typeof(ClickCounter).Assembly);
        Assert.Same(core, typeof(CaretBlinkModel).Assembly);
        Assert.Same(core, typeof(TextNavigation).Assembly);
        Assert.Same(core, typeof(ScrollModel).Assembly);
        Assert.Same(core, typeof(Utf16Input).Assembly);
        Assert.Same(core, typeof(WordSelection).Assembly);
        Assert.Same(core, typeof(LineSelection).Assembly);
        Assert.DoesNotContain(core.GetReferencedAssemblies(), reference => reference.Name == "ScratchGround");
        Assert.DoesNotContain(windows.GetReferencedAssemblies(), reference => reference.Name == "ScratchGround");
    }

    [Fact]
    public void SharedCoreDependsOnNoPlatformHost()
    {
        // Every platform host builds on the core, so the core must not reach back into any of them.
        Assembly core = typeof(UiBuilder).Assembly;
        Assert.DoesNotContain(core.GetReferencedAssemblies(),
            reference => reference.Name is not null && reference.Name.StartsWith("ScratchGround.Ui", StringComparison.Ordinal));
    }

    [Fact]
    public void ApplicationHelpersRemainOutsideTheReusableLibrary()
    {
        Assembly application = typeof(TileDrawing).Assembly;
        Assembly dock = typeof(DockScene).Assembly;

        Assert.Equal("ScratchGround", application.GetName().Name);
        Assert.Same(application, typeof(PixelSnap).Assembly);
        Assert.Same(application, typeof(Presentation).Assembly);
        Assert.Same(application, typeof(TileSelection).Assembly);
        Assert.Same(application, typeof(DockFocusModel).Assembly);
        Assert.NotSame(application, dock);
        Assert.Same(dock, typeof(DockVisibility).Assembly);
    }

    [Fact]
    public void ManagedWindowsHostBelongsToTheLibraryAndKeepsGeneratedTypesPrivate()
    {
        Assembly library = typeof(WindowsUiHost).Assembly;
        Assert.Equal("ScratchGround.Ui", library.GetName().Name);

        Type[] publicApiTypes = typeof(WindowsUiHost).GetConstructors()
            .SelectMany(constructor => constructor.GetParameters().Select(parameter => parameter.ParameterType))
            .Concat(typeof(WindowsUiHost)
                .GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public |
                            BindingFlags.DeclaredOnly)
                .SelectMany(method =>
                    method.GetParameters().Select(parameter => parameter.ParameterType).Append(method.ReturnType)))
            .Concat(typeof(WindowsUiHost)
                .GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public |
                               BindingFlags.DeclaredOnly)
                .Select(property => property.PropertyType))
            .Concat(typeof(WindowsUiHostOptions).GetProperties().Select(property => property.PropertyType))
            .Concat(typeof(WindowsUiHostCallbacks).GetProperties().Select(property => property.PropertyType))
            .SelectMany(ExpandType)
            .ToArray();

        Assert.DoesNotContain(publicApiTypes,
            type => type.Namespace?.StartsWith("Windows.Win32", StringComparison.Ordinal) == true);
        Assert.DoesNotContain(library.GetReferencedAssemblies(), reference => reference.Name == "ScratchGround");
    }

    private static IEnumerable<Type> ExpandType(Type type)
    {
        yield return type;
        if (type.HasElementType && type.GetElementType() is { } elementType)
        {
            foreach (Type nested in ExpandType(elementType))
            {
                yield return nested;
            }
        }

        foreach (Type argument in type.GetGenericArguments())
        {
            foreach (Type nested in ExpandType(argument))
            {
                yield return nested;
            }
        }
    }
}