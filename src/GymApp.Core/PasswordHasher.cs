using System.Security.Cryptography;

namespace GymApp.Core;

/// <summary>PBKDF2-SHA256. The stored text is <c>v1.&lt;iterations&gt;.&lt;salt&gt;.&lt;key&gt;</c>, so hashes made with an
/// older count keep verifying and <see cref="NeedsRehash"/> says when to re-hash at the next good sign-in.</summary>
public static class PasswordHasher
{
    private const int SaltSize = 16, KeySize = 32;

    /// <summary>OWASP's figure for PBKDF2-HMAC-SHA256 (checked 9 December 2026). The server uses this.</summary>
    public const int ServerIterations = 600_000;

    /// <summary>The phones' own copy of an account only guards offline sign-in on the phone, so it keeps the earlier,
    /// cheaper count instead of making every sign-in slower on a phone.</summary>
    public const int DeviceIterations = 210_000;

    // A stored count outside this range is refused without running it (a damaged or planted value can't hold up a request)
    private const int MinIterations = 1_000, MaxIterations = 2_000_000;

    public static string Hash(string password, int iterations = ServerIterations)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, KeySize);
        return $"v1.{iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(key)}";
    }

    /// <summary>False for a wrong password and for a hash in a format or with parameters this build doesn't know.</summary>
    public static bool Verify(string password, string stored)
    {
        if (!TryParse(stored, out var iterations, out var salt, out var expected)) return false;
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    /// <summary>True when the hash is valid but made with fewer iterations than <paramref name="target"/>. Call only
    /// after <see cref="Verify"/> succeeded, while the plain password is at hand.</summary>
    public static bool NeedsRehash(string stored, int target = ServerIterations) =>
        TryParse(stored, out var iterations, out _, out _) && iterations < target;

    private static bool TryParse(string? stored, out int iterations, out byte[] salt, out byte[] key)
    {
        iterations = 0; salt = []; key = [];
        var parts = stored?.Split('.');
        if (parts is not { Length: 4 } || parts[0] != "v1") return false;
        if (!int.TryParse(parts[1], out iterations) || iterations is < MinIterations or > MaxIterations) return false;
        try
        {
            salt = Convert.FromBase64String(parts[2]);
            key = Convert.FromBase64String(parts[3]);
        }
        catch (FormatException) { return false; }
        return salt.Length >= 8 && key.Length >= 16;
    }
}
