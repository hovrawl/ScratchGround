using Windows.Win32;
using Windows.Win32.Graphics.Imaging;
using Windows.Win32.System.Com;

namespace ScratchGround;

/// <summary>Decodes image files (PNG, JPEG, BMP, GIF and any other format with a Windows Imaging Component codec
/// installed) into a <see cref="PixelImage"/> for <see cref="ElementImage"/>.</summary>
/// <remarks>Only the first frame is decoded. EXIF orientation, animation and colour profiles are ignored; apply them
/// yourself if you need them.</remarks>
public static unsafe class WindowsImageDecoder
{
    /// <summary>The default pixel limit for <see cref="Decode"/>: 16,777,216 pixels (4096 x 4096), about 64 MB
    /// decoded.</summary>
    public const int DefaultMaximumPixelCount = 16_777_216;

    /// <summary>Decodes encoded image bytes on the calling thread.</summary>
    /// <param name="encodedImage">The whole image file's bytes.</param>
    /// <param name="maximumPixelCount">The most pixels (width times height) to accept; larger images throw instead of
    /// allocating. Above 0.</param>
    /// <returns>The first frame as premultiplied 32-bit BGRA pixels.</returns>
    /// <remarks>Decoding can take a while for large images; run it on a background thread and hand the result to the
    /// UI thread, then call <see cref="WindowsUiHost.PostInvalidate"/>. Bytes no installed codec can read, or corrupt
    /// data, throw the exception Windows reports for the failure (usually a
    /// <see cref="System.Runtime.InteropServices.COMException"/>).</remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maximumPixelCount"/> is 0 or less.</exception>
    /// <exception cref="ArgumentException"><paramref name="encodedImage"/> is empty, or the image is larger than
    /// <paramref name="maximumPixelCount"/> or has a zero width or height.</exception>
    public static PixelImage Decode(ReadOnlySpan<byte> encodedImage,
        int maximumPixelCount = DefaultMaximumPixelCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumPixelCount);
        if (encodedImage.IsEmpty)
        {
            throw new ArgumentException("Encoded image bytes are required.", nameof(encodedImage));
        }

        var initialized = PInvoke.CoInitializeEx(null, COINIT.COINIT_APARTMENTTHREADED);
        // Decoding also works in an existing MTA; do not uninitialize an apartment we did not initialize.
        bool uninitialize = initialized.Value >= 0;
        if (!uninitialize && initialized.Value != unchecked((int)0x80010106))
        {
            initialized.ThrowOnFailure();
        }

        try
        {
            byte[] encodedBytes = encodedImage.ToArray();
            // WIC retains this memory until the stream is released; keep the marshalled array pinned throughout.
            fixed (byte* encoded = encodedBytes)
            {
                using var owner = new WindowsComOwner();
                Guid clsid = PInvoke.CLSID_WICImagingFactory;
                Guid iid = IWICImagingFactory.IID_Guid;
                IWICImagingFactory* factory = null;
                PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_INPROC_SERVER, &iid, (void**)&factory)
                    .ThrowOnFailure();
                owner.Add(factory);

                IWICStream* stream = null;
                factory->CreateStream(&stream);
                owner.Add(stream);
                stream->InitializeFromMemory(encoded, (uint)encodedBytes.Length);

                IWICBitmapDecoder* decoder = factory->CreateDecoderFromStream((IStream*)stream, null,
                    WICDecodeOptions.WICDecodeMetadataCacheOnDemand);
                owner.Add(decoder);

                IWICBitmapFrameDecode* frame = null;
                decoder->GetFrame(0, &frame);
                owner.Add(frame);

                uint width = 0;
                uint height = 0;
                frame->GetSize(&width, &height);
                if (width == 0 || height == 0 || (ulong)width * height > (ulong)maximumPixelCount ||
                    (ulong)width * height > int.MaxValue / 4)
                {
                    throw new ArgumentException("Decoded image dimensions exceed the pixel budget.", nameof(encodedImage));
                }

                IWICFormatConverter* converter = null;
                factory->CreateFormatConverter(&converter);
                owner.Add(converter);
                Guid format = PInvoke.GUID_WICPixelFormat32bppPBGRA;
                converter->Initialize((IWICBitmapSource*)frame, &format, WICBitmapDitherType.WICBitmapDitherTypeNone,
                    null, 0, WICBitmapPaletteType.WICBitmapPaletteTypeCustom);
                byte[] pixels = new byte[checked((int)(width * height * 4))];
                fixed (byte* pixelBuffer = pixels)
                {
                    converter->CopyPixels(null, width * 4, (uint)pixels.Length, pixelBuffer);
                }

                return new PixelImage((int)width, (int)height, pixels);
            }
        }
        finally
        {
            if (uninitialize)
            {
                PInvoke.CoUninitialize();
            }
        }
    }
}