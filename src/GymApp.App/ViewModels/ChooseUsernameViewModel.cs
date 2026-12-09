using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymApp.Contracts;
using GymApp.Core;
using GymApp.Services;

namespace GymApp.App.ViewModels;

/// <summary>
/// Choose your username (Phase 28): the step after a first sign-in with Google or Apple. Nothing exists on the server
/// until Create account; Cancel (or the 10 minutes running out) leaves nothing behind. The name is suggested from the
/// email's start when it is allowed and free; with Apple's Hide My Email it starts empty. When the provider gave no
/// email (rare), it asks for one. The Terms of Use are agreed here, as on Create account.
/// </summary>
public partial class ChooseUsernameViewModel : ViewModelBase
{
    public const string RulesHint = "3 to 32 characters: letters, digits, _ . -";

    private readonly IAccountService _accounts;
    private readonly Func<MainViewModel> _shell;
    private readonly ErrorLog _log;
    private string _ticket = "";

    public ChooseUsernameViewModel(IAccountService accounts, Func<MainViewModel> shell, ErrorLog log)
    {
        _accounts = accounts; _shell = shell; _log = log;
    }

    /// <summary>Set by the shell before it shows the screen.</summary>
    public void Start(string provider, SocialSignUpOffer offer)
    {
        _ticket = offer.Ticket;
        Provider = provider;
        Username = offer.SuggestedUsername ?? "";
        NeedsEmail = offer.Email is null;
        var name = SocialTexts.Name(provider);
        Intro = offer.EmailIsRelay || offer.Email is null
            ? "Friends see this name."
            : $"Friends see this name. Your {name} email stays private: only you see it.";
        SignedInAs = offer.Email is null ? $"Signed in with {name}. Add the email you want for your account."
            : offer.EmailIsRelay ? $"Signed in with {name}, with your email hidden. You can change your username later in Profile."
            : $"Signed in with {name} as {offer.Email}. You can change your username later in Profile.";
        FootText = $"By continuing you create a GainStreak account linked to this {name} account.";
    }

    public string Provider { get; private set; } = SocialProviders.Google;
    [ObservableProperty] public partial string Intro { get; private set; } = "";
    [ObservableProperty] public partial string SignedInAs { get; private set; } = "";
    [ObservableProperty] public partial string FootText { get; private set; } = "";
    [ObservableProperty] public partial bool NeedsEmail { get; private set; }

    [ObservableProperty] public partial string Username { get; set; } = "";
    [ObservableProperty] public partial string Email { get; set; } = "";
    [ObservableProperty] public partial bool AgreedToTerms { get; set; }
    [ObservableProperty] public partial string? UsernameError { get; set; }
    [ObservableProperty] public partial string? EmailError { get; set; }
    [ObservableProperty] public partial string? TermsError { get; set; }
    [ObservableProperty] public partial string? Error { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    public partial bool IsBusy { get; set; }

    partial void OnUsernameChanged(string value) => UsernameError = null;
    partial void OnEmailChanged(string value) => EmailError = null;
    partial void OnAgreedToTermsChanged(bool value)
    {
        if (value) TermsError = null;
    }

    private bool CanCreate() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private async Task CreateAsync()
    {
        Error = UsernameError = EmailError = TermsError = null;
        if (Credentials.CheckUsername(Username.Trim()) is { } nameError) { UsernameError = nameError; return; }
        if (!AgreedToTerms) { TermsError = "Agree to the Terms of Use to create an account."; return; }

        IsBusy = true;
        try
        {
            var result = await _accounts.CompleteSocialSignUpAsync(_ticket, Username, NeedsEmail ? Email : null);
            if (result.Success) return;   // signed in as a new account, which navigates
            switch (result.Field)
            {
                case FormField.Username: UsernameError = result.Error; break;
                case FormField.Email: EmailError = result.Error; break;
                default: Error = result.Error; break;
            }
        }
        catch (Exception e)
        {
            _log.Write(e, "Social sign-up");
            Error = "Could not create your account. Try again.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Back to Log in; nothing was created.</summary>
    [RelayCommand]
    private void Cancel() => _shell().ShowLogin();
}
