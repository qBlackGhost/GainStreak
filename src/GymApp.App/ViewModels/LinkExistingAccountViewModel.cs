using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymApp.Contracts;
using GymApp.Services;

namespace GymApp.App.ViewModels;

/// <summary>
/// That email has an account (Phase 28): the provider's verified email belongs to an account with a password, which is
/// never merged silently. The password once, and the provider is linked: the next time it signs in straight away.
/// The first sign-in's proof was used up by the server, so the provider's sheet shows once more first (a fresh proof,
/// kept for another password try); then the password signs in and the proof links. If the email couldn't be read from
/// the provider's token, the username or email box shows too.
/// </summary>
public partial class LinkExistingAccountViewModel : ViewModelBase
{
    private readonly IAccountService _accounts;
    private readonly SocialSignInFlow? _flow;
    private readonly Func<MainViewModel> _shell;
    private readonly ErrorLog _log;
    private SocialProof? _proof;

    public LinkExistingAccountViewModel(IAccountService accounts, Func<MainViewModel> shell, ErrorLog log, SocialSignInFlow? flow = null)
    {
        _accounts = accounts; _shell = shell; _log = log; _flow = flow;
    }

    /// <summary>Set by the shell before it shows the screen.</summary>
    public void Start(string provider, string? email)
    {
        Provider = provider;
        Login = email ?? "";
        AsksLogin = email is null;
        var name = SocialTexts.Name(provider);
        Intro = email is null
            ? $"Your {name} email already belongs to a GainStreak account with a password. Log in with it once to link {name}."
            : $"{email} already belongs to a GainStreak account with a password. Log in with it once to link {name}.";
        LinkLabel = $"Log in and link {name}";
    }

    public PasswordVisibility PasswordView { get; } = new();

    public string Provider { get; private set; } = SocialProviders.Google;
    [ObservableProperty] public partial string Intro { get; private set; } = "";
    [ObservableProperty] public partial string LinkLabel { get; private set; } = "Log in and link";
    [ObservableProperty] public partial bool AsksLogin { get; private set; }

    [ObservableProperty] public partial string Login { get; set; } = "";
    [ObservableProperty] public partial string Password { get; set; } = "";
    [ObservableProperty] public partial string? Error { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LinkCommand))]
    public partial bool IsBusy { get; set; }

    private bool CanLink() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanLink))]
    private async Task LinkAsync()
    {
        Error = null;
        if (string.IsNullOrWhiteSpace(Login) || Password.Length == 0) { Error = "Enter your password."; return; }
        if (_flow is null) { Error = SocialTexts.Unsupported; return; }
        IsBusy = true;
        try
        {
            if (_proof is null)
            {
                var asked = await _flow.AskAsync(Provider);
                if (asked.Status == SocialAskStatus.Cancelled) return;
                if (asked.Status == SocialAskStatus.Failed) { Error = asked.Error; return; }
                _proof = asked.Proof;
            }

            var signIn = await _accounts.SignInAsync(Login, Password);
            if (!signIn.Success)
            {
                Error = signIn.MoveOnline is not null ? AccountService.WrongLogin : signIn.Error;
                return;
            }
            if (signIn.SignedInOffline) return;   // signed in from the cache; linking waits for Profile

            // Signed in (the app is on Home now). The link is best effort: Profile's Sign-in card offers it again
            var link = await _accounts.LinkSocialAsync(_proof!, Password);
            if (!link.Success) _log.Write(new InvalidOperationException(link.Error), "Link after sign-in");
        }
        catch (Exception e)
        {
            _log.Write(e, "Link existing account");
            Error = "Could not sign in. Try again.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Back() => _shell().ShowLogin();

    [RelayCommand]
    private void ForgotPassword() => _shell().ShowForgotPassword(Login.Contains('@') ? Login : null);
}
