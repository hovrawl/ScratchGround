using System.Runtime.InteropServices;

namespace ScratchGround;

internal sealed class WindowsComOwner : IDisposable
{
    private readonly List<object> objects = [];

    public T Add<T>(T value)
        where T : class
    {
        if (!objects.Any(existing => ReferenceEquals(existing, value)))
        {
            objects.Add(value);
        }

        return value;
    }

    public void Dispose()
    {
        for (int index = objects.Count - 1; index >= 0; index--)
        {
            Marshal.FinalReleaseComObject(objects[index]);
        }

        objects.Clear();
    }
}