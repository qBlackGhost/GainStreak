using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace GymApp.Services;

/// <summary>
/// Password protection for a <c>.gainstreak</c> file (0.28.0, <c>docs/PHASE_28_ENCRYPTION.md</c>). The file is the
/// normal gzip payload sealed with AES-256-GCM under a key from PBKDF2-HMAC-SHA256 (password, random salt). Layout:
/// <c>"GSBK" | version 1 | iterations (int32, big endian) | salt 16 | nonce 12 | ciphertext | tag 16</c>; the header is
/// authenticated too. Only <c>System.Security.Cryptography</c>: no key store, no native library. A wrong password and
/// a damaged file both fail the tag check. Plain backups start with the gzip bytes <c>1F 8B</c> and never reach here.
/// </summary>
public static class BackupCrypto
{
    public const int MinPasswordLength = 8;
    internal const int Iterations = 600_000;
    private const int SaltSize = 16, NonceSize = 12, TagSize = 16, KeySize = 32;
    private static readonly byte[] Magic = "GSBK"u8.ToArray();
    private const byte Version = 1;
    private const int HeaderSize = 4 + 1 + 4 + SaltSize + NonceSize;
    /// <summary>Upper bound on the iteration count a file may ask for, so a hostile file can't hang the phone.</summary>
    private const int MaxIterations = 5_000_000;

    /// <summary>True when <paramref name="data"/> starts like an encrypted backup.</summary>
    public static bool IsEncrypted(ReadOnlySpan<byte> data) => data.Length >= Magic.Length && data[..Magic.Length].SequenceEqual(Magic);

    public static bool IsAcceptable(string? password) => password is { Length: >= MinPasswordLength };

    public static byte[] Encrypt(ReadOnlySpan<byte> plain, string password, int iterations = Iterations)
    {
        if (!IsAcceptable(password)) throw new ArgumentException($"The password needs at least {MinPasswordLength} characters.", nameof(password));
        var output = new byte[HeaderSize + plain.Length + TagSize];
        Magic.CopyTo(output, 0);
        output[4] = Version;
        BinaryPrimitives.WriteInt32BigEndian(output.AsSpan(5, 4), iterations);
        RandomNumberGenerator.Fill(output.AsSpan(9, SaltSize + NonceSize));
        var key = DeriveKey(password, output.AsSpan(9, SaltSize), iterations);
        try
        {
            using var gcm = new AesGcm(key, TagSize);
            gcm.Encrypt(output.AsSpan(9 + SaltSize, NonceSize), plain, output.AsSpan(HeaderSize, plain.Length),
                output.AsSpan(HeaderSize + plain.Length, TagSize), output.AsSpan(0, 9 + SaltSize));
        }
        finally { CryptographicOperations.ZeroMemory(key); }
        return output;
    }

    /// <summary>The plain bytes, or null when the password is wrong or the file is damaged or cut short.</summary>
    public static byte[]? TryDecrypt(ReadOnlySpan<byte> data, string password)
    {
        if (!IsEncrypted(data) || data.Length < HeaderSize + TagSize || data[4] != Version) return null;
        var iterations = BinaryPrimitives.ReadInt32BigEndian(data.Slice(5, 4));
        if (iterations is < 1 or > MaxIterations) return null;
        var plain = new byte[data.Length - HeaderSize - TagSize];
        var key = DeriveKey(password, data.Slice(9, SaltSize), iterations);
        try
        {
            using var gcm = new AesGcm(key, TagSize);
            gcm.Decrypt(data.Slice(9 + SaltSize, NonceSize), data.Slice(HeaderSize, plain.Length),
                data.Slice(HeaderSize + plain.Length, TagSize), plain, data[..(9 + SaltSize)]);
            return plain;
        }
        catch (CryptographicException) { return null; }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    private static byte[] DeriveKey(string password, ReadOnlySpan<byte> salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password.Normalize(NormalizationForm.FormKC)), salt, iterations, HashAlgorithmName.SHA256, KeySize);
}
