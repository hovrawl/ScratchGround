using Microsoft.Win32.SafeHandles;

namespace ScratchGround;

/// <summary>Pixel format of a Windows DXGI shared GPU texture.</summary>
/// <remarks>Pass the format the texture was created with; otherwise the renderer cannot open it and draws nothing.</remarks>
public enum SharedTextureFormat
{
    /// <summary>DXGI_FORMAT_R8G8B8A8_UNORM with premultiplied alpha. The default.</summary>
    R8G8B8A8Premultiplied,
    /// <summary>DXGI_FORMAT_B8G8R8A8_UNORM with premultiplied alpha.</summary>
    B8G8R8A8Premultiplied
}

/// <summary>
/// Immutable frame descriptor referencing a GPU texture owned by a <see cref="SharedTextureSurface"/>.
/// Equality includes <see cref="Version"/> so dirty-region diffing detects newly presented frames.
/// </summary>
/// <remarks>Get one from <see cref="SharedTextureSurface.Update"/> and show it with <see cref="ElementOptions.SharedTexture"/>.</remarks>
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

    /// <summary>The texture id given to <see cref="SharedTextureSurface.Update"/>.</summary>
    /// <remarks>
    /// The renderer keeps each opened texture per surface and id. A non-zero id it has seen before reuses that
    /// texture without opening the new handle, so give each distinct texture its own id (for example its index in a
    /// set of shared textures) and reuse an id only for the same texture. With 0, every new frame opens its handle.
    /// </remarks>
    public ulong TextureId { get; }
    /// <summary>Width in pixels of the region drawn, from the texture's top-left corner.</summary>
    public int Width { get; }
    /// <summary>Height in pixels of the region drawn, from the texture's top-left corner.</summary>
    public int Height { get; }
    /// <summary>The texture's pixel format.</summary>
    public SharedTextureFormat Format { get; }
    /// <summary>Counts up with each <see cref="SharedTextureSurface.Update"/> of the owning surface.</summary>
    public ulong Version { get; }

    /// <summary>Whether <paramref name="other"/> is the same surface, texture, size, format and version.</summary>
    /// <param name="other">The frame to compare with.</param>
    /// <returns>True when every value matches and both come from the same surface.</returns>
    public bool Equals(SharedTextureFrame? other) =>
        other is not null &&
        ReferenceEquals(Owner, other.Owner) &&
        TextureId == other.TextureId &&
        Width == other.Width &&
        Height == other.Height &&
        Format == other.Format &&
        Version == other.Version;

    /// <summary>Whether <paramref name="obj"/> is an equal <see cref="SharedTextureFrame"/>.</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns>True when <paramref name="obj"/> is a frame equal to this one.</returns>
    public override bool Equals(object? obj) => obj is SharedTextureFrame other && Equals(other);

    /// <summary>A hash of the surface, texture, size, format and version.</summary>
    /// <returns>The hash code.</returns>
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
/// <remarks>
/// The surface owns the handle it was given: it closes it when a newer one replaces it, on <see cref="Clear"/>,
/// on <see cref="Dispose"/>, and from the finalizer if it was never disposed. Do not close a handle after passing
/// it in, and duplicate it first if your code still needs its own copy. Dispose the surface when the texture
/// source goes away.
/// </remarks>
public sealed class SharedTextureSurface : IDisposable
{
    private nint sharedHandle;
    private ulong version;
    private bool disposed;

    /// <summary>The frame from the last <see cref="Update"/>, or null before it and after <see cref="Clear"/> or <see cref="Dispose"/>.</summary>
    public SharedTextureFrame? CurrentFrame { get; private set; }
    /// <summary>
    /// True when the renderer could not open the current handle as a texture, so the frame draws nothing.
    /// <see cref="Update"/> and <see cref="Clear"/> reset it.
    /// </summary>
    public bool HasOpenFailure { get; private set; }
    /// <summary>The HRESULT of the last failed open, or 0 when there has been none since the last update.</summary>
    public int LastOpenFailureHResult { get; private set; }

    internal nint SharedHandle => sharedHandle;

    /// <summary>
    /// Replaces the owned shared NT handle with <paramref name="ownedSharedHandle"/> and closes any previous handle.
    /// Ownership of <paramref name="ownedSharedHandle"/> transfers to this surface even if an exception is thrown.
    /// </summary>
    /// <param name="ownedSharedHandle">
    /// An NT shared handle to a D3D11 or D3D12 texture (one that <c>ID3D11Device1::OpenSharedResource1</c> can open).
    /// The surface closes it.
    /// </param>
    /// <param name="textureId">
    /// An id for the texture behind the handle; see <see cref="SharedTextureFrame.TextureId"/>. Pass 0 to open the
    /// handle again for this frame.
    /// </param>
    /// <param name="width">Width in pixels of the region to draw, from the texture's top-left corner; above 0.</param>
    /// <param name="height">Height in pixels of the region to draw, from the texture's top-left corner; above 0.</param>
    /// <param name="format">The texture's pixel format.</param>
    /// <returns>The new frame, also stored in <see cref="CurrentFrame"/>.</returns>
    /// <exception cref="ObjectDisposedException">The surface was disposed; the handle is closed.</exception>
    /// <exception cref="ArgumentException"><paramref name="ownedSharedHandle"/> is 0.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="width"/> or <paramref name="height"/> is 0 or less; the handle is closed.
    /// </exception>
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

    /// <summary>Closes the shared handle and clears <see cref="CurrentFrame"/>. Later calls to <see cref="Update"/> throw.</summary>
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

    /// <summary>Closes the shared handle if the surface was never disposed.</summary>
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
        // A DXGI shared handle is a Windows kernel handle, closed with CloseHandle. SafeWaitHandle closes its handle
        // that way on Windows, which keeps this shared core free of Win32 bindings. Shared textures only exist on
        // Windows, so no other platform has a handle to close.
        if (handle != 0 && OperatingSystem.IsWindows())
        {
            new SafeWaitHandle(handle, ownsHandle: true).Dispose();
        }
    }
}
