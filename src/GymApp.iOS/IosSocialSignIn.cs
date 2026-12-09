using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AuthenticationServices;
using Foundation;
using UIKit;
using GymApp.App;
using GymApp.Contracts;

namespace GymApp.iOS;

/// <summary>Phase 28d: Apple through the native sheet (ASAuthorizationController) and Google through the browser
/// (ASWebAuthenticationSession with PKCE). Only fetches the ID token; the server checks it.</summary>
public sealed class IosSocialSignIn : ISocialSignIn
{
    // Free-account builds (-p:FreeAppleAccount=true) lack the entitlement, so Apple's sheet would fail: no button there
#if NO_APPLE_SIGNIN
    private const bool AppleEntitled = false;
#else
    private const bool AppleEntitled = true;
#endif

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    // Kept alive while a sheet is up
    private object? _active;

    public bool IsAvailable(string provider) => provider switch
    {
        SocialProviders.Apple => AppleEntitled,
        SocialProviders.Google => true,
        _ => false,
    };

    public Task<SocialAskResult> AskAsync(SocialAskRequest request, CancellationToken ct = default) =>
        request.Provider switch
        {
            SocialProviders.Apple when AppleEntitled => AskAppleAsync(request, ct),
            SocialProviders.Google => AskGoogleAsync(request, ct),
            _ => Task.FromResult(SocialAskResult.Failed("This sign-in isn't available on this build.")),
        };

    private static UIWindow? KeyWindow() =>
        UIApplication.SharedApplication.ConnectedScenes.OfType<UIWindowScene>()
            .SelectMany(s => s.Windows).FirstOrDefault(w => w.IsKeyWindow);

    // ---- Apple ----

    private async Task<SocialAskResult> AskAppleAsync(SocialAskRequest request, CancellationToken ct)
    {
        var window = KeyWindow();
        if (window is null) return SocialAskResult.Failed("Couldn't open the Apple sign-in. Try again.");
        var tcs = new TaskCompletionSource<SocialAskResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var apple = new ASAuthorizationAppleIdProvider().CreateRequest();
        apple.RequestedScopes = [ASAuthorizationScope.Email, ASAuthorizationScope.FullName];
        apple.Nonce = Sha256Hex(request.Nonce);
        var controller = new ASAuthorizationController([apple]);
        var handler = new AppleHandler(window, request.Nonce, tcs);
        controller.Delegate = handler;
        controller.PresentationContextProvider = handler;
        _active = (controller, handler);
        using var reg = ct.Register(() => tcs.TrySetResult(SocialAskResult.Cancelled()));
        try
        {
            controller.PerformRequests();
            return await tcs.Task;
        }
        catch (Exception)
        {
            return SocialAskResult.Failed("Couldn't open the Apple sign-in. Try again.");
        }
        finally { _active = null; }
    }

    private sealed class AppleHandler(UIWindow window, string rawNonce, TaskCompletionSource<SocialAskResult> tcs)
        : NSObject, IASAuthorizationControllerDelegate, IASAuthorizationControllerPresentationContextProviding
    {
        public UIWindow GetPresentationAnchor(ASAuthorizationController controller) => window;

        [Export("authorizationController:didCompleteWithAuthorization:")]
        public void DidComplete(ASAuthorizationController controller, ASAuthorization authorization)
        {
            if (authorization.GetCredential<ASAuthorizationAppleIdCredential>() is not { } cred
                || cred.IdentityToken is null
                || NSString.FromData(cred.IdentityToken, NSStringEncoding.UTF8)?.ToString() is not { Length: > 0 } token)
            {
                tcs.TrySetResult(SocialAskResult.Failed("Apple didn't send a sign-in token. Try again."));
                return;
            }
            var code = cred.AuthorizationCode is { } c ? NSString.FromData(c, NSStringEncoding.UTF8)?.ToString() : null;
            tcs.TrySetResult(SocialAskResult.Ok(new SocialProof(SocialProviders.Apple, token, rawNonce, code)));
        }

        [Export("authorizationController:didCompleteWithError:")]
        public void DidComplete(ASAuthorizationController controller, NSError error)
        {
            tcs.TrySetResult(error.Domain == "com.apple.AuthenticationServices.AuthorizationError" && (long)error.Code == (long)ASAuthorizationError.Canceled
                ? SocialAskResult.Cancelled()
                : SocialAskResult.Failed("Apple sign-in didn't work. Try again."));
        }
    }

