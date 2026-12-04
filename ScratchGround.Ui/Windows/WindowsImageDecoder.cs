using Windows.Win32;
using Windows.Win32.Graphics.Imaging;
using Windows.Win32.System.Com;

namespace ScratchGround;

/// <summary>WIC first-frame decoding into owned managed pixels; no orientation, animation, or color-profile policy.</summary>
public static unsafe class WindowsImageDecoder
{
    public const int DefaultMaximumPixelCount = 16_777_216;

    /// <summary>Decodes encoded image bytes synchronously. Installed WIC codecs determine supported formats.</summary>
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
                Type factoryType = Type.GetTypeFromCLSID(PInvoke.CLSID_WICImagingFactory, throwOnError: true)!;
                IWICImagingFactory factory = owner.Add(Activator.CreateInstance(factoryType) as IWICImagingFactory ??
                    throw new InvalidOperationException("Windows Imaging Component is unavailable."));
                factory.CreateStream(out IWICStream stream);
                owner.Add(stream);
                stream.InitializeFromMemory(encodedBytes, (uint)encodedBytes.Length);
                IWICBitmapDecoder decoder = owner.Add(factory.CreateDecoderFromStream(stream, null,
                    WICDecodeOptions.WICDecodeMetadataCacheOnDemand));
                decoder.GetFrame(0, out IWICBitmapFrameDecode frame);
                owner.Add(frame);
                frame.GetSize(out uint width, out uint height);
                if (width == 0 || height == 0 || (ulong)width * height > (ulong)maximumPixelCount ||
                    (ulong)width * height > int.MaxValue / 4)
                {
                    throw new ArgumentException("Decoded image dimensions exceed the pixel budget.", nameof(encodedImage));
                }

                factory.CreateFormatConverter(out IWICFormatConverter converter);
                owner.Add(converter);
                Guid format = PInvoke.GUID_WICPixelFormat32bppPBGRA;
                converter.Initialize(frame, &format, WICBitmapDitherType.WICBitmapDitherTypeNone,
                    null, 0, WICBitmapPaletteType.WICBitmapPaletteTypeCustom);
                byte[] pixels = new byte[checked((int)(width * height * 4))];
                converter.CopyPixels(null, width * 4, (uint)pixels.Length, pixels);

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