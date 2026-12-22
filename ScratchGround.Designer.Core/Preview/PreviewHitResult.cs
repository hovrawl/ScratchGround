using ScratchGround;

namespace ScratchGround.Designer.Preview;

internal sealed record PreviewHitResult(
    string ElementPath,
    string? Action,
    DrawRect ArtboardBounds,
    bool IsOverlay = false,
    string? OverlayId = null);
