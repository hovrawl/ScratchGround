using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.DirectWrite;

namespace ScratchGround;

/// <summary>
/// The fonts an app ships (<see cref="WindowsUiHostOptions.Fonts"/>), loaded from memory into a DirectWrite collection
/// of their own. Nothing is installed: only text formats made with this collection see them.
/// </summary>
internal sealed unsafe class WindowsBundledFonts : IDisposable
{
    private IDWriteFactory5* factory;
    private IDWriteInMemoryFontFileLoader* loader;
    private bool loaderRegistered;
    private IDWriteFontCollection1* collection;

    public WindowsBundledFonts(IDWriteFactory* baseFactory, IReadOnlyList<ReadOnlyMemory<byte>> fonts)
    {
        IDWriteFontSetBuilder1* builder = null;
        IDWriteFontSet* set = null;
        try
        {
            Guid factoryId = IDWriteFactory5.IID_Guid;
            IDWriteFactory5* newer = null;
            HRESULT supported = baseFactory->QueryInterface(&factoryId, (void**)&newer);
            if (supported.Failed || newer is null)
            {
                throw new PlatformNotSupportedException("Bundled fonts need Windows 10 version 1703 or later.");
            }

            factory = newer;
            IDWriteInMemoryFontFileLoader* newLoader = null;
            factory->CreateInMemoryFontFileLoader(&newLoader);
            loader = newLoader;
            factory->RegisterFontFileLoader((IDWriteFontFileLoader*)loader);
            loaderRegistered = true;

            factory->CreateFontSetBuilder(&builder);
            for (int index = 0; index < fonts.Count; index++)
            {
                AddFont(builder, fonts[index].Span, index);
            }

            ((IDWriteFontSetBuilder*)builder)->CreateFontSet(&set);
            IDWriteFontCollection1* created = null;
            factory->CreateFontCollectionFromFontSet(set, &created);
            collection = created;
        }
        catch
        {
            Dispose();
            throw;
        }
        finally
        {
            WindowsComOwner.Release(set);
            WindowsComOwner.Release(builder);
        }
    }

    /// <summary>The collection when it holds <paramref name="family"/>, or null for the system's fonts.</summary>
    public IDWriteFontCollection* CollectionFor(char* family)
    {
        uint index;
        BOOL exists;
        ((IDWriteFontCollection*)collection)->FindFamilyName(family, &index, &exists);
        return exists ? (IDWriteFontCollection*)collection : null;
    }

    public void Dispose()
    {
        WindowsComOwner.Release(collection);
        collection = null;
        if (loaderRegistered)
        {
            // The factory is shared by the whole process, so it would keep the loader and the fonts' bytes.
            factory->UnregisterFontFileLoader((IDWriteFontFileLoader*)loader);
            loaderRegistered = false;
        }

        WindowsComOwner.Release(loader);
        loader = null;
        WindowsComOwner.Release(factory);
        factory = null;
    }

    private void AddFont(IDWriteFontSetBuilder1* builder, ReadOnlySpan<byte> data, int index)
    {
        IDWriteFontFile* file = null;
        try
        {
            fixed (byte* bytes = data)
            {
                // With no owner object, DirectWrite copies the bytes.
                loader->CreateInMemoryFontFileReference((IDWriteFactory*)factory, bytes, (uint)data.Length, null, &file);
            }

            builder->AddFontFile(file);
        }
        catch (Exception exception) when (exception is COMException or ArgumentException or IOException)
        {
            throw new ArgumentException(
                $"Font {index} of {nameof(WindowsUiHostOptions)}.{nameof(WindowsUiHostOptions.Fonts)} is not a font " +
                "file DirectWrite can read. Pass the bytes of a .ttf or .otf file.", exception);
        }
        finally
        {
            WindowsComOwner.Release(file);
        }
    }
}
