using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using GymApp.Contracts;
using GymApp.Core;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace GymApp.Server.SignIn;

/// <summary>Who a checked ID token belongs to. <see cref="Email"/> is set only when the provider says it verified it
/// (normalized like every stored email).</summary>
public sealed record VerifiedIdentity(string Provider, string Subject, string? Email, bool EmailIsRelay);

/// <summary>Checks a Google or Apple ID token (Phase 28): RS256 only, signed by one of the provider's keys, exact
/// issuer, an audience this server is configured with, not expired (one minute's leeway), not issued in the future,
/// and carrying the nonce the app was given (Apple's carries its SHA-256 in hex). Doesn't touch the database:
/// whether the nonce was issued and is unused is <see cref="SocialProofs"/>' job.</summary>
public sealed class SocialTokenVerifier(SocialSignInSettings settings, IJwksSource keys, TimeProvider clock, ILogger<SocialTokenVerifier> log)
{
    public static readonly TimeSpan Leeway = TimeSpan.FromMinutes(1);

    /// <summary>Longer than any real ID token; anything bigger isn't worth parsing.</summary>
    public const int MaxTokenLength = 8192;

    private static readonly string[] GoogleIssuers = ["https://accounts.google.com", "accounts.google.com"];
    private static readonly string[] AppleIssuers = ["https://appleid.apple.com"];

    private readonly JsonWebTokenHandler _handler = new() { MapInboundClaims = false };

    /// <summary>The identity, or null with the reason logged (never shown: the app just asks to try again).</summary>
    public async Task<VerifiedIdentity?> VerifyAsync(string? provider, string? idToken, string? rawNonce, CancellationToken ct = default)
    {
        var failure = await CheckAsync(provider, idToken, rawNonce, ct);
        if (failure.Identity is null) log.LogInformation("Refused a {Provider} ID token: {Reason}.", provider, failure.Reason);
        return failure.Identity;
    }

    private async Task<(VerifiedIdentity? Identity, string? Reason)> CheckAsync(string? provider, string? idToken, string? rawNonce,
        CancellationToken ct)
    {
        if (!settings.IsEnabled(provider)) return (null, "provider not configured");
        if (string.IsNullOrEmpty(idToken) || idToken.Length > MaxTokenLength || !_handler.CanReadToken(idToken))
            return (null, "not a JWT");
        if (string.IsNullOrEmpty(rawNonce)) return (null, "no nonce sent");

        JsonWebToken token;
        try { token = _handler.ReadJsonWebToken(idToken); }
        catch (ArgumentException) { return (null, "not a JWT"); }
        if (token.Alg != SecurityAlgorithms.RsaSha256) return (null, $"algorithm {token.Alg}");
        if (string.IsNullOrEmpty(token.Kid)) return (null, "no key id");

        var key = await FindKeyAsync(provider!, token.Kid, ct);
        if (key is null) return (null, "unknown key id");

        var apple = provider == SocialProviders.Apple;
        var parameters = new TokenValidationParameters
        {
            ValidIssuers = apple ? AppleIssuers : GoogleIssuers,
            ValidAudiences = apple ? [settings.AppleClientId!] : settings.GoogleClientIds,
            IssuerSigningKeys = [key],
            TryAllIssuerSigningKeys = false,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            RequireSignedTokens = true,
            // Checked below against the server's TimeProvider, so tests can move the clock
            ValidateLifetime = false,
            RequireExpirationTime = false,
        };
        var result = await _handler.ValidateTokenAsync(token, parameters);
        if (!result.IsValid) return (null, result.Exception?.GetType().Name ?? "invalid");

        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        if (!token.TryGetPayloadValue<long>(JwtRegisteredClaimNames.Exp, out var exp)) return (null, "no exp");
        if (now > exp + (long)Leeway.TotalSeconds) return (null, "expired");
        if (!token.TryGetPayloadValue<long>(JwtRegisteredClaimNames.Iat, out var iat)) return (null, "no iat");
        if (iat > now + (long)Leeway.TotalSeconds) return (null, "issued in the future");

        if (!token.TryGetPayloadValue<string>("nonce", out var nonce) || string.IsNullOrEmpty(nonce)) return (null, "no nonce in token");
        var expected = apple ? Sha256Hex(rawNonce) : rawNonce;
        if (!FixedTimeEquals(nonce, expected, ignoreCase: apple)) return (null, "nonce mismatch");

        var subject = token.Subject;
        if (string.IsNullOrEmpty(subject) || subject.Length > Data.UserIdentity.MaxSubjectLength) return (null, "no subject");

        string? email = null;
        var relay = false;
        if (IsTrue(token, "email_verified") && token.TryGetPayloadValue<string>("email", out var given)
            && Credentials.NormalizeEmail(given ?? "") is { Length: > 0 } normalized && Credentials.CheckEmail(normalized) is null)
        {
            email = normalized;
            relay = apple && (IsTrue(token, "is_private_email") || normalized.EndsWith("@privaterelay.appleid.com", StringComparison.Ordinal));
        }
        return (new VerifiedIdentity(provider!, subject, email, relay), null);
    }

    private async Task<SecurityKey?> FindKeyAsync(string provider, string kid, CancellationToken ct)
    {
        var found = Match(await keys.GetKeysAsync(provider, refresh: false, ct), kid);
        // The provider may have rotated its keys since the cache was filled
        return found ?? Match(await keys.GetKeysAsync(provider, refresh: true, ct), kid);
    }

    private static SecurityKey? Match(IReadOnlyList<SecurityKey> keys, string kid) =>
        keys.FirstOrDefault(k => string.Equals(k.KeyId, kid, StringComparison.Ordinal));

    /// <summary>Google sends booleans, Apple has sent "true" strings.</summary>
    private static bool IsTrue(JsonWebToken token, string claim) =>
        token.TryGetClaim(claim, out Claim c) && string.Equals(c.Value, "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>What the app hands Apple: the lowercase hex SHA-256 of the raw nonce.</summary>
    public static string Sha256Hex(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static bool FixedTimeEquals(string a, string b, bool ignoreCase)
    {
        if (ignoreCase) { a = a.ToLowerInvariant(); b = b.ToLowerInvariant(); }
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
    }
}
