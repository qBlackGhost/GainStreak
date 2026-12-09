using System;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymApp.Contracts;
using GymApp.Services;

namespace GymApp.App.ViewModels;

/// <summary>
/// "Continue with Apple / Google" on Log in and Create account (Phase 28; Views/SocialSignInButtons). Hidden until the
/// server's config says which providers it takes, and for good on a head without the sheets (desktop, TestBench).
/// A known sign-in opens the app (the session navigates); a new one goes to Choose your username; an email that
/// belongs to an account with a password goes to That email has an account. Not a screen, so not "…ViewModel".
/// </summary>
public partial class SocialButtons : ObservableObject
{
    private readonly SocialSignInFlow? _flow;
    private readonly IAccountService _accounts;
    private readonly Func<MainViewModel> _shell;
    private readonly ErrorLog _log;
    private readonly Action<string?> _showError;

    public SocialButtons(SocialSignInFlow? flow, IAccountService accounts, Func<MainViewModel> shell, ErrorLog log,
        Action<string?> showError, string dividerText)
    {
        _flow = flow; _accounts = accounts; _shell = shell; _log = log; _showError = showError;
        DividerText = dividerText;
    }

    /// <summary>The words on the line between the form and the buttons.</summary>
    public string DividerText { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible))]
    public partial bool ShowApple { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible))]
    public partial bool ShowGoogle { get; private set; }

    public bool IsVisible => ShowApple || ShowGoogle;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ContinueCommand))]
    public partial bool IsBusy { get; private set; }

    /// <summary>Asks the server once which providers it takes; until then (and offline) no button shows.</summary>
    public async Task LoadAsync()
    {
        if (_flow is null) return;
        try
        {
            var providers = await _flow.ProvidersAsync();
            ShowApple = providers.Contains(SocialProviders.Apple);
            ShowGoogle = providers.Contains(SocialProviders.Google);
        }
        catch (Exception e)
        {
            _log.Write(e, "Social sign-in config");   // no buttons; the form still works
        }
    }

    private bool CanContinue() => !IsBusy;

    /// <summary>"Continue with Apple" / "Continue with Google": the parameter is the provider's wire name.</summary>
    [RelayCommand(CanExecute = nameof(CanContinue))]
    private async Task ContinueAsync(string provider)
    {
        if (_flow is null) return;
        _showError(null);
        IsBusy = true;
        try
        {
            var asked = await _flow.AskAsync(provider);
            if (asked.Status == SocialAskStatus.Cancelled) return;
            if (asked.Status == SocialAskStatus.Failed) { _showError(asked.Error); return; }

            var outcome = await _accounts.SignInWithSocialAsync(asked.Proof!);
            switch (outcome.Kind)
            {
                case SocialSignInKind.SignedIn: return;   // SignIn navigates
                case SocialSignInKind.NeedsUsername: _shell().ShowChooseUsername(provider, outcome.Offer!); return;
                case SocialSignInKind.LinkRequired: _shell().ShowLinkExistingAccount(provider, outcome.Email); return;
                default: _showError(outcome.Error); return;
            }
        }
        catch (Exception e)
        {
            _log.Write(e, "Social sign-in");
            _showError($"Could not sign in with {SocialTexts.Name(provider)}. Try again.");
        }
        finally
        {
            IsBusy = false;
        }
    }
}
