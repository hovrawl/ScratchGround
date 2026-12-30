namespace ScratchGround.Testing;

/// <summary>A step that couldn't be done, or an exception the app threw during one. The message ends with the steps
/// that led there and the elements on screen.</summary>
public sealed class HeadlessAppException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">What went wrong, then the steps and the tree.</param>
    /// <param name="innerException">The app's own exception, when it threw one.</param>
    public HeadlessAppException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
