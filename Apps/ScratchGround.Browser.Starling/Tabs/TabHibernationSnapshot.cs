namespace ScratchGround.Browser.Starling.Tabs;

public sealed record TabHibernationSnapshot(
    string Url,
    string Title,
    double ScrollX,
    double ScrollY,
    IReadOnlyList<string> History,
    int HistoryIndex,
    PixelImage? LastPreviewFrame);
