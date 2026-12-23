using System.Security.Cryptography;
using Org.BouncyCastle.Crypto.Digests;
using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Macs;
using Org.BouncyCastle.Crypto.Modes;
using Org.BouncyCastle.Crypto.Parameters;

namespace Scratch.Library.Services;

/// <summary>
/// The few cryptographic steps unlocking needs that .NET's browser build doesn't ship: AES and anything built on MD5
/// (MD5 itself, HMAC-MD5 and PBKDF2 with MD5). On Windows they use the platform's own implementations; in a browser
/// they use BouncyCastle's managed ones, which give the same bytes. PBKDF2 with MD5 is BouncyCastle's everywhere, since
/// .NET's own PBKDF2 refuses MD5 on every platform.
/// </summary>
internal static class LcpCrypto
{
    // Tests set this to run the managed path on the desktop and compare.
    internal static bool ForceManaged { get; set; }

    private static bool Managed => ForceManaged || OperatingSystem.IsBrowser();

    public static byte[] Md5(byte[] value)
    {
        if (!Managed)
        {
            return MD5.HashData(value);
        }

        var digest = new MD5Digest();
        digest.BlockUpdate(value, 0, value.Length);
        byte[] result = new byte[digest.GetDigestSize()];
        digest.DoFinal(result, 0);
        return result;
    }

    public static byte[] HmacMd5(byte[] key, byte[] value)
    {
        if (!Managed)
        {
            return HMACMD5.HashData(key, value);
        }

        var hmac = new HMac(new MD5Digest());
        hmac.Init(new KeyParameter(key));
        hmac.BlockUpdate(value, 0, value.Length);
        byte[] result = new byte[hmac.GetMacSize()];
        hmac.DoFinal(result, 0);
        return result;
    }

    // .NET's PBKDF2 takes only the SHA family on every platform, so this one is always BouncyCastle's.
    public static byte[] Pbkdf2Md5(byte[] password, byte[] salt, int iterations, int length)
    {
        var generator = new Pkcs5S2ParametersGenerator(new MD5Digest());
        generator.Init(password, salt, iterations);
        return ((KeyParameter)generator.GenerateDerivedMacParameters(length * 8)).GetKey();
    }

    /// <summary>AES-CBC decryption without removing padding: the caller strips it, as some publications don't pad
    /// strictly.</summary>
    public static byte[] AesCbcDecryptNoPadding(byte[] key, byte[] iv, byte[] data, int offset, int count)
    {
        if (!Managed)
        {
            using Aes aes = Aes.Create();
            aes.Key = key;
            return aes.DecryptCbc(data.AsSpan(offset, count), iv, PaddingMode.None);
        }

        var cipher = new CbcBlockCipher(new AesEngine());
        cipher.Init(false, new ParametersWithIV(new KeyParameter(key), iv));
        int blockSize = cipher.GetBlockSize();
        byte[] result = new byte[count];
        for (int position = 0; position < count; position += blockSize)
        {
            cipher.ProcessBlock(data, offset + position, result, position);
        }

        return result;
    }
}
