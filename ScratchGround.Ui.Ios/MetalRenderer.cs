using System.Numerics;
using System.Runtime.InteropServices;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using Metal;

namespace ScratchGround;

/// <summary>Draws frames of quads into a view's Metal layer. One instanced draw call per batch, one shader pair for
/// everything, and up to three frames on their way to the screen at once.</summary>
internal sealed class MetalRenderer : IMetalTextures, IDisposable
{
    private const int FramesAhead = 3;

    // The device, queue and compiled shaders are costly to make and safe to share, so every view uses the same ones.
    private static readonly Lazy<Shared> Common = new(() => new Shared());

    private readonly Shared shared = Common.Value;
    private readonly CAMetalLayer layer;
    private readonly IMTLBuffer?[] buffers = new IMTLBuffer?[FramesAhead];
    private readonly SemaphoreSlim room = new(FramesAhead);
    private readonly Dictionary<int, IMTLTexture> textures = [];
    private readonly List<IMTLTexture> leaving = [];
    private readonly MetalImages images;
    private readonly MetalQuadBuilder builder;
    private int nextTexture;
    private int nextBuffer;

    internal MetalRenderer(CAMetalLayer layer, bool opaque, TextLineService text, CoreInk ink)
    {
        this.layer = layer;
        layer.Device = shared.Device;
        layer.PixelFormat = MTLPixelFormat.BGRA8Unorm;
        layer.FramebufferOnly = true;
        layer.Opaque = opaque;
        // Colours are plain sRGB bytes, as on the other hosts, and blend that way.
        using CGColorSpace? srgb = CGColorSpace.CreateSrgb();
        layer.ColorSpace = srgb;
        images = new MetalImages(this);
        builder = new MetalQuadBuilder(images, text, ink);
    }

    /// <summary>Draws the frame and hands it to the screen.</summary>
    /// <returns>False when the layer had nothing to draw into just now; try again on the next frame.</returns>
    internal unsafe bool Draw(IReadOnlyList<DrawCommand> commands, int pixelWidth, int pixelHeight, float pixelsPerDip, DrawColor? clear)
    {
        images.BeginFrame();
        builder.Build(commands, pixelWidth, pixelHeight, pixelsPerDip);

        room.Wait();
        bool sent = false;
        try
        {
            using ICAMetalDrawable? drawable = layer.NextDrawable();
            using IMTLCommandBuffer? work = drawable is null ? null : shared.Queue.CommandBuffer();
            if (drawable is null || work is null)
            {
                return false;
            }

            ReadOnlySpan<MetalQuad> quads = builder.Quads;
            IMTLBuffer data = BufferFor(quads.Length * MetalQuad.Bytes);
            MemoryMarshal.AsBytes(quads).CopyTo(new Span<byte>((void*)data.Contents, quads.Length * MetalQuad.Bytes));

            using var pass = new MTLRenderPassDescriptor();
            MTLRenderPassColorAttachmentDescriptor target = pass.ColorAttachments[0];
            target.Texture = drawable.Texture;
            target.LoadAction = MTLLoadAction.Clear;
            target.StoreAction = MTLStoreAction.Store;
            target.ClearColor = clear is { } c ? new MTLClearColor(c.R * c.A, c.G * c.A, c.B * c.A, c.A) : new MTLClearColor(0, 0, 0, 0);

            using IMTLRenderCommandEncoder encoder = work.CreateRenderCommandEncoder(pass);
            encoder.SetRenderPipelineState(shared.Pipeline);
            var surface = new Vector2(pixelWidth, pixelHeight);
            encoder.SetVertexBytes((nint)(&surface), (nuint)sizeof(Vector2), 1);
            encoder.SetVertexBuffer(data, 0, 0);
            encoder.SetFragmentBuffer(data, 0, 0);
            foreach (MetalBatch batch in builder.Batches)
            {
                IMTLTexture texture = textures.GetValueOrDefault(batch.Texture, shared.Blank);
                encoder.SetFragmentTexture(texture, 0);
                // The instance number starts at the batch's first quad, so the shaders index the same buffer.
                encoder.DrawPrimitives(MTLPrimitiveType.TriangleStrip, 0, 4, (nuint)batch.Count, (nuint)batch.First);
            }

            encoder.EndEncoding();
            work.AddCompletedHandler(_ => room.Release());
            work.PresentDrawable(drawable);
            work.Commit();
            sent = true;
            return true;
        }
        finally
        {
            if (!sent)
            {
                room.Release();
            }

            // The command buffer keeps what it uses, so these can go as soon as it has been sent.
            foreach (IMTLTexture texture in leaving)
            {
                texture.Dispose();
            }

            leaving.Clear();
        }
    }

