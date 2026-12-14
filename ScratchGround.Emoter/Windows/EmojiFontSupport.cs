using System.Text;
using ScratchGround.Emoter.Data;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.DirectWrite;

namespace ScratchGround.Emoter.Windows;

/// <summary>
/// Queries DirectWrite for installed glyph coverage in the system emoji font
/// so newer Unicode emojis missing from the OS font never render as tofu boxes.
/// </summary>
internal static unsafe class EmojiFontSupport
{
    public const string DefaultEmojiFontFamily = "Segoe UI Emoji";

    public static EmojiCatalog FilterSupported(EmojiCatalog catalog, string fontFamilyName = DefaultEmojiFontFamily)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (string.IsNullOrWhiteSpace(fontFamilyName) || catalog.Entries.Count == 0)
        {
            return catalog;
        }

        IDWriteFactory* factory = null;
        IDWriteFontCollection* collection = null;
        IDWriteFontFamily* family = null;
        IDWriteFont* font = null;

        try
        {
            Guid factoryId = IDWriteFactory.IID_Guid;
            void* created = null;
            if (PInvoke.DWriteCreateFactory(DWRITE_FACTORY_TYPE.DWRITE_FACTORY_TYPE_SHARED, &factoryId, &created).Failed ||
                created is null)
            {
                return catalog;
            }

            factory = (IDWriteFactory*)created;
            factory->GetSystemFontCollection(&collection, false);
            if (collection is null)
            {
                return catalog;
            }

            uint familyIndex;
            BOOL exists;
            fixed (char* familyPtr = fontFamilyName)
            {
                collection->FindFamilyName(familyPtr, &familyIndex, &exists);
            }

            if (!exists)
            {
                return catalog;
            }

            collection->GetFontFamily(familyIndex, &family);
            if (family is null)
            {
                return catalog;
            }

            family->GetFirstMatchingFont(
                DWRITE_FONT_WEIGHT.DWRITE_FONT_WEIGHT_REGULAR,
                DWRITE_FONT_STRETCH.DWRITE_FONT_STRETCH_NORMAL,
                DWRITE_FONT_STYLE.DWRITE_FONT_STYLE_NORMAL,
                &font);
            if (font is null)
            {
                return catalog;
            }

            IDWriteFont* activeFont = font;
            return catalog.Filter(entry => HasAllBaseGlyphs(activeFont, entry.Glyph));
        }
        catch
        {
            return catalog;
        }
        finally
        {
            if (font is not null)
            {
                font->Release();
            }

            if (family is not null)
            {
                family->Release();
            }

            if (collection is not null)
            {
                collection->Release();
            }

            if (factory is not null)
            {
                factory->Release();
            }
        }
    }

    internal static bool IsBaseEmojiCodePoint(Rune rune)
    {
        int value = rune.Value;
        // Skip variation selectors, ZWJ, combining enclosing keycap, and Unicode tag characters
        // (subdivision flags rely on OpenType ligatures over U+1F3F4 + tag block).
        return value != 0xFE0E &&
               value != 0xFE0F &&
               value != 0x200D &&
               value != 0x20E3 &&
               (value < 0xE0020 || value > 0xE007F);
    }

    private static bool HasAllBaseGlyphs(IDWriteFont* font, string glyph)
    {
        bool checkedAny = false;
        foreach (Rune rune in glyph.EnumerateRunes())
        {
            if (!IsBaseEmojiCodePoint(rune))
            {
                continue;
            }

            checkedAny = true;
            BOOL exists;
            font->HasCharacter((uint)rune.Value, &exists);
            if (!exists)
            {
                return false;
            }
        }

        return checkedAny;
    }
}
