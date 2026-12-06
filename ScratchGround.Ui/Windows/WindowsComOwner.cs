using Windows.Win32.System.Com;

namespace ScratchGround;

internal sealed unsafe class WindowsComOwner : IDisposable
{
    private readonly List<nint> pointers = [];

    public T* Add<T>(T* pointer)
        where T : unmanaged
    {
        if (pointer is not null && !pointers.Contains((nint)pointer))
        {
            pointers.Add((nint)pointer);
        }

        return pointer;
    }

    public static void Release<T>(T* pointer)
        where T : unmanaged
    {
        if (pointer is not null)
        {
            ((IUnknown*)pointer)->Release();
        }
    }

    public static void Release(nint pointer)
    {
        if (pointer != 0)
        {
            ((IUnknown*)pointer)->Release();
        }
    }

    public void Dispose()
    {
        for (int index = pointers.Count - 1; index >= 0; index--)
        {
            ((IUnknown*)pointers[index])->Release();
        }

        pointers.Clear();
    }
}