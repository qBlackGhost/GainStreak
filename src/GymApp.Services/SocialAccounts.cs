using System.Text;
using System.Text.Json;
using GymApp.Contracts;

namespace GymApp.Services;

// Sign in with Google and Apple (Phase 28), the app's side of the account service. The provider's sheet itself is the
// head's (GymApp.App's ISocialSignIn); these types carry what it hands back (a SocialProof) to the server.

/// <summary>Texts shared by the social sign-in screens and services.</summary>
public static class SocialTexts
{
    public const string Unsupported = "Sign in with Google or Apple isn't available here.";
    public const string NeedsConnection = "Signing in with Google or Apple needs a connection. Try again when you're online.";

    /// <summary>"Google" or "Apple", for "Continue with …" and "Confirm with …".</summary>
    public static string Name(string provider) => provider == SocialProviders.Apple ? "Apple" : "Google";
}

/// <summary>A nonce for the next provider sheet (<see cref="Nonce"/>), or why there is none (<see cref="Error"/>).</summary>
public sealed record SocialNonceResult(string? Nonce, string? Error)
{
    public static SocialNonceResult Fail(string error) => new(null, error);
}

public enum SocialSignInKind { SignedIn, NeedsUsername, LinkRequired, Failed }

/// <summary>What a provider sign-in came to. <see cref="SocialSignInKind.SignedIn"/>: the session is open (it navigates).
/// <see cref="SocialSignInKind.NeedsUsername"/>: a new sign-in, <see cref="Offer"/> goes to the username step.
/// <see cref="SocialSignInKind.LinkRequired"/>: the provider's email (<see cref="Email"/>, read from the token for the
/// screen only; null if it has none) belongs to an account with a password: log in with it, then link
/// <see cref="Provider"/>. The proof was used up, so linking asks the provider again.</summary>
public sealed record SocialSignInOutcome(SocialSignInKind Kind, string Provider)
{
    public AccountResult? Account { get; init; }
    public SocialSignUpOffer? Offer { get; init; }
    public string? Email { get; init; }
    public string? Error { get; init; }

    public static SocialSignInOutcome Fail(string provider, string error) => new(SocialSignInKind.Failed, provider) { Error = error };
}

/// <summary>Reads claims from an ID token's payload without checking it, for display only (the server checks every
/// token). Never use what it returns to decide anything.</summary>
public static class SocialTokenPeek
{
    public static string? Email(string idToken)
    {
        try
        {
            var parts = idToken.Split('.');
            if (parts.Length < 2) return null;
            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
            using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
            return doc.RootElement.ValueKind == JsonValueKind.Object
                   && doc.RootElement.TryGetProperty("email", out var e) && e.ValueKind == JsonValueKind.String
                ? e.GetString()
                : null;
        }
        catch (Exception e) when (e is FormatException or JsonException or ArgumentException)
        {
            return null;
        }
    }
}
