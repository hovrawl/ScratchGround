using System.Reflection;
using ScratchGround;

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
        Assert.DoesNotContain(library.GetReferencedAssemblies(), reference => reference.Name == "ScratchGround");
    }

    [Fact]
    public void ApplicationHelpersRemainOutsideTheReusableLibrary()
    {
        Assembly application = typeof(TileDrawing).Assembly;

        Assert.Equal("ScratchGround", application.GetName().Name);
        Assert.Same(application, typeof(PixelSnap).Assembly);
        Assert.Same(application, typeof(Presentation).Assembly);
        Assert.Same(application, typeof(TileSelection).Assembly);
    }
}