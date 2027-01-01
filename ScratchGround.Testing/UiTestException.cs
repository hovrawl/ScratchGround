namespace ScratchGround.Testing;

/// <summary>A step that couldn't be done, or an exception the app threw during one. The message ends with the steps
/// that led there and the elements on screen.</summary>
public sealed class UiTestException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">What went wrong, then the steps and the tree.</param>
    /// <param name="innerException">The app's own exception, when it threw one.</param>
    public UiTestException(string message, Exception? innerException = null)
        : base(message, innerException) => Problem = message;

    internal UiTestException(string problem, string message, Exception? innerException)
        : base(message, innerException) => Problem = problem;

    /// <summary>What went wrong, without the steps and the elements on screen.</summary>
    public string Problem { get; }
}
