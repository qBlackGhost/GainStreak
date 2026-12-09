using System.Threading;
using System.Threading.Tasks;
using GymApp.Contracts;

namespace GymApp.App;

/// <summary>
/// The provider's own sign-in sheet (Phase 28), from the head: Android shows Google through Credential Manager, the
/// iPhone Apple (ASAuthorizationAppleIDProvider) and Google (the browser flow). The desktop and the TestBench have
/// none (<see cref="NoSocialSignIn"/>), so their buttons never show. The head only fetches the provider's ID token
/// and hands it back; it never decides anything from it (the server checks every token).
/// </summary>
public interface ISocialSignIn
{
    /// <summary>Whether this head can show <paramref name="provider"/>'s sheet (<see cref="SocialProviders"/> names).
    /// Android: Google only. iPhone: both; Apple is false on builds without the Sign in with Apple entitlement (the
    /// free-account <c>.dev</c> installs). Must not block: it is read while a screen is built.</summary>
    bool IsAvailable(string provider);

    /// <summary>Shows <paramref name="request"/>'s provider sheet and returns its ID token as a proof. Never throws for
    /// an expected outcome: the user closing the sheet is <see cref="SocialAskStatus.Cancelled"/>, anything else that
    /// stops it is <see cref="SocialAskStatus.Failed"/> with a message for the user. Called on the UI thread.</summary>
    Task<SocialAskResult> AskAsync(SocialAskRequest request, CancellationToken ct = default);
}

/// <summary>One provider sheet. <see cref="Nonce"/> is the raw value from the server: the head passes it to Google as
/// is, and to Apple as its SHA-256 in lowercase hex; the proof always carries the raw value. The Google client IDs
/// come from the server's config (<c>GoogleWebClientId</c> is Android's <c>serverClientId</c>; the iPhone's browser
/// flow uses <c>GoogleIosClientId</c>).</summary>
public sealed record SocialAskRequest(string Provider, string Nonce, string? GoogleWebClientId, string? GoogleIosClientId);

public enum SocialAskStatus { Ok, Cancelled, Failed }

/// <summary>What the sheet gave back. <see cref="Proof"/> is set only with <see cref="SocialAskStatus.Ok"/>: the
/// provider, the ID token, the raw nonce, and for Apple the authorization code (the server needs it to revoke the
/// sign-in when the account is deleted).</summary>
public sealed record SocialAskResult(SocialAskStatus Status, SocialProof? Proof = null, string? Error = null)
{
    public static SocialAskResult Ok(SocialProof proof) => new(SocialAskStatus.Ok, proof);
    public static SocialAskResult Cancelled() => new(SocialAskStatus.Cancelled);
    public static SocialAskResult Failed(string error) => new(SocialAskStatus.Failed, Error: error);
}

/// <summary>A head without provider sign-in (desktop, TestBench): no buttons anywhere.</summary>
public sealed class NoSocialSignIn : ISocialSignIn
{
    public static readonly NoSocialSignIn Instance = new();
    public bool IsAvailable(string provider) => false;
    public Task<SocialAskResult> AskAsync(SocialAskRequest request, CancellationToken ct = default) =>
        Task.FromResult(SocialAskResult.Failed("Sign in with Google or Apple isn't available here."));
}
