using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Scratch.Library.Models;

namespace Scratch.Library.Services;

internal static class LcpPassphraseDerivation
{
    private const uint ChunkStart = 1;
    private const uint ChunkEnd = 2;
    private const uint Root = 8;
    private static readonly byte[] Profile10MasterKey = Convert.FromHexString(
        "b3a07c4d42880e69398e05392405050efeea0664c0b638b7c986556fa9b58d77" +
        "b31a40eb6a4fdba1e4537229d9f779daad1cc41ee968153cb71f27dc9696d40f");

    public static IEnumerable<byte[]> GetCandidates(string passphrase, LcpLicense license)
    {
        UserKeyInfo userKey = license.Encryption?.UserKey
            ?? throw new InvalidOperationException("The license does not contain a user key.");

        if (!string.IsNullOrWhiteSpace(userKey.Value))
        {
            byte[] value = Convert.FromBase64String(userKey.Value);
            yield return value;
            foreach (byte[] transformedCandidate in TransformCandidate(value, license.Encryption?.Profile))
                yield return transformedCandidate;
        }

        if (!string.IsNullOrWhiteSpace(userKey.HexValue))
        {
            byte[] value = Convert.FromHexString(userKey.HexValue);
            yield return value;
            foreach (byte[] transformedCandidate in TransformCandidate(value, license.Encryption?.Profile))
                yield return transformedCandidate;
        }

        if (TryParseHexKey(passphrase, out byte[] suppliedKey))
        {
            yield return suppliedKey;
            foreach (byte[] transformedCandidate in TransformCandidate(suppliedKey, license.Encryption?.Profile))
                yield return transformedCandidate;
        }

        byte[] passphraseHash = SHA256.HashData(Encoding.UTF8.GetBytes(passphrase));
        string hash = Convert.ToHexString(passphraseHash).ToLowerInvariant();
        yield return passphraseHash;

        string? transformed = Transform(hash, license.Encryption?.Profile);
        if (transformed != null)
            yield return Convert.FromHexString(transformed);
    }

    private static IEnumerable<byte[]> TransformCandidate(byte[] candidate, string? profile)
    {
        string? transformed = Transform(Convert.ToHexString(candidate).ToLowerInvariant(), profile);
        if (transformed != null)
            yield return Convert.FromHexString(transformed);
    }

