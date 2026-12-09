using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GymApp.Contracts;
using GymApp.Services;

namespace GymApp.App;

/// <summary>
/// Sign in with Google and Apple (Phase 28) between the screens, the head's sheet (<see cref="ISocialSignIn"/>) and the
/// account service: which provider buttons show, and one provider sign-in as a proof (a fresh server nonce each time).
/// </summary>
public sealed class SocialSignInFlow(IAccountService accounts, ISocialSignIn sheet)
{
    /// <summary>Apple first: Apple's rule wants it at least as prominent as Google.</summary>
    private static readonly string[] Order = [SocialProviders.Apple, SocialProviders.Google];

    /// <summary>The providers whose buttons show: the server accepts them and this head has their sheet. None when the
    /// server has none or can't be reached. A head that can offer Apple shows nothing unless the server takes Apple too
    /// (App Review 4.8: no Google on the iPhone without Apple).</summary>
    public async Task<IReadOnlyList<string>> ProvidersAsync()
    {
        if (!Order.Any(sheet.IsAvailable)) return [];   // the desktop and the TestBench: don't even ask the server
        if (await accounts.GetSocialConfigAsync() is not { } config) return [];
        var offered = Order.Where(p => config.Providers.Contains(p) && sheet.IsAvailable(p)).ToList();
        if (sheet.IsAvailable(SocialProviders.Apple) && !offered.Contains(SocialProviders.Apple)) return [];
        return offered;
    }

    /// <summary>Whether this head can show <paramref name="provider"/>'s sheet at all.</summary>
    public bool CanAsk(string provider) => sheet.IsAvailable(provider);

    /// <summary>The provider a password-less account confirms with on this phone: the first linked one this head can
    /// show (Apple first); null when none can (an Apple-only account on Android).</summary>
    public string? ConfirmProvider(IReadOnlyList<string> linked) => Order.FirstOrDefault(p => linked.Contains(p) && sheet.IsAvailable(p));

    /// <summary>A fresh server nonce, then <paramref name="provider"/>'s sheet.</summary>
    public async Task<SocialAskResult> AskAsync(string provider)
    {
        if (!sheet.IsAvailable(provider)) return SocialAskResult.Failed(SocialTexts.Unsupported);
        var config = await accounts.GetSocialConfigAsync();
        var nonce = await accounts.GetSocialNonceAsync();
        if (nonce.Nonce is null) return SocialAskResult.Failed(nonce.Error ?? SocialTexts.Unsupported);
        var result = await sheet.AskAsync(new SocialAskRequest(provider, nonce.Nonce, config?.GoogleWebClientId, config?.GoogleIosClientId));
        // A head that hands back another provider or nonce than asked for is a bug there: don't send it on
        if (result.Status == SocialAskStatus.Ok && (result.Proof is null || result.Proof.Provider != provider || result.Proof.Nonce != nonce.Nonce))
            return SocialAskResult.Failed("That sign-in didn't work. Try again.");
        return result;
    }
}
