using Windows.Win32;
using Windows.Win32.Foundation;

namespace ScratchGround;

/// <summary>Pixel format of a Windows DXGI shared GPU texture.</summary>
public enum SharedTextureFormat
{
    R8G8B8A8Premultiplied,
    B8G8R8A8Premultiplied
}

/// <summary>
/// Immutable frame descriptor referencing a GPU texture owned by a <see cref="SharedTextureSurface"/>.
/// Equality includes <see cref="Version"/> so dirty-region diffing detects newly presented frames.
/// </summary>
public sealed class SharedTextureFrame : IEquatable<SharedTextureFrame>
{
    internal SharedTextureFrame(
        SharedTextureSurface owner,
        ulong textureId,
        int width,
        int height,
        SharedTextureFormat format,
        ulong version)
    {
        Owner = owner;
        TextureId = textureId;
        Width = width;
        Height = height;
        Format = format;
        Version = version;
    }

    internal SharedTextureSurface Owner { get; }

    public ulong TextureId { get; }
    public int Width { get; }
    public int Height { get; }
    public SharedTextureFormat Format { get; }
    public ulong Version { get; }

    public bool Equals(SharedTextureFrame? other) =>
        other is not null &&
        ReferenceEquals(Owner, other.Owner) &&
        TextureId == other.TextureId &&
        Width == other.Width &&
        Height == other.Height &&
        Format == other.Format &&
        Version == other.Version;

    public override bool Equals(object? obj) => obj is SharedTextureFrame other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(
            System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Owner),
            TextureId,
            Width,
            Height,
            Format,
            Version);
}

/// <summary>
/// Owns a Windows NT shared GPU texture handle (such as a D3D12/D3D11 shared texture from an external
/// compositor process) and produces versioned <see cref="SharedTextureFrame"/> descriptors for Direct2D
/// zero-copy presentation. Must be updated and disposed on the owning UI thread.
/// </summary>
public sealed class SharedTextureSurface : IDisposable
{
    private nint sharedHandle;
    private ulong version;
    private bool disposed;

    public SharedTextureFrame? CurrentFrame { get; private set; }
    public bool HasOpenFailure { get; private set; }
    public int LastOpenFailureHResult { get; private set; }

    internal nint SharedHandle => sharedHandle;

    /// <summary>
    /// Replaces the owned shared NT handle with <paramref name="ownedSharedHandle"/> and closes any previous handle.
    /// Ownership of <paramref name="ownedSharedHandle"/> transfers to this surface even if an exception is thrown.
    /// </summary>
    public SharedTextureFrame Update(
        nint ownedSharedHandle,
        ulong textureId,
        int width,
        int height,
        SharedTextureFormat format = SharedTextureFormat.R8G8B8A8Premultiplied)
    {
        if (disposed)
        {
            CloseNativeHandle(ownedSharedHandle);
            throw new ObjectDisposedException(nameof(SharedTextureSurface));
        }

        if (ownedSharedHandle == 0)
        {
            throw new ArgumentException("Shared texture handle must be non-zero.", nameof(ownedSharedHandle));
        }

        if (width <= 0)
        {
            CloseNativeHandle(ownedSharedHandle);
            throw new ArgumentOutOfRangeException(nameof(width), "Width must be positive.");
        }

        if (height <= 0)
        {
            CloseNativeHandle(ownedSharedHandle);
            throw new ArgumentOutOfRangeException(nameof(height), "Height must be positive.");
        }

        CloseCurrentHandle();
        sharedHandle = ownedSharedHandle;
        version++;
        HasOpenFailure = false;
        LastOpenFailureHResult = 0;

        var frame = new SharedTextureFrame(this, textureId, width, height, format, version);
        CurrentFrame = frame;
        return frame;
    }

    /// <summary>Releases the currently held shared handle and clears <see cref="CurrentFrame"/>.</summary>
    public void Clear()
    {
        CloseCurrentHandle();
        CurrentFrame = null;
        HasOpenFailure = false;
        LastOpenFailureHResult = 0;
    }

    internal void RecordOpenFailure(int hresult)
    {
        HasOpenFailure = true;
        LastOpenFailureHResult = hresult;
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        CloseCurrentHandle();
        CurrentFrame = null;
        GC.SuppressFinalize(this);
    }

    ~SharedTextureSurface()
    {
        CloseCurrentHandle();
    }

    private void CloseCurrentHandle()
    {
        nint handle = Interlocked.Exchange(ref sharedHandle, 0);
        CloseNativeHandle(handle);
    }

    private static void CloseNativeHandle(nint handle)
    {
        if (handle != 0)
        {
            PInvoke.CloseHandle(new HANDLE(handle));
        }
    }
}
