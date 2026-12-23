using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Scratch.Library.Models;

namespace Scratch.Library.Services;

/// <summary>
/// Managed Readium LCP implementation following the DeDRM plugin's complete
/// key-check, content-key, and EPUB resource decryption flow.
/// </summary>
internal static class LcpDecryptor
{
    private const string EncryptionNamespace = "http://www.w3.org/2001/04/xmlenc#";
    private const string SignatureNamespace = "http://www.w3.org/2000/09/xmldsig#";
    private const string CompressionNamespace = "http://www.idpf.org/2016/encryption#compression";
    private const string Aes256Cbc = "http://www.w3.org/2001/04/xmlenc#aes256-cbc";
    private const string EncryptedContentKey = "http://readium.org/2014/01/lcp#EncryptedContentKey";

    public static byte[] Unlock(LcpLicense license, string passphrase)
    {
        EncryptionInfo encryption = license.Encryption
            ?? throw new InvalidOperationException("The license has no encryption section.");
        UserKeyInfo userKey = encryption.UserKey
            ?? throw new InvalidOperationException("The license has no user key.");
        ContentKeyInfo contentKey = encryption.ContentKey
            ?? throw new InvalidOperationException("The license has no content key.");

        string lastError = "no candidate matched the key check";
        foreach (byte[] candidate in LcpPassphraseDerivation.GetCandidates(passphrase, license))
        {
            if (!TryDecrypt(candidate, userKey.KeyCheck, out byte[] checkedValue, out lastError))
                continue;

            string checkedId = Encoding.ASCII.GetString(checkedValue);
            if (!string.Equals(checkedId, license.Id, StringComparison.Ordinal))
            {
                lastError = $"decrypted key_check ID '{checkedId}' does not equal license ID '{license.Id}'";
                continue;
            }

            if (!TryDecrypt(candidate, contentKey.EncryptedValue, out byte[] decryptedContentKey, out lastError))
                continue;
            if (decryptedContentKey.Length != 32)
            {
                lastError = $"decrypted content key is {decryptedContentKey.Length} bytes instead of 32";
                continue;
            }

            return decryptedContentKey;
        }

        throw new CryptographicException($"No correct LCP passphrase found: {lastError}");
    }

    public static byte[] DecryptEpub(byte[] encryptedEpub, byte[] contentKey)
    {
        using var input = new MemoryStream(encryptedEpub);
        using var archive = new ZipArchive(input, ZipArchiveMode.Read);
        ZipArchiveEntry? encryptionEntry = archive.GetEntry("META-INF/encryption.xml");
        if (encryptionEntry == null)
            throw new InvalidOperationException("The EPUB has no META-INF/encryption.xml.");

        using var encryptionStream = encryptionEntry.Open();
        XDocument encryption = XDocument.Load(encryptionStream);
        XNamespace enc = EncryptionNamespace;
        XNamespace dsig = SignatureNamespace;
        XNamespace compression = CompressionNamespace;
        var encryptedEntries = encryption.Descendants(enc + "EncryptedData")
            .Select(data =>
            {
                string path = NormalizePath((string?)data.Element(enc + "CipherData")?.Element(enc + "CipherReference")?.Attribute("URI"));
                string algorithm = (string?)data.Element(enc + "EncryptionMethod")?.Attribute("Algorithm") ?? "";
                string? retrievalType = (string?)data.Element(dsig + "KeyInfo")?.Element(dsig + "RetrievalMethod")?.Attribute("Type");
                bool compressed = data.Descendants(compression + "Compression")
                    .Any(item => (int?)item.Attribute("Method") == 8);
                return new { path, algorithm, retrievalType, compressed };
            })
            .Where(item => item.path.Length > 0 && item.retrievalType == EncryptedContentKey)
            .ToDictionary(item => item.path, item => (item.algorithm, item.compressed), StringComparer.Ordinal);

        using var output = new MemoryStream();
        using (var result = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (ZipArchiveEntry source in archive.Entries.OrderBy(e => e.FullName == "mimetype" ? 0 : 1))
            {
                if (source.FullName.Equals("META-INF/encryption.xml", StringComparison.OrdinalIgnoreCase) ||
                    source.FullName.Equals("META-INF/license.lcpl", StringComparison.OrdinalIgnoreCase) ||
                    source.FullName.Equals("license.lcpl", StringComparison.OrdinalIgnoreCase))
                    continue;

                using var sourceStream = source.Open();
                using var buffer = new MemoryStream();
                sourceStream.CopyTo(buffer);
                byte[] data = buffer.ToArray();
                if (encryptedEntries.TryGetValue(source.FullName, out var info))
                {
                    if (!string.Equals(info.algorithm, Aes256Cbc, StringComparison.OrdinalIgnoreCase))
                        throw new NotSupportedException($"Unsupported EPUB encryption algorithm '{info.algorithm}'.");
                    data = DecryptAes(data, contentKey);
                    if (info.compressed)
                        data = TryInflate(data);
                }

                ZipArchiveEntry target = result.CreateEntry(source.FullName,
                    source.FullName.Equals("mimetype", StringComparison.OrdinalIgnoreCase)
                        ? CompressionLevel.NoCompression
                        : CompressionLevel.Optimal);
                using Stream targetStream = target.Open();
                targetStream.Write(data);
            }
        }

        return output.ToArray();
    }

    private static bool TryDecrypt(byte[] key, string encoded, out byte[] plaintext, out string error)
    {
        plaintext = Array.Empty<byte>();
        error = "key check decryption failed";
        if (key.Length != 32)
        {
            error = $"candidate user key is {key.Length} bytes; AES-256 requires 32 bytes";
            return false;
        }

        try
        {
            plaintext = DecryptAes(Convert.FromBase64String(encoded), key);
            return true;
        }
        catch (FormatException)
        {
            error = "encrypted LCP value is not valid Base64";
            return false;
        }
        catch (CryptographicException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static byte[] DecryptAes(byte[] value, byte[] key)
    {
        if (value.Length < 32 || (value.Length - 16) % 16 != 0)
            throw new CryptographicException("encrypted LCP value is not IV plus complete AES blocks");
        using Aes aes = Aes.Create();
        aes.Key = key;
        aes.IV = value[..16];
        aes.Mode = CipherMode.CBC;
        // lcpdedrm.py decrypts first and removes the final byte explicitly.
        // Keep that behavior: some EPUB producers do not emit strict PKCS#7.
        aes.Padding = PaddingMode.None;
        using ICryptoTransform decryptor = aes.CreateDecryptor();
        byte[] plaintext = decryptor.TransformFinalBlock(value, 16, value.Length - 16);
        int padding = plaintext[^1];
        if (padding <= 0 || padding > plaintext.Length)
            throw new CryptographicException("encrypted LCP value has an invalid padding length");
        return plaintext[..^padding];
    }

    private static byte[] TryInflate(byte[] data)
    {
        try
        {
            using var source = new MemoryStream(data);
            using var result = new MemoryStream();
            using (var deflate = new DeflateStream(source, CompressionMode.Decompress))
                deflate.CopyTo(result);
            return result.ToArray();
        }
        catch (InvalidDataException)
        {
            return data;
        }
    }

    private static string NormalizePath(string? path)
    {
        if (string.IsNullOrEmpty(path)) return "";
        int fragment = path.IndexOf('#');
        if (fragment >= 0) path = path[..fragment];
        return Uri.UnescapeDataString(path).TrimStart('/');
    }
}