using System.Security.Cryptography;
using GymApp.Contracts;

namespace GymApp.Server.SignIn;

/// <summary>Sign in with Google and Apple (Phase 28). Every setting is optional; a provider without its client ID is
/// off, and <c>/v1/auth/social/config</c> then leaves it out, so the app shows no button for it.
/// <list type="bullet">
/// <item><c>Google:ClientIds</c> (<c>Google__ClientIds</c>): the accepted audiences, separated by ';' or ',' (or as an
/// array). In order: the web client ID (Android's serverClientId), then the iOS client ID; any more are accepted too.</item>
/// <item><c>Apple:ClientId</c>: the app's bundle ID, the audience of Apple's tokens.</item>
/// <item><c>Apple:KeyId</c>, <c>Apple:TeamId</c>, <c>Apple:PrivateKey</c> (the .p8 text): all three or none. Used only to
/// revoke the Apple sign-in when an account is deleted; without them deleting still works and logs that it skipped
/// the revocation.</item>
/// </list></summary>
public sealed record SocialSignInSettings(IReadOnlyList<string> GoogleClientIds, string? AppleClientId, AppleKeySettings? AppleKey)
{
    public static readonly SocialSignInSettings Off = new([], null, null);

    public bool GoogleEnabled => GoogleClientIds.Count > 0;
    public bool AppleEnabled => AppleClientId is not null;

    public bool IsEnabled(string? provider) => provider switch
    {
        SocialProviders.Google => GoogleEnabled,
        SocialProviders.Apple => AppleEnabled,
        _ => false
    };

    public SocialConfigResponse ToConfig()
    {
        var providers = new List<string>();
        if (AppleEnabled) providers.Add(SocialProviders.Apple);
        if (GoogleEnabled) providers.Add(SocialProviders.Google);
        return new SocialConfigResponse(providers, GoogleClientIds.ElementAtOrDefault(0), GoogleClientIds.ElementAtOrDefault(1));
    }

    /// <summary>Throws <see cref="InvalidOperationException"/> with the message to show for a half-set Apple key or
    /// one that doesn't parse.</summary>
    public static SocialSignInSettings Read(IConfiguration config)
    {
        var google = config.GetSection("Google:ClientIds");
        var ids = google.GetChildren().Any()
            ? google.GetChildren().Select(c => c.Value ?? "")
            : (google.Value ?? "").Split([';', ','], StringSplitOptions.None);
        var googleIds = ids.Select(i => i.Trim()).Where(i => i.Length > 0).Distinct().ToList();

        var appleClientId = Blank(config["Apple:ClientId"]);
        var keyId = Blank(config["Apple:KeyId"]);
        var teamId = Blank(config["Apple:TeamId"]);
        var privateKey = Blank(config["Apple:PrivateKey"]);
        AppleKeySettings? key = null;
        var set = new[] { keyId, teamId, privateKey }.Count(v => v is not null);
        if (set is > 0 and < 3)
            throw new InvalidOperationException("Set all of Apple:KeyId, Apple:TeamId and Apple:PrivateKey, or none.");
        if (set == 3)
        {
            if (appleClientId is null) throw new InvalidOperationException("Apple:PrivateKey is set but Apple:ClientId isn't.");
            var pem = privateKey!.Replace("\\n", "\n");
            try
            {
                using var ecdsa = ECDsa.Create();
                ecdsa.ImportFromPem(pem);
            }
            catch (Exception e) when (e is ArgumentException or CryptographicException)
            {
                throw new InvalidOperationException("Apple:PrivateKey isn't a .p8 key (PEM, BEGIN PRIVATE KEY).");
            }
            key = new AppleKeySettings(keyId!, teamId!, pem);
        }
        return new SocialSignInSettings(googleIds, appleClientId, key);
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>The Sign in with Apple key, for the client secret of Apple's token and revoke calls.</summary>
public sealed record AppleKeySettings(string KeyId, string TeamId, string PrivateKeyPem)
{
    // Never print the key
    public override string ToString() => $"AppleKeySettings {{ KeyId = {KeyId}, TeamId = {TeamId} }}";
}
