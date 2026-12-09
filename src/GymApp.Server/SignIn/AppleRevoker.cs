using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace GymApp.Server.SignIn;

/// <summary>Revokes a user's Sign in with Apple when the account is deleted, as Apple requires (TN3194).</summary>
public interface IAppleRevoker
{
    /// <summary>Exchanges the authorization code from a fresh Apple sign-in and revokes the token it gives. False if it
    /// didn't happen; never throws for network trouble (deleting the account goes ahead either way).</summary>
    Task<bool> RevokeAsync(string authorizationCode, CancellationToken ct = default);
}

/// <summary>Without the Apple key (<see cref="SocialSignInSettings"/>): logs that the revocation was skipped.</summary>
public sealed class NoAppleRevoker(ILogger<NoAppleRevoker> log) : IAppleRevoker
{
    public Task<bool> RevokeAsync(string authorizationCode, CancellationToken ct = default)
    {
        log.LogWarning("Apple sign-in not revoked: Apple:KeyId, Apple:TeamId and Apple:PrivateKey aren't set.");
        return Task.FromResult(false);
    }
}

/// <summary>Calls <c>appleid.apple.com/auth/token</c> then <c>/auth/revoke</c>, with a client secret signed (ES256) by
/// the Sign in with Apple key. The only place the server uses the key.</summary>
public sealed class AppleRevoker(string clientId, AppleKeySettings key, IHttpClientFactory http, TimeProvider clock,
    ILogger<AppleRevoker> log) : IAppleRevoker
{
    public const string HttpClientName = "apple-id";

    private static readonly Uri TokenUrl = new("https://appleid.apple.com/auth/token");
    private static readonly Uri RevokeUrl = new("https://appleid.apple.com/auth/revoke");

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("refresh_token")] string? RefreshToken);

    public async Task<bool> RevokeAsync(string authorizationCode, CancellationToken ct = default)
    {
        try
        {
            var client = http.CreateClient(HttpClientName);
            var secret = ClientSecret();
            using var tokenResponse = await client.PostAsync(TokenUrl, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = clientId,
                ["client_secret"] = secret,
                ["code"] = authorizationCode,
                ["grant_type"] = "authorization_code",
            }), ct);
            if (!tokenResponse.IsSuccessStatusCode)
            {
                log.LogWarning("Apple sign-in not revoked: the code exchange answered {Status}.", (int)tokenResponse.StatusCode);
                return false;
            }
            var tokens = await tokenResponse.Content.ReadFromJsonAsync<TokenResponse>(ct);
            var (token, hint) = tokens?.RefreshToken is { Length: > 0 } refresh ? (refresh, "refresh_token")
                : tokens?.AccessToken is { Length: > 0 } access ? (access, "access_token") : (null, null);
            if (token is null)
            {
                log.LogWarning("Apple sign-in not revoked: the code exchange gave no token.");
                return false;
            }

            using var revokeResponse = await client.PostAsync(RevokeUrl, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = clientId,
                ["client_secret"] = secret,
                ["token"] = token,
                ["token_type_hint"] = hint!,
            }), ct);
            if (revokeResponse.IsSuccessStatusCode) return true;
            log.LogWarning("Apple sign-in not revoked: revoke answered {Status}.", (int)revokeResponse.StatusCode);
            return false;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            log.LogWarning(e, "Apple sign-in not revoked: Apple couldn't be reached.");
            return false;
        }
    }

    /// <summary>Apple's client secret: a JWT from the team, about this app, valid for five minutes.</summary>
    private string ClientSecret()
    {
        var ecdsa = ECDsa.Create();
        ecdsa.ImportFromPem(key.PrivateKeyPem);
        var now = clock.GetUtcNow().UtcDateTime;
        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = key.TeamId,
            Audience = "https://appleid.apple.com",
            IssuedAt = now,
            Expires = now.AddMinutes(5),
            Claims = new Dictionary<string, object> { [JwtRegisteredClaimNames.Sub] = clientId },
            SigningCredentials = new SigningCredentials(new ECDsaSecurityKey(ecdsa) { KeyId = key.KeyId }, SecurityAlgorithms.EcdsaSha256),
        });
    }
}