    private IMTLBuffer BufferFor(int bytes)
    {
        nextBuffer = (nextBuffer + 1) % FramesAhead;
        IMTLBuffer? buffer = buffers[nextBuffer];
        if (buffer is null || buffer.Length < (nuint)bytes)
        {
            buffer?.Dispose();
            int size = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(bytes, 16 * 1024));
            buffer = shared.Device.CreateBuffer((nuint)size, MTLResourceOptions.StorageModeShared)
                     ?? throw new InvalidOperationException("Metal has no memory for the frame.");
            buffers[nextBuffer] = buffer;
        }

        return buffer;
    }

    int IMetalTextures.Create(int width, int height)
    {
        textures[++nextTexture] = shared.CreateTexture(width, height);
        return nextTexture;
    }

    unsafe void IMetalTextures.Write(int texture, int x, int y, PixelImage image)
    {
        fixed (byte* pixels = image.Pixels)
        {
            textures[texture].ReplaceRegion(MTLRegion.Create2D((nuint)x, (nuint)y, (nuint)image.Width, (nuint)image.Height), 0,
                (nint)pixels, (nuint)image.Stride);
        }
    }

    void IMetalTextures.Release(int texture)
    {
        if (textures.Remove(texture, out IMTLTexture? held))
        {
            leaving.Add(held);
        }
    }

    public void Dispose()
    {
        // Let the frames on their way finish: their handlers release the room.
        for (int i = 0; i < FramesAhead; i++)
        {
            room.Wait(1000);
        }

        foreach (IMTLTexture texture in textures.Values.Concat(leaving))
        {
            texture.Dispose();
        }

        textures.Clear();
        leaving.Clear();
        foreach (IMTLBuffer? buffer in buffers)
        {
            buffer?.Dispose();
        }
    }

    private sealed class Shared
    {
        internal Shared()
        {
            Device = MTLDevice.SystemDefault ?? throw new PlatformNotSupportedException("This device has no Metal.");
            Queue = Device.CreateCommandQueue() ?? throw new InvalidOperationException("Metal gave no command queue.");
            using var options = new MTLCompileOptions();
            using IMTLLibrary library = Device.CreateLibrary(MetalShaders.Source, options, out NSError? error)
                                        ?? throw new InvalidOperationException("The shaders didn't compile: " + error?.LocalizedDescription);
            using var description = new MTLRenderPipelineDescriptor();
            description.VertexFunction = library.CreateFunction("quad_vertex");
            description.FragmentFunction = library.CreateFunction("quad_fragment");
            MTLRenderPipelineColorAttachmentDescriptor target = description.ColorAttachments[0];
            target.PixelFormat = MTLPixelFormat.BGRA8Unorm;
            // Colours are premultiplied.
            target.BlendingEnabled = true;
            target.SourceRgbBlendFactor = target.SourceAlphaBlendFactor = MTLBlendFactor.One;
            target.DestinationRgbBlendFactor = target.DestinationAlphaBlendFactor = MTLBlendFactor.OneMinusSourceAlpha;
            Pipeline = Device.CreateRenderPipelineState(description, out error)
                       ?? throw new InvalidOperationException("The pipeline wasn't made: " + error?.LocalizedDescription);
            Blank = CreateTexture(1, 1);
        }

        internal IMTLDevice Device { get; }
        internal IMTLCommandQueue Queue { get; }
        internal IMTLRenderPipelineState Pipeline { get; }

        /// <summary>Stands in where a batch has no image: a shader's texture can't be left out.</summary>
        internal IMTLTexture Blank { get; }

        internal IMTLTexture CreateTexture(int width, int height)
        {
            using MTLTextureDescriptor description = MTLTextureDescriptor.CreateTexture2DDescriptor(
                MTLPixelFormat.BGRA8Unorm, (nuint)width, (nuint)height, mipmapped: false);
            description.Usage = MTLTextureUsage.ShaderRead;
            return Device.CreateTexture(description) ?? throw new InvalidOperationException($"Metal has no memory for a {width} by {height} picture.");
        }
    }
}
