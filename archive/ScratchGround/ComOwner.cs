using System.Runtime.InteropServices;

namespace ScratchGround;

/// <summary>
/// Releases the COM objects it owns, in reverse order of registration, when disposed.
/// Casting a COM wrapper to another interface returns the same object, so each object is
/// registered (and released) once.
/// </summary>
internal sealed class ComOwner : IDisposable
{
    private readonly List<object> items = [];

    public T Add<T>(T comObject)
        where T : class
    {
        if (!items.Any(existing => ReferenceEquals(existing, comObject)))
        {
            items.Add(comObject);
        }

        return comObject;
    }

    public void Dispose()
    {
        for (int i = items.Count - 1; i >= 0; i--)
        {
            Marshal.FinalReleaseComObject(items[i]);
        }

        items.Clear();
    }
}
