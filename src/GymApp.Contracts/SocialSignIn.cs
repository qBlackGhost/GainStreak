namespace GymApp.Contracts;

// Sign in with Google and Apple (Phase 28). Old builds never call these routes. The phone never trusts an ID token
// itself: it only carries it to the server, which checks it against the provider's keys.

/// <summary>The provider names on the wire (<see cref="SocialProof.Provider"/>, <see cref="MeResponse.LinkedProviders"/>,
/// <see cref="SocialConfigResponse.Providers"/>). Strings, so a provider added later doesn't break an older app.</summary>
public static class SocialProviders
{
    public const string Google = "google";
    public const string Apple = "apple";
}

/// <summary>A fresh sign-in with a provider, as proof that the user is who the account belongs to.
/// <see cref="Nonce"/> is always the raw value from <c>POST /v1/auth/social/nonce</c>: Google gets it as is, Apple gets
/// its SHA-256 (lowercase hex), which is what Apple puts in the token. Each nonce works once, within 5 minutes.
/// <see cref="AuthorizationCode"/> is Apple's, needed only when deleting the account (the server revokes the
/// sign-in with it).</summary>
public sealed record SocialProof(string Provider, string IdToken, string Nonce, string? AuthorizationCode = null);

/// <summary><c>GET /v1/auth/social/config</c>: the providers this server accepts, and the public Google client IDs the
/// app needs (the web client ID is Android's <c>serverClientId</c>). Empty <see cref="Providers"/>: show no buttons.</summary>
public sealed record SocialConfigResponse(IReadOnlyList<string> Providers, string? GoogleWebClientId, string? GoogleIosClientId);

/// <summary><c>POST /v1/auth/social/nonce</c>: a single-use value for the next provider sign-in.</summary>
public sealed record SocialNonceResponse(string Nonce, DateTime ExpiresAt);

/// <summary><c>POST /v1/auth/social</c>. A known identity answers 200 with an <see cref="AuthResponse"/>; an unknown one
/// 202 with a <see cref="SocialSignUpOffer"/>; a verified email that belongs to an account with a password 409 with
/// the <see cref="ProblemExtensions.SocialLinkRequired"/> extension; a suspended account 403.</summary>
public sealed record SocialSignInRequest(string Provider, string IdToken, string Nonce, string DeviceName,
    string? AuthorizationCode = null)
{
    public SocialProof ToProof() => new(Provider, IdToken, Nonce, AuthorizationCode);
}

/// <summary>The 202 of <c>POST /v1/auth/social</c>: nothing is created yet. Send <see cref="Ticket"/> with a username
/// to <c>/v1/auth/social/complete</c> within 10 minutes. <see cref="SuggestedUsername"/> comes from the email's start
/// (null for an Apple relay address or none free); <see cref="Email"/> is null when the provider gave no verified
/// email, and the app then asks for one.</summary>
public sealed record SocialSignUpOffer(string Ticket, string? SuggestedUsername, string? Email, bool EmailIsRelay);

/// <summary><c>POST /v1/auth/social/complete</c> → 201 <see cref="AuthResponse"/>. Same username rules as register.
/// <see cref="Email"/> is read only when the offer had none.</summary>
public sealed record SocialCompleteRequest(string Ticket, string Username, string DeviceName, string? Email = null);

/// <summary><c>POST /v1/me/identities</c> → 200 <see cref="MeResponse"/>: links the provider in the token to the
/// signed-in account. An account with a password sends <see cref="CurrentPassword"/>; one without sends
/// <see cref="CurrentProof"/>, a fresh sign-in with a provider it already has (its own nonce).</summary>
public sealed record LinkIdentityRequest(string Provider, string IdToken, string Nonce, string? CurrentPassword = null,
    SocialProof? CurrentProof = null);

/// <summary><c>DELETE /v1/me/identities/{provider}</c> → 200 <see cref="MeResponse"/>. Refused when it would leave no
/// way to sign in. Needs the password, or for an account without one a <see cref="Proof"/>.</summary>
public sealed record UnlinkIdentityRequest(string? CurrentPassword = null, SocialProof? Proof = null);
