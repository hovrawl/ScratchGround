using System.Reflection;
using ScratchGround;
using ScratchGround.Dock;

namespace ScratchGround.Tests;

public class LibraryBoundaryTests
{
    [Fact]
    public void ReusableUiTypesBelongToStandaloneLibraryWithoutApplicationDependency()
    {
        Assembly library = typeof(UiBuilder).Assembly;

        Assert.Equal("ScratchGround.Ui", library.GetName().Name);
        Assert.Same(library, typeof(ClayLayoutAdapter).Assembly);
        Assert.Same(library, typeof(ElementPresentation).Assembly);
        Assert.Same(library, typeof(ScalarTransition).Assembly);
        Assert.Same(library, typeof(BoundsTransition).Assembly);
        Assert.Same(library, typeof(ScalarKeyframeCurve).Assembly);
        Assert.Same(library, typeof(WindowsUiHotKey).Assembly);
        Assert.Same(library, typeof(WindowsUiSurfacePresentation).Assembly);
        Assert.Same(library, typeof(WindowsUiSurfaceAnimation).Assembly);
        Assert.Same(library, typeof(WindowsUiAnimationTrack).Assembly);
        Assert.Same(library, typeof(TextBuffer).Assembly);
        Assert.Same(library, typeof(TextSelectionModel).Assembly);
        Assert.Same(library, typeof(ClickCounter).Assembly);
        Assert.Same(library, typeof(CaretBlinkModel).Assembly);
        Assert.Same(library, typeof(TextNavigation).Assembly);
        Assert.Same(library, typeof(ScrollModel).Assembly);
        Assert.Same(library, typeof(Utf16Input).Assembly);
        Assert.Same(library, typeof(WordSelection).Assembly);
        Assert.Same(library, typeof(LineSelection).Assembly);
        Assert.DoesNotContain(library.GetReferencedAssemblies(), reference => reference.Name == "ScratchGround");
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
        Assembly library = typeof(UiBuilder).Assembly;
        Assert.Same(library, typeof(WindowsUiHost).Assembly);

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