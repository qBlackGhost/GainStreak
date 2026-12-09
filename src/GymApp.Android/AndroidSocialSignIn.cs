using Android.Util;
using AndroidX.Credentials;
using GymApp.App;
using GymApp.Contracts;
using Google.Android.Libraries.Identity.GoogleId;

namespace GymApp.Android;

/// <summary>
/// Sign in with Google (Phase 28c) through Credential Manager: the "Sign in with Google" sheet returns a Google ID
/// token whose nonce is the server's raw one (Google puts it in the token as is). Only Google exists on Android; the
/// token is handed back unread, the server checks it. The Web client ID is the <c>serverClientId</c> and comes from the
/// server's config, never from the repo.
/// </summary>
public sealed class AndroidSocialSignIn : ISocialSignIn
{
    private const string Tag = "GymApp.SocialSignIn";

    public bool IsAvailable(string provider) => provider == SocialProviders.Google;

    public async Task<SocialAskResult> AskAsync(SocialAskRequest request, CancellationToken ct = default)
    {
        if (request.Provider != SocialProviders.Google) return SocialAskResult.Failed("Sign in with Apple isn't available on Android.");
        if (string.IsNullOrEmpty(request.GoogleWebClientId)) return SocialAskResult.Failed("Sign in with Google isn't set up yet.");
        if (MainActivity.Current is not { } activity) return SocialAskResult.Failed("Couldn't open Google sign-in. Try again.");

        using var cancel = new global::Android.OS.CancellationSignal();
        using var registration = ct.Register(cancel.Cancel);
        try
        {
            var option = new GetSignInWithGoogleOption.Builder(request.GoogleWebClientId).SetNonce(request.Nonce).Build();
            var credentialRequest = new GetCredentialRequest.Builder().AddCredentialOption(option).Build();
            var done = new TaskCompletionSource<(Java.Lang.Object? Result, Java.Lang.Object? Error)>(TaskCreationOptions.RunContinuationsAsynchronously);
            var manager = CredentialManager.Create(activity);
            manager.GetCredentialAsync(activity, credentialRequest, cancel, activity.MainExecutor!, new Callback(done));
            var (result, error) = await done.Task;

            if (error is not null) return FromError(error);
            if (result is GetCredentialResponse { Credential: CustomCredential custom }
                && custom.Type == GoogleIdTokenCredential.TypeGoogleIdTokenCredential)
            {
                var token = GoogleIdTokenCredential.CreateFrom(custom.Data).IdToken;
                if (!string.IsNullOrEmpty(token)) return SocialAskResult.Ok(new SocialProof(SocialProviders.Google, token, request.Nonce));
            }
            Log.Warn(Tag, "Credential Manager returned no Google ID token");
            return SocialAskResult.Failed("Google didn't return a sign-in. Try again.");
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Log.Error(Tag, $"Google sign-in failed: {e}");
            return SocialAskResult.Failed("Couldn't sign in with Google. Try again.");
        }
    }

    private static SocialAskResult FromError(Java.Lang.Object error)
    {
        // The callback hands the exception over as a plain Java object: tell the kinds apart by their Java class
        var type = error.Class.Name ?? "";
        Log.Warn(Tag, $"Google sign-in error: {type}: {error}");
        if (type.EndsWith("GetCredentialCancellationException")) return SocialAskResult.Cancelled();
        if (type.EndsWith("NoCredentialException")) return SocialAskResult.Failed("No Google account found on this phone. Add one in Settings, then try again.");
        if (type.EndsWith("GetCredentialInterruptedException")) return SocialAskResult.Failed("Google sign-in was interrupted. Try again.");
        return SocialAskResult.Failed("Couldn't sign in with Google. Try again.");
    }

    private sealed class Callback(TaskCompletionSource<(Java.Lang.Object?, Java.Lang.Object?)> done) : Java.Lang.Object, ICredentialManagerCallback
    {
        public void OnResult(Java.Lang.Object? result) => done.TrySetResult((result, null));
        public void OnError(Java.Lang.Object error) => done.TrySetResult((null, error));
    }
}
