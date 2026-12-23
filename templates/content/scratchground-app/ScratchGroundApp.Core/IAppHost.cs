namespace ScratchGroundApp;

/// <summary>What the scene asks of the window or page it runs in. Each host gives its own.</summary>
public interface IAppHost
{
    /// <summary>True when the scene draws its own title bar and window buttons (a borderless Windows window); false in
    /// a browser, where the page has none.</summary>
    bool HasWindowControls { get; }

    /// <summary>Asks for a new frame after a change the host didn't see, such as work that finished later.</summary>
    void Invalidate();

    /// <summary>Closes the window.</summary>
    void Close();

    /// <summary>Minimises the window.</summary>
    void Minimize();

    /// <summary>Moves the window by a distance in DIPs; returns true when it moved.</summary>
    bool MoveBy(float deltaX, float deltaY);
}