    private static string? Transform(string input, string? profile)
    {
        if (!string.Equals(profile, BasicProfile, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(profile, "http://readium.org/lcp/profile-1.0", StringComparison.OrdinalIgnoreCase) &&
            !(profile?.StartsWith("http://readium.org/lcp/profile-2.", StringComparison.OrdinalIgnoreCase) ?? false))
            return null;

        byte[] key;
        try { key = Convert.FromHexString(input); } catch (FormatException) { return null; }
        if (profile!.EndsWith("profile-1.0", StringComparison.OrdinalIgnoreCase))
        {
            byte[] current = key;
            foreach (byte value in Profile10MasterKey)
                current = SHA256.HashData(current.Append(value).ToArray());
            return Convert.ToHexString(current).ToLowerInvariant();
        }

        if (!profile.Contains("profile-2.", StringComparison.OrdinalIgnoreCase)) return input;
        string suffix = profile[(profile.LastIndexOf('.') + 1)..];
        return suffix switch
        {
            "0" => Profile20(key),
            "1" => Profile21(key),
            "2" => Profile22(key),
            "3" => Hash(SHA256.HashData(Pbkdf2(Sha1Bytes, Blake3(key, 64).Concat(Blake3(Blake3(key, 64), 32)).ToArray(), Adler(key), Index(Adler(key), 10)))),
            "4" => Profile24(key),
            "5" => Profile25(key),
            "6" => Profile26(key),
            "7" => Profile27(key),
            "8" => Profile28(key),
            "9" => Profile29(key),
            _ => null,
        };
    }

    private static string Profile20(byte[] key)
    {
        byte[] block = Blake3(key, 64), crc = Crc(block), adler = Adler(block);
        return Hash(SHA256.HashData(Hmac(Sha256Bytes, adler, block.Concat(crc).Concat(adler).ToArray())));
    }

    private static string Profile21(byte[] key)
    {
        byte[] block = Blake3(key, 32), crc = Crc(block), adler = Adler(block);
        byte[] input = crc.Concat(adler).Concat(block).Concat(crc).Concat(adler).ToArray();
        return Hash(SHA256.HashData(Pbkdf2(Sha256Bytes, input, crc, Index(key, 9))));
    }

    private static string Profile22(byte[] key)
    {
        byte[] hash = SHA256.HashData(key), crc = Crc(hash), adler = Adler(hash);
        return Hash(SHA256.HashData(Pbkdf2(Md5Bytes, crc.Concat(adler).Concat(hash).Concat(crc).Concat(adler).ToArray(), adler, Index(key, 9))));
    }

    private static string Profile24(byte[] key)
    {
        byte[] st1 = Xor(key, Convert.FromHexString("496e76616c696420626c6f636b2073697a65213f"));
        byte[] block = Blake3(Hmac(Sha256Bytes, st1, SHA256.HashData(key)), 32);
        return Hash(SHA256.HashData(Pbkdf2(Sha1Bytes, block, Adler(key), Index(key, 9))));
    }

    private static string Profile25(byte[] key)
    {
        byte[] fnv = Fnv11(key), st1 = Xor(fnv, key), h = Hmac(Sha256Bytes, st1, SHA256.HashData(key));
        byte[] block = Blake3(h.Concat(fnv).Concat(h).Concat(st1).ToArray(), 32);
        return Hash(SHA256.HashData(Pbkdf2(Md5Bytes, block, Adler(key), Index(key, 9))));
    }

    private static string Profile26(byte[] key)
    {
        byte[] fnv = Fnv11(key), st1 = Xor(fnv, key), h = Hmac(Sha256Bytes, st1.Concat(st1).ToArray(), Blake3(key, 64));
        return Hash(SHA256.HashData(Blake3(h, 32)));
    }

    private static string Profile27(byte[] key)
    {
        byte[] fnv = Fnv11(key), st1 = Xor(fnv, key);
        byte[] input = st1.Concat(st1).Concat(fnv).Concat(st1).Concat(fnv).Concat(Crc(st1)).Concat(Adler(st1)).ToArray();
        byte[] h = Hmac(Md5Bytes, st1.Concat(st1).ToArray(), Blake3(input, 32)).Concat(new byte[4]).ToArray();
        return Hash(SHA256.HashData(Blake3(h, 64)));
    }

    private static string Profile28(byte[] key)
    {
        byte[] fnv = Fnv11(key), st1 = Xor(fnv, key), adler = Adler(st1), crc = Crc(st1);
        byte[] block = Pbkdf2(Sha1Bytes, st1.Concat(st1).ToArray(), fnv.Concat(crc).Concat(adler).ToArray(), 3);
        block = Blake3(Hmac(Sha256Bytes, st1, block), 32);
        return Hash(SHA256.HashData(Pbkdf2(Sha1Bytes, block, Adler(key), Index(Adler(key), 9))));
    }

    private static string Profile29(byte[] key)
    {
        byte[] block = Blake3(key, 32), md5 = LcpCrypto.Md5(key), fnv = Fnv11(block);
        byte[] input = fnv.Concat(fnv).Concat(block).Concat(fnv).Concat(fnv).ToArray();
        return Hash(SHA256.HashData(Pbkdf2(Sha256Bytes, input, Adler(md5).Concat(Crc(md5)).ToArray(), Index(key, 9))));
    }

    private const string BasicProfile = "http://readium.org/lcp/basic-profile";
    private static string Hash(byte[] value) => Convert.ToHexString(value).ToLowerInvariant();
    private static byte[] Sha256Bytes(byte[] value) => SHA256.HashData(value);
    private static byte[] Hmac(Func<byte[], byte[]> algorithm, byte[] key, byte[] value)
    {
        if (algorithm == Md5Bytes) return LcpCrypto.HmacMd5(key, value);
        using HMAC hmac = new HMACSHA256(key);
        return hmac.ComputeHash(value);
    }
    private static byte[] Pbkdf2(Func<byte[], byte[]> algorithm, byte[] password, byte[] salt, int iterations)
    {
        int length = algorithm == Md5Bytes ? 16 : algorithm == Sha1Bytes ? 20 : 32;
        if (algorithm == Md5Bytes) return LcpCrypto.Pbkdf2Md5(password, salt, iterations, length);
        return Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, algorithm == Md5Bytes ? HashAlgorithmName.MD5 : algorithm == Sha1Bytes ? HashAlgorithmName.SHA1 : HashAlgorithmName.SHA256, length);
    }
    private static byte[] Crc(byte[] data)
    {
        uint crc = 0xffffffff;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc >> 1) ^ (0xedb88320 & (uint)-(int)(crc & 1));
        }
        byte[] result = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(result, ~crc);
        return result;
    }
    private static byte[] Adler(byte[] data) { uint a = 1, b = 0; foreach (byte v in data) { a = (a + v) % 65521; b = (b + a) % 65521; } byte[] r = new byte[4]; BinaryPrimitives.WriteUInt32BigEndian(r, (b << 16) | a); return r; }
    private static int Index(byte[] data, int modulo) { int offset = data[0] % data.Length; return offset == 0 ? 1 : Math.Max(1, data[offset - 1] % modulo); }
    private static byte[] Xor(byte[] a, byte[] b) { byte[] r = new byte[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = (byte)(a[i % a.Length] ^ b[i]); return r; }
    private static byte[] Fnv11(byte[] data)
    {
        unchecked
        {
            uint forward = 0x811c9dc5;
            uint reverse = forward;
            byte[] result = new byte[8];
            foreach (byte value in data)
            {
                reverse = reverse * 0x01000193 ^ value;
                forward = (forward ^ value) * 0x01000193;
            }

            for (int i = 0; i < 4; i++)
            {
                result[i * 2] = (byte)(forward >> (24 - i * 8));
                result[i * 2 + 1] = (byte)(reverse >> (24 - i * 8));
            }

            return result;
        }
    }
    private static bool TryParseHexKey(string value, out byte[] key)
    {
        key = Array.Empty<byte>();
        if (value.Length != 64) return false;
        try
        {
            key = Convert.FromHexString(value);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
    private static byte[] Md5Bytes(byte[] value) => LcpCrypto.Md5(value);
    private static byte[] Sha1Bytes(byte[] value) => SHA1.HashData(value);

    // BLAKE3 reference compression, sufficient for the sub-1KiB inputs used by LCP profiles.
    private static byte[] Blake3(byte[] input, int length)
    {
        uint[] cv = { 0x6A09E667, 0xBB67AE85, 0x3C6EF372, 0xA54FF53A, 0x510E527F, 0x9B05688C, 0x1F83D9AB, 0x5BE0CD19 };
        int blocks = Math.Max(1, (input.Length + 63) / 64);
        for (int block = 0; block < blocks - 1; block++) cv = Compress(cv, Words(input, block * 64, 64), 0, 64, block == 0 ? ChunkStart : 0).Take(8).ToArray();
        int offset = (blocks - 1) * 64, blockLength = input.Length - offset;
        uint flags = (blocks == 1 ? ChunkStart : 0) | ChunkEnd | Root;
        uint[] words = Words(input, offset, blockLength);
        byte[] result = new byte[length];
        for (ulong counter = 0; counter * 64 < (ulong)length; counter++)
        {
            uint[] output = Compress(cv, words, counter, blockLength, flags);
            for (int i = 0; i < output.Length && counter * 64 + (ulong)i * 4 < (ulong)length; i++) BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan((int)counter * 64 + i * 4), output[i]);
        }
        return result;
    }
    private static uint[] Words(byte[] input, int offset, int length) { uint[] w = new uint[16]; for (int i = 0; i < length; i++) w[i / 4] |= (uint)input[offset + i] << ((i % 4) * 8); return w; }
    private static uint[] Compress(uint[] cv, uint[] m, ulong counter, int length, uint flags)
    {
        uint[] v = new uint[16];
        Array.Copy(cv, v, 8);
        v[8] = 0x6A09E667;
        v[9] = 0xBB67AE85;
        v[10] = 0x3C6EF372;
        v[11] = 0xA54FF53A;
        v[12] = (uint)counter;
        v[13] = (uint)(counter >> 32);
        v[14] = (uint)length;
        v[15] = flags;
        int[] p = { 2, 6, 3, 10, 7, 0, 4, 13, 1, 11, 12, 5, 9, 14, 15, 8 };
        for (int round = 0; round < 7; round++) { G(v, 0, 4, 8, 12, m[0], m[1]); G(v, 1, 5, 9, 13, m[2], m[3]); G(v, 2, 6, 10, 14, m[4], m[5]); G(v, 3, 7, 11, 15, m[6], m[7]); G(v, 0, 5, 10, 15, m[8], m[9]); G(v, 1, 6, 11, 12, m[10], m[11]); G(v, 2, 7, 8, 13, m[12], m[13]); G(v, 3, 4, 9, 14, m[14], m[15]); uint[] n = new uint[16]; for (int i = 0; i < 16; i++) n[i] = m[p[i]]; m = n; }
        for (int i = 0; i < 8; i++) { v[i] ^= v[i + 8]; v[i + 8] ^= cv[i]; } return v;
    }
    private static void G(uint[] v, int a, int b, int c, int d, uint x, uint y) { unchecked { v[a] = v[a] + v[b] + x; v[d] = RotateRight(v[d] ^ v[a], 16); v[c] += v[d]; v[b] = RotateRight(v[b] ^ v[c], 12); v[a] = v[a] + v[b] + y; v[d] = RotateRight(v[d] ^ v[a], 8); v[c] += v[d]; v[b] = RotateRight(v[b] ^ v[c], 7); } }
    private static uint RotateRight(uint value, int count) => (value >> count) | (value << (32 - count));
}