    // ---- Google (browser flow, PKCE) ----

    private async Task<SocialAskResult> AskGoogleAsync(SocialAskRequest request, CancellationToken ct)
    {
        var clientId = request.GoogleIosClientId;
        const string suffix = ".apps.googleusercontent.com";
        if (string.IsNullOrWhiteSpace(clientId) || !clientId.EndsWith(suffix, StringComparison.Ordinal))
            return SocialAskResult.Failed("Sign in with Google isn't set up yet.");
        var scheme = "com.googleusercontent.apps." + clientId[..^suffix.Length];
        var redirect = scheme + ":/oauth2redirect";
        var window = KeyWindow();
        if (window is null) return SocialAskResult.Failed("Couldn't open the Google sign-in. Try again.");

        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var state = Base64Url(RandomNumberGenerator.GetBytes(16));
        var query = string.Join('&', new (string, string)[]
        {
            ("client_id", clientId), ("redirect_uri", redirect), ("response_type", "code"),
            ("scope", "openid email profile"), ("nonce", request.Nonce), ("state", state),
            ("code_challenge", challenge), ("code_challenge_method", "S256"),
        }.Select(p => $"{p.Item1}={Uri.EscapeDataString(p.Item2)}"));

        var tcs = new TaskCompletionSource<(NSUrl? Url, NSError? Error)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var anchor = new WebAnchor(window);
        var session = new ASWebAuthenticationSession(new NSUrl("https://accounts.google.com/o/oauth2/v2/auth?" + query), scheme,
            (url, error) => tcs.TrySetResult((url, error)))
        {
            PresentationContextProvider = anchor,
        };
        _active = (session, anchor);
        using var reg = ct.Register(() => { session.Cancel(); tcs.TrySetResult((null, null)); });
        try
        {
            if (!session.Start()) return SocialAskResult.Failed("Couldn't open the Google sign-in. Try again.");
            var (url, error) = await tcs.Task;
            if (url is null)
                return error is null || (error.Domain == "com.apple.AuthenticationServices.WebAuthenticationSession"
                        && (long)error.Code == (long)ASWebAuthenticationSessionErrorCode.CanceledLogin)
                    ? SocialAskResult.Cancelled()
                    : SocialAskResult.Failed("Google sign-in didn't work. Try again.");

            var items = new NSUrlComponents(url, false).QueryItems ?? [];
            string? Get(string name) => items.FirstOrDefault(i => i.Name == name)?.Value;
            if (Get("state") != state) return SocialAskResult.Failed("Google sign-in didn't work. Try again.");
            if (Get("error") is { } err)
                return err == "access_denied" ? SocialAskResult.Cancelled() : SocialAskResult.Failed("Google sign-in didn't work. Try again.");
            if (Get("code") is not { Length: > 0 } code) return SocialAskResult.Failed("Google sign-in didn't work. Try again.");

            using var body = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = clientId, ["code"] = code, ["code_verifier"] = verifier,
                ["grant_type"] = "authorization_code", ["redirect_uri"] = redirect,
            });
            using var response = await Http.PostAsync("https://oauth2.googleapis.com/token", body, ct);
            var json = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode) return SocialAskResult.Failed("Google sign-in didn't work. Try again.");
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("id_token", out var idToken) || idToken.GetString() is not { Length: > 0 } token)
                return SocialAskResult.Failed("Google didn't send a sign-in token. Try again.");
            return SocialAskResult.Ok(new SocialProof(SocialProviders.Google, token, request.Nonce));
        }
        catch (OperationCanceledException) { return SocialAskResult.Cancelled(); }
        catch (Exception) { return SocialAskResult.Failed("Couldn't reach Google. Check your connection and try again."); }
        finally { _active = null; }
    }

    private sealed class WebAnchor(UIWindow window) : NSObject, IASWebAuthenticationPresentationContextProviding
    {
        public UIWindow GetPresentationAnchor(ASWebAuthenticationSession session) => window;
    }

    private static string Sha256Hex(string s) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(s)));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
