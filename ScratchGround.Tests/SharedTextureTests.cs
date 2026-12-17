using ScratchGround;

namespace ScratchGround.Tests;

public sealed class SharedTextureTests
{
    [Fact]
    public void SharedTextureCommand_DirtyRegionDetectsVersionChanges()
    {
        using var surface = new SharedTextureSurface();
        var frame1 = new SharedTextureFrame(surface, textureId: 1, width: 640, height: 480, SharedTextureFormat.R8G8B8A8Premultiplied, version: 1);
        var frame2 = new SharedTextureFrame(surface, textureId: 1, width: 640, height: 480, SharedTextureFormat.R8G8B8A8Premultiplied, version: 2);

        DrawRect bounds = new(10, 20, 200, 150);
        DrawCommand[] cmd1 = [new SharedTextureCommand(bounds, frame1)];
        DrawCommand[] cmd1Same = [new SharedTextureCommand(bounds, frame1)];
        DrawCommand[] cmd2 = [new SharedTextureCommand(bounds, frame2)];

        DirtyRegionResult unchanged = FrameDirtyRegion.Compute(cmd1, cmd1Same, 800, 600, 96);
        Assert.Equal(DirtyRegionKind.Unchanged, unchanged.Kind);

        DirtyRegionResult changed = FrameDirtyRegion.Compute(cmd1, cmd2, 800, 600, 96);
        Assert.Equal(DirtyRegionKind.Partial, changed.Kind);
        Assert.True(changed.Rect.Width > 0 && changed.Rect.Height > 0);
    }
}
