using GymApp.Contracts;
using Microsoft.IdentityModel.Tokens;

namespace GymApp.Server.SignIn;

/// <summary>The public keys a provider signs its ID tokens with. Tests use fake keys.</summary>
public interface IJwksSource
{
    /// <summary>The provider's current keys. <paramref name="refresh"/> asks for a fresh copy (a token named a key the
    /// cached set doesn't have); the source may ignore it if it refetched very recently. Empty when they can't be had.</summary>
    Task<IReadOnlyList<SecurityKey>> GetKeysAsync(string provider, bool refresh, CancellationToken ct = default);
}

/// <summary>Fetches the provider's JWKS over HTTPS and keeps it for its <c>Cache-Control: max-age</c> (an hour if it
/// says nothing). A forced refetch happens at most once a minute per provider, so tokens with made-up key IDs can't
/// make the server hammer the provider.</summary>
public sealed class HttpJwksSource(IHttpClientFactory http, TimeProvider clock, ILogger<HttpJwksSource> log) : IJwksSource
{
    public const string HttpClientName = "jwks";

    private static readonly TimeSpan DefaultMaxAge = TimeSpan.FromHours(1);
    private static readonly TimeSpan MinRefreshGap = TimeSpan.FromMinutes(1);

    private static readonly Dictionary<string, Uri> Urls = new()
    {
        [SocialProviders.Google] = new Uri("https://www.googleapis.com/oauth2/v3/certs"),
        [SocialProviders.Apple] = new Uri("https://appleid.apple.com/auth/keys"),
    };

    private sealed record Cached(IReadOnlyList<SecurityKey> Keys, DateTimeOffset FetchedAt, DateTimeOffset ExpiresAt);

    private readonly Dictionary<string, Cached> _cache = [];
    private readonly SemaphoreSlim _lock = new(1, 1);

    public async Task<IReadOnlyList<SecurityKey>> GetKeysAsync(string provider, bool refresh, CancellationToken ct = default)
    {
        if (!Urls.TryGetValue(provider, out var url)) return [];
        await _lock.WaitAsync(ct);
        try
        {
            var now = clock.GetUtcNow();
            if (_cache.TryGetValue(provider, out var cached))
            {
                var fresh = cached.ExpiresAt > now;
                var mayRefresh = now - cached.FetchedAt >= MinRefreshGap;
                if (fresh && !(refresh && mayRefresh)) return cached.Keys;
                if (!mayRefresh) return cached.Keys;
            }

            try
            {
                using var response = await http.CreateClient(HttpClientName).GetAsync(url, ct);
                response.EnsureSuccessStatusCode();
                var json = await response.Content.ReadAsStringAsync(ct);
                var keys = new JsonWebKeySet(json).Keys.Where(k => k.Kty == JsonWebAlgorithmsKeyTypes.RSA)
                    .Cast<SecurityKey>().ToList();
                var maxAge = response.Headers.CacheControl?.MaxAge ?? DefaultMaxAge;
                _cache[provider] = new Cached(keys, now, now + maxAge);
                return keys;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or ArgumentException)
            {
                log.LogWarning(e, "Couldn't fetch the {Provider} signing keys.", provider);
                return cached?.Keys ?? [];
            }
        }
        finally
        {
            _lock.Release();
        }
    }
}
